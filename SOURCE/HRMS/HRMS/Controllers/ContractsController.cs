using HRMS.Data;
using HRMS.Models;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Quản lý hợp đồng lao động, phụ lục, tải tệp scan hợp đồng, đánh giá tái ký trước hạn và kết xuất bản in theo mẫu động.
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class ContractsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IServiceProvider _services;
        private readonly IWebHostEnvironment _env;

        public ContractsController(
            AppDbContext db,
            AppJsonStore store,
            EncryptionService enc,
            ScopeService scope,
            AuditService audit,
            NotificationService notify,
            IServiceProvider services,
            IWebHostEnvironment env)
        {
            _db = db;
            _store = store;
            _enc = enc;
            _scope = scope;
            _audit = audit;
            _notify = notify;
            _services = services;
            _env = env;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? contractType, string? status)
        {
            var query = _db.LaborContracts
                .Include(c => c.Employee).ThenInclude(e => e!.Position)
                .Include(c => c.ParentContract)
                .AsQueryable();

            if (_scope.CurrentDataScope != "Company")
            {
                var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.AsQueryable());
                var empIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();
                query = query.Where(c => empIds.Contains(c.EmployeeId));
            }

            if (!string.IsNullOrWhiteSpace(contractType))
            {
                query = query.Where(c => c.ContractType == contractType);
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                if (status == "ExpiringSoon")
                {
                    query = query.Where(c => c.IsExpiringSoon || c.ContractStatus == "ExpiringSoon");
                }
                else
                {
                    query = query.Where(c => c.ContractStatus == status);
                }
            }

            var list = await query.OrderByDescending(c => c.ContractId).ToListAsync();

            ViewBag.ContractType = contractType;
            ViewBag.Status = status;
            ViewBag.Employees = await _db.Employees
                .Include(e => e.Position)
                .Where(e => e.WorkStatus != "Resigned")
                .OrderBy(e => e.FullName)
                .ToListAsync();
            ViewBag.ActiveContracts = await _db.LaborContracts
                .Include(c => c.Employee)
                .Where(c => c.ContractType != "Appendix" && (c.ContractStatus == "Active" || c.ContractStatus == "ExpiringSoon"))
                .ToListAsync();
            ViewBag.CanApprove = _scope.IsHrDirector;

            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> Create(LaborContract input, IFormFile? scanFile, string submitMode = "Submit")
        {
            string cleanNo = (input.ContractNumber ?? "").Trim().ToUpper();

            bool duplicateNo = string.IsNullOrWhiteSpace(cleanNo) || await _db.LaborContracts.AnyAsync(c => c.ContractNumber == cleanNo);
            bool invalidDates = input.ContractType != "Indefinite" && (!input.EndDate.HasValue || input.EndDate.Value.Date <= input.StartDate.Date);
            if (duplicateNo || invalidDates)
            {
                TempData["Error"] = "Số hợp đồng đã tồn tại hoặc thời gian hiệu lực không hợp lệ";
                return RedirectToAction(nameof(Index));
            }

            var emp = await _db.Employees.Include(e => e.Position).FirstOrDefaultAsync(e => e.EmployeeId == input.EmployeeId);
            if (emp == null)
            {
                TempData["Error"] = "Không tìm thấy hồ sơ nhân viên.";
                return RedirectToAction(nameof(Index));
            }

            if (input.ContractType == "Probation")
            {
                int maxProbationDays = GetMaxProbationDays(emp.Position?.EducationLevel);
                double actualDays = (input.EndDate!.Value.Date - input.StartDate.Date).TotalDays + 1;
                decimal probSal = input.ProbationSalary ?? 0m;
                if (actualDays > maxProbationDays || probSal < input.OfficialSalary * 0.85m)
                {
                    TempData["Error"] = "Vi phạm Bộ luật Lao động 2019: Thời gian thử việc vượt mức quy định hoặc lương thử việc thấp hơn 85% lương chính thức";
                    return RedirectToAction(nameof(Index));
                }
                input.InsuranceSalary = 0m;
            }
            else
            {
                input.ProbationSalary = null;
                if (input.InsuranceSalary <= 0) input.InsuranceSalary = Math.Min(input.OfficialSalary, 50600000m);
            }

            if (input.ContractType == "FixedTerm")
            {
                double totalMonths = (input.EndDate!.Value.Date - input.StartDate.Date).TotalDays / 30.0;
                if (totalMonths > 36.6)
                {
                    TempData["Error"] = "Vi phạm Điều 20 Bộ luật Lao động 2019: HĐLĐ xác định thời hạn không được vượt quá 36 tháng.";
                    return RedirectToAction(nameof(Index));
                }

                int priorFixedCount = await _db.LaborContracts.CountAsync(c =>
                    c.EmployeeId == input.EmployeeId &&
                    c.ContractType == "FixedTerm" &&
                    c.ContractStatus != "Rejected" &&
                    c.ContractStatus != "Draft");

                if (priorFixedCount >= 2)
                {
                    TempData["Error"] = "Nhân viên đã ký đủ 02 lần HĐLĐ xác định thời hạn. Vui lòng chuyển sang HĐLĐ không xác định thời hạn";
                    return RedirectToAction(nameof(Index));
                }
            }

            bool hasOverlap = await _db.LaborContracts.AnyAsync(c =>
                c.EmployeeId == input.EmployeeId &&
                c.ContractType != "Appendix" &&
                (c.ContractStatus == "Active" || c.ContractStatus == "ExpiringSoon") &&
                (!c.EndDate.HasValue || input.StartDate.Date <= c.EndDate.Value.Date));

            if (hasOverlap && input.ContractType != "Indefinite")
            {
                TempData["Error"] = "Ngày bắt đầu hợp đồng mới chồng lấn với hợp đồng đang hiệu lực hiện tại của nhân viên.";
                return RedirectToAction(nameof(Index));
            }

            string? savedScanPath = await SaveScanFileAsync(scanFile);

            string targetStatus = submitMode == "Draft" ? "Draft" : "PendingApproval";
            var contract = new LaborContract
            {
                EmployeeId = input.EmployeeId,
                ContractNumber = cleanNo,
                ContractType = input.ContractType,
                StartDate = input.StartDate,
                EndDate = input.ContractType == "Indefinite" ? null : input.EndDate,
                OfficialSalary = input.OfficialSalary,
                ProbationSalary = input.ProbationSalary,
                InsuranceSalary = Math.Min(input.InsuranceSalary, 50600000m),
                AllowanceAmount = input.AllowanceAmount,
                ScanFilePath = savedScanPath,
                RenewalEvaluationNote = input.RenewalEvaluationNote?.Trim(),
                SalaryEncryptedPayload = _enc.Encrypt($"Official={input.OfficialSalary};Ins={input.InsuranceSalary};Allow={input.AllowanceAmount}"),
                ContractStatus = targetStatus
            };

            _db.LaborContracts.Add(contract);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("CONTRACT_CREATE", "LaborContracts", contract.ContractNumber, null,
                $"Emp={emp.EmployeeCode}; Type={contract.ContractType}; Status={targetStatus}");

            if (targetStatus == "PendingApproval")
            {
                bool sent = await _notify.SendAsync("gdnhansu",
                    $"Yêu cầu phê duyệt HĐLĐ {contract.ContractNumber}",
                    $"Hợp đồng {contract.ContractNumber} của {emp.FullName} đang chờ Giám đốc Nhân sự phê duyệt.");

                if (!sent)
                {
                    TempData["Warning"] = "Lưu hợp đồng thành công; thông báo điện tử đang trong hàng đợi gửi lại";
                    return RedirectToAction(nameof(Index));
                }
            }

            TempData["Success"] = targetStatus == "Draft"
                ? "Đã lưu bản nháp hợp đồng lao động."
                : "Đã tạo và trình duyệt hợp đồng lao động tới Giám đốc Nhân sự.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Gửi trình duyệt một hợp đồng đang ở trạng thái Bản nháp.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> SubmitDraft(int id)
        {
            var contract = await _db.LaborContracts.Include(c => c.Employee).FirstOrDefaultAsync(c => c.ContractId == id);
            if (contract != null && contract.ContractStatus == "Draft")
            {
                contract.ContractStatus = "PendingApproval";
                await _db.SaveChangesAsync();
                await _notify.SendAsync("gdnhansu", $"Trình duyệt HĐLĐ {contract.ContractNumber}", $"Hợp đồng của {contract.Employee?.FullName} vừa được gửi trình duyệt.");
                TempData["Success"] = $"Đã trình duyệt hợp đồng {contract.ContractNumber} tới Giám đốc Nhân sự.";
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Tải bổ sung bản scan hợp đồng lao động đã ký tươi.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> UploadScan(int id, IFormFile? scanFile)
        {
            var contract = await _db.LaborContracts.FindAsync(id);
            string? path = await SaveScanFileAsync(scanFile);
            if (contract == null || path == null)
            {
                TempData["Error"] = "Vui lòng chọn tệp scan hợp lệ (.pdf, .jpg, .png ≤ 5 MB).";
                return RedirectToAction(nameof(Index));
            }

            contract.ScanFilePath = path;
            await _db.SaveChangesAsync();
            await _audit.LogAsync("CONTRACT_UPLOAD_SCAN", "LaborContracts", contract.ContractNumber, null, path);
            TempData["Success"] = $"Đã cập nhật bản scan cho hợp đồng {contract.ContractNumber}.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Đánh giá trước hạn và lập nhanh hợp đồng tái ký / gia hạn nối tiếp (tự chuyển Không xác định thời hạn nếu đã đủ 02 HĐ XĐTH).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> QuickRenew(int id, decimal newOfficialSalary, string evaluationNote)
        {
            var oldContract = await _db.LaborContracts.Include(c => c.Employee).FirstOrDefaultAsync(c => c.ContractId == id);
            if (oldContract == null) return RedirectToAction(nameof(Index));

            int priorFixedCount = await _db.LaborContracts.CountAsync(c =>
                c.EmployeeId == oldContract.EmployeeId &&
                c.ContractType == "FixedTerm" &&
                c.ContractStatus != "Rejected" &&
                c.ContractStatus != "Draft");

            string nextType = priorFixedCount >= 2 ? "Indefinite" : "FixedTerm";
            DateTime nextStart = (oldContract.EndDate ?? DateTime.Today).Date.AddDays(1);
            DateTime? nextEnd = nextType == "Indefinite" ? null : nextStart.AddMonths(12).AddDays(-1);
            string nextNo = $"HD-TK-{DateTime.Now:yyyyMM}-{oldContract.ContractId:D3}";
            decimal salary = newOfficialSalary > 0 ? newOfficialSalary : oldContract.OfficialSalary;

            var renewed = new LaborContract
            {
                EmployeeId = oldContract.EmployeeId,
                ContractNumber = nextNo,
                ContractType = nextType,
                StartDate = nextStart,
                EndDate = nextEnd,
                OfficialSalary = salary,
                InsuranceSalary = Math.Min(salary, 50600000m),
                AllowanceAmount = oldContract.AllowanceAmount,
                RenewalEvaluationNote = string.IsNullOrWhiteSpace(evaluationNote) ? "Đạt yêu cầu đánh giá tái ký hợp đồng trước hạn" : evaluationNote.Trim(),
                SalaryEncryptedPayload = _enc.Encrypt($"Official={salary};RenewFrom={oldContract.ContractNumber}"),
                ContractStatus = "PendingApproval"
            };

            _db.LaborContracts.Add(renewed);
            await _db.SaveChangesAsync();

            await _notify.SendAsync("gdnhansu", $"Trình duyệt HĐLĐ tái ký {nextNo}", $"Tái ký từ {oldContract.ContractNumber} cho {oldContract.Employee?.FullName} (Loại: {nextType}).");
            await _audit.LogAsync("CONTRACT_QUICK_RENEW", "LaborContracts", nextNo, oldContract.ContractNumber, $"Type={nextType}; Salary={salary:N0}");
            TempData["Success"] = $"Đã lập dự thảo HĐLĐ tái ký {nextNo} ({(nextType == "Indefinite" ? "Tự động chuyển Không xác định thời hạn theo BLLĐ" : "Xác định thời hạn 12 tháng")}) và trình Giám đốc Nhân sự duyệt.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> CreateAppendix(int parentContractId, string appendixNumber, DateTime effectiveDate, decimal newOfficialSalary, decimal newAllowanceAmount)
        {
            var parent = await _db.LaborContracts.Include(c => c.Employee).FirstOrDefaultAsync(c => c.ContractId == parentContractId);
            if (parent == null || (parent.ContractStatus != "Active" && parent.ContractStatus != "ExpiringSoon"))
            {
                TempData["Error"] = "Chỉ được tạo phụ lục cho hợp đồng lao động gốc đang hiệu lực.";
                return RedirectToAction(nameof(Index));
            }

            string cleanNo = (appendixNumber ?? "").Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(cleanNo) || await _db.LaborContracts.AnyAsync(c => c.ContractNumber == cleanNo))
            {
                TempData["Error"] = "Số phụ lục hợp đồng đã tồn tại hoặc không hợp lệ.";
                return RedirectToAction(nameof(Index));
            }

            var appendix = new LaborContract
            {
                EmployeeId = parent.EmployeeId,
                ParentContractId = parent.ContractId,
                ContractNumber = cleanNo,
                ContractType = "Appendix",
                StartDate = effectiveDate,
                EndDate = parent.EndDate,
                OfficialSalary = newOfficialSalary,
                InsuranceSalary = Math.Min(newOfficialSalary, 50600000m),
                AllowanceAmount = newAllowanceAmount,
                SalaryEncryptedPayload = _enc.Encrypt($"AppendixSalary={newOfficialSalary};Allow={newAllowanceAmount}"),
                ContractStatus = "PendingApproval"
            };

            _db.LaborContracts.Add(appendix);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("CONTRACT_APPENDIX_CREATE", "LaborContracts", appendix.ContractNumber,
                $"Parent={parent.ContractNumber}; OldSalary={parent.OfficialSalary}",
                $"NewSalary={newOfficialSalary}; Effective={effectiveDate:yyyy-MM-dd}");

            await _notify.SendAsync("gdnhansu", $"Phê duyệt Phụ lục HĐLĐ {appendix.ContractNumber}",
                $"Phụ lục điều chỉnh lương cho {parent.Employee?.FullName} đang chờ duyệt.");

            TempData["Success"] = $"Đã lập phụ lục {cleanNo} và trình Giám đốc Nhân sự phê duyệt.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> Approve(int id)
        {
            var contract = await _db.LaborContracts
                .Include(c => c.Employee).ThenInclude(e => e!.Department)
                .Include(c => c.Employee).ThenInclude(e => e!.Position)
                .Include(c => c.ParentContract)
                .FirstOrDefaultAsync(c => c.ContractId == id);

            if (contract == null) return RedirectToAction(nameof(Index));

            using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                contract.ApprovedByEmployeeId = _scope.CurrentEmployeeId;
                contract.ContractStatus = "Active";

                if (contract.ContractType == "Appendix" && contract.ParentContract != null)
                {
                    decimal oldSalary = contract.ParentContract.OfficialSalary;
                    contract.ParentContract.OfficialSalary = contract.OfficialSalary;
                    contract.ParentContract.InsuranceSalary = contract.InsuranceSalary;
                    contract.ParentContract.AllowanceAmount = contract.AllowanceAmount;

                    _db.RewardDisciplines.Add(new RewardDiscipline
                    {
                        DecisionNumber = $"PL-{contract.ContractNumber}",
                        EmployeeId = contract.EmployeeId,
                        ApproverEmployeeId = _scope.CurrentEmployeeId,
                        DecisionType = "SalaryAdjustment",
                        OldSalary = oldSalary,
                        NewSalary = contract.OfficialSalary,
                        Amount = contract.OfficialSalary - oldSalary,
                        EffectiveDate = contract.StartDate,
                        IsTaxable = true,
                        IsAppliedToProfile = true,
                        Reason = $"Điều chỉnh lương theo Phụ lục HĐLĐ {contract.ContractNumber}",
                        DecisionStatus = "Approved"
                    });
                }
                else
                {
                    var oldActives = await _db.LaborContracts
                        .Where(c => c.EmployeeId == contract.EmployeeId &&
                                    c.ContractId != contract.ContractId &&
                                    c.ContractType != "Appendix" &&
                                    (c.ContractStatus == "Active" || c.ContractStatus == "ExpiringSoon"))
                        .ToListAsync();

                    foreach (var old in oldActives)
                    {
                        old.ContractStatus = "Expired";
                        old.IsExpiringSoon = false;
                    }

                    if (contract.Employee != null)
                    {
                        contract.Employee.WorkStatus = contract.ContractType == "Probation" ? "Probation" : "Active";
                    }
                }

                await _db.SaveChangesAsync();

                if (contract.Employee != null)
                {
                    _store.Update(d =>
                    {
                        int nextId = d.EmployeeWorkHistory.Count == 0 ? 1 : d.EmployeeWorkHistory.Max(x => x.Id) + 1;
                        d.EmployeeWorkHistory.Add(new EmployeeWorkHistoryItem
                        {
                            Id = nextId,
                            EmployeeId = contract.EmployeeId,
                            EffectiveDate = contract.StartDate,
                            EventType = contract.ContractType == "Appendix" ? "Phụ lục điều chỉnh lương" : $"Ký hợp đồng ({contract.ContractType})",
                            DepartmentName = contract.Employee.Department?.DepartmentName ?? "",
                            PositionTitle = contract.Employee.Position?.PositionTitle ?? "",
                            SalaryGradeStep = $"{contract.Employee.SalaryGradeCode} - Bậc {contract.Employee.SalaryStepNumber}",
                            OfficialSalary = contract.OfficialSalary,
                            ReferenceCode = contract.ContractNumber,
                            Note = contract.RenewalEvaluationNote ?? "Hợp đồng đã được phê duyệt hiệu lực"
                        });
                    });
                }

                await _audit.LogAsync("CONTRACT_APPROVE", "LaborContracts", contract.ContractNumber, "PendingApproval", "Active");
                await tx.CommitAsync();

                bool sent = await _notify.SendAsync("nhansu",
                    $"HĐLĐ {contract.ContractNumber} đã được phê duyệt",
                    $"Hợp đồng của {contract.Employee?.FullName} đã có hiệu lực chính thức.");

                if (!sent)
                {
                    TempData["Warning"] = "Lưu hợp đồng thành công; thông báo điện tử đang trong hàng đợi gửi lại";
                }
                else
                {
                    TempData["Success"] = "Phê duyệt hợp đồng lao động thành công";
                }
            }
            catch
            {
                await tx.RollbackAsync();
                TempData["Error"] = "Phê duyệt hợp đồng thất bại, đã hoàn tác giao dịch.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> Reject(int id, string? rejectReason)
        {
            if (string.IsNullOrWhiteSpace(rejectReason))
            {
                TempData["Error"] = "Vui lòng nhập bắt buộc Lý do từ chối hợp đồng.";
                return RedirectToAction(nameof(Index));
            }

            var contract = await _db.LaborContracts.Include(c => c.Employee).FirstOrDefaultAsync(c => c.ContractId == id);
            if (contract != null)
            {
                contract.ContractStatus = "Rejected";
                contract.RejectReason = rejectReason.Trim();
                await _db.SaveChangesAsync();

                await _audit.LogAsync("CONTRACT_REJECT", "LaborContracts", contract.ContractNumber, "PendingApproval", $"Rejected: {contract.RejectReason}");
                await _notify.SendAsync("nhansu", $"Từ chối HĐLĐ {contract.ContractNumber}", $"Lý do: {contract.RejectReason}");
                TempData["Success"] = $"Đã từ chối hợp đồng {contract.ContractNumber} và gửi phản hồi cho chuyên viên nhân sự.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunExpiryScan()
        {
            string msg = await ScheduledJobsService.RunAllJobsOnceAsync(_services);
            TempData["Success"] = $"Đã hoàn tất quét cảnh báo hợp đồng sắp hết hạn: {msg}";
            return RedirectToAction(nameof(Index), new { status = "ExpiringSoon" });
        }

        [HttpGet]
        public async Task<IActionResult> Print(int id)
        {
            var contract = await _db.LaborContracts
                .Include(c => c.Employee).ThenInclude(e => e!.Department)
                .Include(c => c.Employee).ThenInclude(e => e!.Position)
                .Include(c => c.ApprovedByEmployee)
                .FirstOrDefaultAsync(c => c.ContractId == id);

            if (contract == null) return RedirectToAction(nameof(Index));

            ViewBag.Template = _store.Read().PrintTemplates.FirstOrDefault(t => t.TemplateCode == "CONTRACT") ?? new PrintTemplateItem();
            return View(contract);
        }

        private async Task<string?> SaveScanFileAsync(IFormFile? file)
        {
            if (file == null || file.Length == 0) return null;
            string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png" };
            if (file.Length > 5 * 1024 * 1024 || !allowed.Contains(ext)) return null;

            string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "contracts");
            Directory.CreateDirectory(dir);
            string fname = $"{Guid.NewGuid():N}{ext}";
            using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
            await file.CopyToAsync(stream);
            return $"/uploads/contracts/{fname}";
        }

        public static int GetMaxProbationDays(string? educationLevel) => educationLevel switch
        {
            "Manager" => 180,
            "CollegeOrAbove" => 60,
            "Intermediate" => 30,
            _ => 6
        };
    }
}
