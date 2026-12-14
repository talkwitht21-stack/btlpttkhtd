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
    /// Quản lý hợp đồng lao động và phụ lục điều chỉnh, kiểm tra quy định thời hạn/thử việc và cảnh báo hết hạn.
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class ContractsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IServiceProvider _services;

        public ContractsController(
            AppDbContext db,
            EncryptionService enc,
            ScopeService scope,
            AuditService audit,
            NotificationService notify,
            IServiceProvider services)
        {
            _db = db;
            _enc = enc;
            _scope = scope;
            _audit = audit;
            _notify = notify;
            _services = services;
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

        /// <summary>
        /// Tạo mới và trình duyệt hợp đồng lao động.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> Create(LaborContract input, string submitMode = "Submit")
        {
            string cleanNo = (input.ContractNumber ?? "").Trim().ToUpper();

            // Kiểm tra trùng số hợp đồng hoặc thời hạn hiệu lực không hợp lệ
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

            // Kiểm tra thời gian thử việc tối đa theo trình độ và lương thử việc >= 85% lương chính thức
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
                input.InsuranceSalary = 0m; // Thử việc chưa trích đóng BHXH bắt buộc
            }
            else
            {
                input.ProbationSalary = null;
                if (input.InsuranceSalary <= 0) input.InsuranceSalary = Math.Min(input.OfficialSalary, 50600000m);
            }

            // HĐLĐ xác định thời hạn <= 36 tháng và tối đa 02 lần liên tiếp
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

            // Kiểm tra không trùng lặp khoảng thời gian với HĐLĐ đang hiệu lực (trừ trường hợp ký nối tiếp sau ngày kết thúc HĐ hiện tại)
            bool hasOverlap = await _db.LaborContracts.AnyAsync(c =>
                c.EmployeeId == input.EmployeeId &&
                c.ContractType != "Appendix" &&
                (c.ContractStatus == "Active" || c.ContractStatus == "ExpiringSoon") &&
                (!c.EndDate.HasValue || input.StartDate.Date <= c.EndDate.Value.Date));

            if (hasOverlap && input.ContractType != "Indefinite")
            {
                // Cho phép trình duyệt HĐ gia hạn nếu ngày bắt đầu mới > ngày kết thúc HĐ cũ; chặn nếu chồng lấn
                TempData["Error"] = "Ngày bắt đầu hợp đồng mới chồng lấn với hợp đồng đang hiệu lực hiện tại của nhân viên.";
                return RedirectToAction(nameof(Index));
            }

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
                    // Đưa thông báo vào hàng đợi gửi lại khi dịch vụ thông báo gián đoạn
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
        /// Tạo phụ lục hợp đồng để điều chỉnh lương hoặc phụ cấp gắn với HĐLĐ gốc đang hiệu lực.
        /// </summary>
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

        /// <summary>
        /// Giám đốc Nhân sự phê duyệt HĐLĐ / Phụ lục: kích hoạt hiệu lực, hết hạn hợp đồng cũ và đồng bộ lương.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> Approve(int id)
        {
            var contract = await _db.LaborContracts
                .Include(c => c.Employee)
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

                    // Ghi nhận quyết định điều chỉnh lương để phân hệ Tính lương tự tách kỳ nếu hiệu lực giữa tháng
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
                        Reason = $"Điều chỉnh lương theo Phụ lục HĐLĐ {contract.ContractNumber}",
                        DecisionStatus = "Approved"
                    });
                }
                else
                {
                    // Chuyển hợp đồng cũ đang hiệu lực (nếu có) sang Hết hiệu lực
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

        /// <summary>
        /// Từ chối phê duyệt hợp đồng kèm lý do bắt buộc.
        /// </summary>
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

        /// <summary>
        /// Kích hoạt tác vụ quét hợp đồng sắp hết hạn ngay trên giao diện HĐLĐ.
        /// </summary>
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
            return View(contract);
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
