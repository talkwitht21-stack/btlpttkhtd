using System.Text.Json;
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
    /// Xử lý quy trình nghỉ việc (Offboarding): nộp đơn đính kèm tệp hoặc doanh nghiệp chủ động khởi tạo chấm dứt HĐLĐ,
    /// kiểm tra thời hạn báo trước, phê duyệt đa cấp, xác nhận bàn giao theo đơn vị phụ trách, tất toán công nợ/trợ cấp thôi việc,
    /// báo giảm BHXH, hẹn khóa tài khoản và in Biên bản bàn giao + Phiếu tất toán nghỉ việc.
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class ResignationsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public ResignationsController(
            AppDbContext db,
            AppJsonStore store,
            ScopeService scope,
            AuditService audit,
            NotificationService notify,
            IWebHostEnvironment env)
        {
            _db = db;
            _store = store;
            _scope = scope;
            _audit = audit;
            _notify = notify;
            _env = env;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var query = _db.LeaveRequests
                .Include(l => l.Employee).ThenInclude(e => e!.Department)
                .Include(l => l.Employee).ThenInclude(e => e!.Position)
                .Where(l => l.RequestType == "Resignation")
                .AsQueryable();

            if (_scope.CurrentDataScope != "Company")
            {
                var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.AsQueryable());
                var empIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();
                query = query.Where(l => empIds.Contains(l.EmployeeId));
            }

            var list = await query.OrderByDescending(l => l.LeaveRequestId).ToListAsync();

            int? myEmpId = _scope.CurrentEmployeeId;
            if (myEmpId.HasValue)
            {
                ViewBag.CurrentEmployee = await _db.Employees
                    .Include(e => e.Department)
                    .Include(e => e.Position)
                    .Include(e => e.LaborContracts)
                    .FirstOrDefaultAsync(e => e.EmployeeId == myEmpId.Value);
            }

            ViewBag.ActiveEmployees = await _db.Employees
                .Where(e => e.WorkStatus == "Active" || e.WorkStatus == "Probation")
                .OrderBy(e => e.FullName)
                .ToListAsync();
            ViewBag.IsHr = _scope.IsHrRole;

            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Submit(
            int? targetEmployeeId,
            DateTime lastWorkingDate,
            string reason,
            bool compensationConsent = false,
            bool isEmployerInitiated = false,
            IFormFile? attachmentFile = null)
        {
            int empId = (_scope.IsHrRole && targetEmployeeId.HasValue)
                ? targetEmployeeId.Value
                : (_scope.CurrentEmployeeId ?? 0);

            var emp = await _db.Employees
                .Include(e => e.LaborContracts)
                .Include(e => e.RewardDisciplines)
                .FirstOrDefaultAsync(e => e.EmployeeId == empId);

            if (emp == null || emp.WorkStatus == "Resigned")
            {
                TempData["Error"] = "Hồ sơ nhân sự không hợp lệ hoặc đã nghỉ việc.";
                return RedirectToAction(nameof(Index));
            }

            bool underDiscipline = !isEmployerInitiated && (emp.WorkStatus == "Suspended" ||
                emp.RewardDisciplines.Any(r =>
                    (r.DecisionType == "Suspension" && r.DecisionStatus == "Approved") ||
                    ((r.DecisionType == "Discipline" || r.DecisionType == "Suspension") && r.DecisionStatus.StartsWith("Pending"))));

            if (underDiscipline)
            {
                TempData["Error"] = "Không thể nộp đơn xin nghỉ việc do nhân sự đang trong thời gian xử lý kỷ luật/tạm đình chỉ công tác.";
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "Vui lòng nhập lý do chấm dứt hợp đồng / xin nghỉ việc.";
                return RedirectToAction(nameof(Index));
            }

            var activeContract = emp.LaborContracts
                .Where(c => c.ContractType != "Appendix" && (c.ContractStatus == "Active" || c.ContractStatus == "ExpiringSoon"))
                .OrderByDescending(c => c.StartDate)
                .FirstOrDefault();

            int requiredNotice = 3;
            if (activeContract != null)
            {
                if (activeContract.ContractType == "Indefinite")
                {
                    requiredNotice = 45;
                }
                else if (activeContract.ContractType == "FixedTerm")
                {
                    double months = activeContract.EndDate.HasValue
                        ? (activeContract.EndDate.Value - activeContract.StartDate).TotalDays / 30.0
                        : 12;
                    requiredNotice = months >= 12 ? 30 : 3;
                }
            }

            int actualNotice = (int)(lastWorkingDate.Date - DateTime.Today).TotalDays;
            bool isUrgent = !isEmployerInitiated && actualNotice < requiredNotice;

            if (isUrgent && !compensationConsent)
            {
                TempData["Error"] = $"Hợp đồng yêu cầu báo trước tối thiểu {requiredNotice} ngày (hiện tại báo trước {actualNotice} ngày). Nếu xin nghỉ gấp, vui lòng tích chọn 'Tôi đồng ý với điều khoản bồi thường vi phạm thời hạn báo trước'.";
                return RedirectToAction(nameof(Index));
            }

            string? savedAttachment = null;
            if (attachmentFile != null && attachmentFile.Length > 0)
            {
                string ext = Path.GetExtension(attachmentFile.FileName).ToLowerInvariant();
                string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png" };
                if (attachmentFile.Length <= 5 * 1024 * 1024 && allowed.Contains(ext))
                {
                    string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "resignations");
                    Directory.CreateDirectory(dir);
                    string fname = $"{Guid.NewGuid():N}{ext}";
                    using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                    await attachmentFile.CopyToAsync(stream);
                    savedAttachment = $"/uploads/resignations/{fname}";
                }
            }

            var offboarding = new OffboardingDto
            {
                IsEmployerInitiated = _scope.IsHrRole && isEmployerInitiated,
                RequiredNoticeDays = requiredNotice,
                ActualNoticeDays = actualNotice,
                IsUrgentResignation = isUrgent,
                CompensationConsent = compensationConsent,
                UrgentReason = isUrgent ? reason.Trim() : null,
                ManagerApproved = _scope.IsHrRole && isEmployerInitiated,
                ManagerApprovedAt = (_scope.IsHrRole && isEmployerInitiated) ? DateTime.Now : null
            };

            var req = new LeaveRequest
            {
                EmployeeId = emp.EmployeeId,
                RequestType = "Resignation",
                FromDate = DateTime.Today,
                ToDate = lastWorkingDate.Date,
                TotalDays = Math.Max(0, actualNotice),
                Reason = reason.Trim(),
                AttachmentPath = savedAttachment,
                OffboardingJson = JsonSerializer.Serialize(offboarding),
                CreatedAt = DateTime.Now,
                RequestStatus = (_scope.IsHrRole && isEmployerInitiated) ? "PendingHrDirector" : "Pending"
            };

            _db.LeaveRequests.Add(req);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("RESIGNATION_SUBMIT", "LeaveRequests", req.LeaveRequestId.ToString(), null,
                $"Emp={emp.EmployeeCode}; LastDay={lastWorkingDate:yyyy-MM-dd}; Urgent={isUrgent}; EmployerInitiated={offboarding.IsEmployerInitiated}");
            await _notify.SendAsync(req.RequestStatus == "PendingHrDirector" ? "gdnhansu" : "truongphong",
                $"Hồ sơ nghỉ việc mới: {emp.FullName}" + (isUrgent ? " [Nghỉ gấp]" : ""),
                $"Ngày làm việc cuối: {lastWorkingDate:dd/MM/yyyy}. Lý do: {reason}");

            TempData["Success"] = "Gửi đơn xin nghỉ việc thành công";
            return RedirectToAction(nameof(Details), new { id = req.LeaveRequestId });
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var req = await _db.LeaveRequests
                .Include(l => l.Employee).ThenInclude(e => e!.Department)
                .Include(l => l.Employee).ThenInclude(e => e!.Position)
                .Include(l => l.Employee).ThenInclude(e => e!.LaborContracts)
                .FirstOrDefaultAsync(l => l.LeaveRequestId == id && l.RequestType == "Resignation");

            if (req == null) return RedirectToAction(nameof(Index));

            var dto = string.IsNullOrEmpty(req.OffboardingJson)
                ? new OffboardingDto()
                : (JsonSerializer.Deserialize<OffboardingDto>(req.OffboardingJson) ?? new OffboardingDto());

            if ((req.RequestStatus == "HandoverDone" || req.RequestStatus == "Completed") && !dto.SettlementApproved && dto.Average6MonthSalary == 0)
            {
                await PopulateSettlementPreviewAsync(req.Employee!, req.ToDate, dto);
            }

            ViewBag.Offboarding = dto;
            ViewBag.IsManager = _scope.IsDeptManager || _scope.IsHrDirector;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsHr = _scope.IsHrRole;
            ViewBag.IsCb = _scope.IsCbRole || _scope.IsAccountant;
            ViewBag.IsSysAdmin = _scope.IsSysAdmin;
            ViewBag.CanWithdraw = _scope.CurrentEmployeeId == req.EmployeeId &&
                                  (req.RequestStatus == "Pending" || req.RequestStatus == "PendingHrDirector");

            return View(req);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ManagerApprove(int id)
        {
            var req = await _db.LeaveRequests.Include(l => l.Employee).FirstOrDefaultAsync(l => l.LeaveRequestId == id);
            if (req == null || req.RequestStatus != "Pending") return RedirectToAction(nameof(Index));

            var dto = JsonSerializer.Deserialize<OffboardingDto>(req.OffboardingJson ?? "{}") ?? new OffboardingDto();
            dto.ManagerApproved = true;
            dto.ManagerApprovedAt = DateTime.Now;

            req.OffboardingJson = JsonSerializer.Serialize(dto);
            req.RequestStatus = "PendingHrDirector";
            await _db.SaveChangesAsync();

            await _audit.LogAsync("RESIGNATION_MGR_APPROVE", "LeaveRequests", id.ToString(), "Pending", "PendingHrDirector");
            await _notify.SendAsync("gdnhansu", $"Trình duyệt nghỉ việc cấp 2: {req.Employee?.FullName}", "Trưởng bộ phận đã đồng ý, chờ Giám đốc Nhân sự phê duyệt.");

            TempData["Success"] = "Trưởng bộ phận đã đồng ý duyệt. Hồ sơ đã chuyển tới Giám đốc Nhân sự.";
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> HrDirectorApprove(int id)
        {
            var req = await _db.LeaveRequests.Include(l => l.Employee).FirstOrDefaultAsync(l => l.LeaveRequestId == id);
            if (req == null) return RedirectToAction(nameof(Index));

            var dto = JsonSerializer.Deserialize<OffboardingDto>(req.OffboardingJson ?? "{}") ?? new OffboardingDto();
            dto.HrDirectorApproved = true;
            dto.HrDirectorApprovedAt = DateTime.Now;
            dto.Checklist = new List<HandoverCheckItem>
            {
                new() { Code = "HO-01", Category = "Công việc", ItemName = "Bàn giao hồ sơ, mã nguồn và tài liệu chuyên môn cho bộ phận", ResponsibleUnit = "Trưởng bộ phận" },
                new() { Code = "HO-02", Category = "Tài sản IT", ItemName = "Thu hồi máy tính xách tay, thiết bị ngoại vi và khóa VPN nội bộ", ResponsibleUnit = "Bộ phận CNTT / Hành chính" },
                new() { Code = "HO-03", Category = "Hành chính", ItemName = "Thu hồi thẻ từ nhân viên, thẻ gửi xe và chìa khóa tủ cá nhân", ResponsibleUnit = "Phòng Hành chính - Nhân sự" },
                new() { Code = "HO-04", Category = "Công nợ", ItemName = "Đối chiếu hoàn ứng công tác phí và các khoản tạm ứng", ResponsibleUnit = "Phòng Kế toán / Tiền lương" }
            };

            req.ApproverEmployeeId = _scope.CurrentEmployeeId;
            req.OffboardingJson = JsonSerializer.Serialize(dto);
            req.RequestStatus = "Handover";
            await _db.SaveChangesAsync();

            await _audit.LogAsync("RESIGNATION_HRDIR_APPROVE", "LeaveRequests", id.ToString(), "PendingHrDirector", "Handover");
            await _notify.SendAsync("nhansu", $"Kích hoạt bàn giao nghỉ việc: {req.Employee?.FullName}", "Đã sinh danh mục kiểm tra bàn giao 4 hạng mục.");

            TempData["Success"] = "Giám đốc Nhân sự đã phê duyệt nghỉ việc và khởi tạo danh mục kiểm tra bàn giao.";
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reject(int id, string? rejectReason)
        {
            if (string.IsNullOrWhiteSpace(rejectReason) || rejectReason.Trim().Length < 10)
            {
                TempData["Error"] = "Lý do từ chối đơn xin nghỉ việc bắt buộc tối thiểu 10 ký tự.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var req = await _db.LeaveRequests.Include(l => l.Employee).FirstOrDefaultAsync(l => l.LeaveRequestId == id);
            if (req != null)
            {
                req.RequestStatus = "Rejected";
                req.RejectReason = rejectReason.Trim();
                await _db.SaveChangesAsync();

                await _audit.LogAsync("RESIGNATION_REJECT", "LeaveRequests", id.ToString(), null, req.RejectReason);
                await _notify.SendAsync("nhanvien1", "Đơn xin nghỉ việc bị từ chối", $"Lý do: {req.RejectReason}");
                TempData["Warning"] = "Đã cập nhật trạng thái hồ sơ nghỉ việc thành Bị từ chối.";
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Withdraw(int id)
        {
            var req = await _db.LeaveRequests.FindAsync(id);
            if (req != null && (req.RequestStatus == "Pending" || req.RequestStatus == "PendingHrDirector"))
            {
                req.RequestStatus = "Withdrawn";
                await _db.SaveChangesAsync();
                await _audit.LogAsync("RESIGNATION_WITHDRAW", "LeaveRequests", id.ToString(), null, "Nhân viên chủ động rút đơn nghỉ việc");
                TempData["Success"] = "Đã rút lại đơn xin nghỉ việc thành công.";
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateChecklist(int id, List<string>? completedCodes)
        {
            completedCodes ??= new List<string>();
            var req = await _db.LeaveRequests.FindAsync(id);
            if (req == null) return RedirectToAction(nameof(Index));

            var dto = JsonSerializer.Deserialize<OffboardingDto>(req.OffboardingJson ?? "{}") ?? new OffboardingDto();
            foreach (var item in dto.Checklist)
            {
                bool checkedNow = completedCodes.Contains(item.Code);
                if (checkedNow && !item.IsCompleted)
                {
                    item.ConfirmedBy = _scope.CurrentUsername;
                    item.ConfirmedAt = DateTime.Now;
                }
                item.IsCompleted = checkedNow;
            }

            req.OffboardingJson = JsonSerializer.Serialize(dto);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Đã lưu tiến độ danh mục bàn giao theo bộ phận xác nhận.";
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmHandoverItem(int id, string code)
        {
            var req = await _db.LeaveRequests.FindAsync(id);
            if (req == null) return RedirectToAction(nameof(Index));

            var dto = JsonSerializer.Deserialize<OffboardingDto>(req.OffboardingJson ?? "{}") ?? new OffboardingDto();
            var item = dto.Checklist.FirstOrDefault(c => c.Code == code);
            if (item != null && !item.IsCompleted)
            {
                item.IsCompleted = true;
                item.ConfirmedBy = _scope.CurrentUsername;
                item.ConfirmedAt = DateTime.Now;
                req.OffboardingJson = JsonSerializer.Serialize(dto);
                await _db.SaveChangesAsync();
                TempData["Success"] = $"Đã ký xác nhận hoàn tất hạng mục bàn giao {code}.";
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmHandoverComplete(int id)
        {
            var req = await _db.LeaveRequests.FindAsync(id);
            if (req == null) return RedirectToAction(nameof(Index));

            var dto = JsonSerializer.Deserialize<OffboardingDto>(req.OffboardingJson ?? "{}") ?? new OffboardingDto();
            if (dto.Checklist.Count == 0 || dto.Checklist.Any(c => !c.IsCompleted))
            {
                TempData["Error"] = "Không thể hoàn tất thủ tục: Vẫn còn tài sản/công nợ chưa được xác nhận bàn giao.";
                return RedirectToAction(nameof(Details), new { id });
            }

            dto.HandoverConfirmedByHr = true;
            dto.HandoverConfirmedAt = DateTime.Now;
            req.OffboardingJson = JsonSerializer.Serialize(dto);
            req.RequestStatus = "HandoverDone";
            await _db.SaveChangesAsync();

            await _audit.LogAsync("RESIGNATION_HANDOVER_DONE", "LeaveRequests", id.ToString(), "Handover", "HandoverDone");
            await _notify.SendAsync("tienluong", $"Đề nghị chốt công & tất toán nghỉ việc (#{id})", "Hồ sơ đã bàn giao đủ 100% tài sản.");
            TempData["Success"] = "Đã xác nhận hoàn tất bàn giao. Chuyển sang bước Chốt công & Tất toán tài chính.";
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FinalizeSettlement(int id, decimal debtDeduction = 0m)
        {
            var req = await _db.LeaveRequests
                .Include(l => l.Employee).ThenInclude(e => e!.LaborContracts)
                .Include(l => l.Employee).ThenInclude(e => e!.InsuranceProfile)
                .Include(l => l.Employee).ThenInclude(e => e!.UserAccount)
                .FirstOrDefaultAsync(l => l.LeaveRequestId == id);

            if (req == null || req.Employee == null || req.RequestStatus != "HandoverDone")
            {
                TempData["Error"] = "Hồ sơ phải hoàn tất bàn giao trước khi tất toán tài chính.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var dto = JsonSerializer.Deserialize<OffboardingDto>(req.OffboardingJson ?? "{}") ?? new OffboardingDto();
            await PopulateSettlementPreviewAsync(req.Employee, req.ToDate, dto);
            dto.DebtDeduction = Math.Max(0m, debtDeduction);
            dto.TotalNetSettlement = Math.Round(dto.SalaryPayable + dto.UnusedLeavePayable + dto.SeveranceAllowance - dto.DebtDeduction, 0, MidpointRounding.AwayFromZero);
            dto.SettlementApproved = true;
            dto.CompletedAt = DateTime.Now;
            dto.DecisionNumber = $"QDTV-{DateTime.Now:yyyy}-{req.LeaveRequestId:D3}";

            using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                req.OffboardingJson = JsonSerializer.Serialize(dto);
                req.RequestStatus = "Completed";

                req.Employee.WorkStatus = "Resigned";
                req.Employee.ResignationDate = req.ToDate;
                foreach (var c in req.Employee.LaborContracts.Where(x => x.ContractStatus == "Active" || x.ContractStatus == "ExpiringSoon"))
                {
                    c.ContractStatus = "Terminated";
                    c.EndDate = req.ToDate;
                    c.IsExpiringSoon = false;
                }

                _db.RewardDisciplines.Add(new RewardDiscipline
                {
                    DecisionNumber = dto.DecisionNumber,
                    EmployeeId = req.EmployeeId,
                    ApproverEmployeeId = _scope.CurrentEmployeeId,
                    DecisionType = "Termination",
                    Amount = dto.TotalNetSettlement,
                    EffectiveDate = req.ToDate,
                    IsTaxable = false,
                    IsAppliedToProfile = true,
                    Reason = $"Chấm dứt HĐLĐ và tất toán quyền lợi nghỉ việc (Trợ cấp thôi việc: {dto.SeveranceAllowance:N0} VND)",
                    DecisionStatus = "Approved"
                });

                if (req.Employee.InsuranceProfile != null)
                {
                    int m = req.ToDate.Month;
                    int y = req.ToDate.Year;
                    var existingAdj = await _db.InsuranceAdjustments.FirstOrDefaultAsync(a =>
                        a.InsuranceProfileId == req.Employee.InsuranceProfile.InsuranceProfileId &&
                        a.PeriodMonth == m && a.PeriodYear == y);

                    if (existingAdj == null)
                    {
                        _db.InsuranceAdjustments.Add(new InsuranceAdjustment
                        {
                            InsuranceProfileId = req.Employee.InsuranceProfile.InsuranceProfileId,
                            PeriodMonth = m,
                            PeriodYear = y,
                            ChangeType = "Decrease",
                            InsuranceSalaryBase = Math.Min(dto.Average6MonthSalary, 50600000m),
                            EmployerRate = 21.5m,
                            EmployeeRate = 10.5m,
                            Note = $"Báo giảm tự động do chấm dứt HĐLĐ theo {dto.DecisionNumber}",
                            AdjustmentStatus = "Draft"
                        });
                    }
                }

                if (req.Employee.UserAccount != null)
                {
                    DateTime lockMoment = req.ToDate.Date.AddDays(1);
                    req.Employee.UserAccount.ScheduledLockAt = lockMoment;
                    if (lockMoment <= DateTime.Now)
                    {
                        req.Employee.UserAccount.AccountStatus = "Inactive";
                    }
                }

                await _db.SaveChangesAsync();
                await _audit.LogAsync("RESIGNATION_COMPLETED", "LeaveRequests", id.ToString(), "HandoverDone",
                    $"Completed; Decision={dto.DecisionNumber}; NetSettlement={dto.TotalNetSettlement:N0}");
                await tx.CommitAsync();

                bool sent = await _notify.SendAsync(req.Employee.UserAccount?.Username ?? "ALL",
                    $"Quyết định chấm dứt HĐLĐ {dto.DecisionNumber}",
                    $"Tổng số tiền tất toán quyền lợi nghỉ việc: {dto.TotalNetSettlement:N0} VND (thanh toán trong vòng 14 ngày theo quy định).");

                if (!sent)
                {
                    TempData["Warning"] = "Xử lý nghỉ việc thành công; thông báo điện tử đang trong hàng đợi gửi lại.";
                }
                else
                {
                    TempData["Success"] = $"Hoàn tất thủ tục nghỉ việc cho {req.Employee.FullName}! Đã sinh Quyết định {dto.DecisionNumber} và báo giảm BHXH.";
                }
            }
            catch
            {
                await tx.RollbackAsync();
                TempData["Error"] = "Lỗi khi hoàn tất thủ tục nghỉ việc, hệ thống đã hoàn tác giao dịch.";
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpGet]
        public async Task<IActionResult> Print(int id)
        {
            var req = await _db.LeaveRequests
                .Include(l => l.Employee).ThenInclude(e => e!.Department)
                .Include(l => l.Employee).ThenInclude(e => e!.Position)
                .FirstOrDefaultAsync(l => l.LeaveRequestId == id);
            if (req == null) return RedirectToAction(nameof(Index));

            ViewBag.Offboarding = JsonSerializer.Deserialize<OffboardingDto>(req.OffboardingJson ?? "{}") ?? new OffboardingDto();
            ViewBag.Template = _store.Read().PrintTemplates.FirstOrDefault(t => t.TemplateCode == "HANDOVER") ?? new PrintTemplateItem();
            return View(req);
        }

        private async Task PopulateSettlementPreviewAsync(Employee emp, DateTime lastWorkDate, OffboardingDto dto)
        {
            var contract = emp.LaborContracts
                .Where(c => c.ContractType != "Appendix")
                .OrderByDescending(c => c.StartDate)
                .FirstOrDefault();

            decimal baseSal = contract?.OfficialSalary ?? 15000000m;
            dto.Average6MonthSalary = baseSal;

            decimal workDays = await _db.AttendanceRecords
                .Where(a => a.EmployeeId == emp.EmployeeId && a.WorkDate.Month == lastWorkDate.Month && a.WorkDate.Year == lastWorkDate.Year)
                .SumAsync(a => (decimal?)a.WorkUnit) ?? 10m;

            dto.FinalMonthWorkDays = workDays;
            dto.SalaryPayable = Math.Round((baseSal / 26m) * workDays, 0, MidpointRounding.AwayFromZero);

            int monthsInYear = lastWorkDate.Month;
            int seniorityBonus = Math.Max(0, (int)((lastWorkDate - emp.HireDate).TotalDays / 365.25) / 5);
            decimal accruedLeave = monthsInYear + seniorityBonus + emp.CarryOverLeaveDays + emp.CompensatoryLeaveDays;
            decimal usedLeave = await _db.LeaveRequests
                .Where(l => l.EmployeeId == emp.EmployeeId && l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved" && l.FromDate.Year == lastWorkDate.Year)
                .SumAsync(l => (decimal?)l.TotalDays) ?? 0m;

            dto.UnusedLeaveDays = Math.Max(0m, accruedLeave - usedLeave);
            dto.UnusedLeavePayable = Math.Round((baseSal / 26m) * dto.UnusedLeaveDays, 0, MidpointRounding.AwayFromZero);

            double totalMonthsWorked = (lastWorkDate - emp.HireDate).TotalDays / 30.4375;
            if (totalMonthsWorked >= 12.0)
            {
                int fullYears = (int)(totalMonthsWorked / 12);
                double remMonths = totalMonthsWorked - (fullYears * 12);
                decimal calcYears = fullYears + (remMonths > 6 ? 1.0m : (remMonths >= 1 ? 0.5m : 0m));
                dto.YearsOfServiceForSeverance = calcYears;
                dto.SeveranceAllowance = Math.Round(calcYears * 0.5m * dto.Average6MonthSalary, 0, MidpointRounding.AwayFromZero);
            }
            else
            {
                dto.YearsOfServiceForSeverance = 0m;
                dto.SeveranceAllowance = 0m;
            }

            dto.TotalNetSettlement = dto.SalaryPayable + dto.UnusedLeavePayable + dto.SeveranceAllowance - dto.DebtDeduction;
        }
    }
}
