using HRMS.Data;
using HRMS.Models;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Quản lý 8 loại đơn từ trực tuyến (Phép năm, Việc riêng hưởng lương, Ốm đau BHXH, Thai sản, Không lương,
    /// Đi muộn/Về sớm, Giải trình chấm công, Đi công tác, Tăng ca có kiểm tra trần OT tháng ≤ 40h / năm ≤ 200h & tùy chọn Nghỉ bù),
    /// hỗ trợ Ủy quyền phê duyệt có thời hạn khi Trưởng bộ phận vắng mặt và tự động đồng bộ sang bảng chấm công khi được phê duyệt.
    /// </summary>
    [Authorize]
    public class LeaveRequestsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public LeaveRequestsController(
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
        [HasPermission(HrmsModules.Attendance, "View")]
        public async Task<IActionResult> Index(string? requestType, string? status)
        {
            var storeData = _store.Read();
            int? myEmpId = _scope.CurrentEmployeeId;

            // Các ủy quyền phê duyệt đang hiệu lực cho người dùng hiện tại
            var activeDelegationsToMe = myEmpId.HasValue
                ? storeData.ApprovalDelegations
                    .Where(d => d.IsActive && d.ToEmployeeId == myEmpId.Value && d.FromDate.Date <= DateTime.Today && d.ToDate.Date >= DateTime.Today)
                    .ToList()
                : new List<ApprovalDelegationItem>();

            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.AsQueryable());
            var empIds = await empQuery.Select(e => e.EmployeeId).ToHashSetAsync();

            // Nếu nhận ủy quyền từ Trưởng bộ phận khác -> được thấy thêm đơn chờ duyệt của Trưởng bộ phận đó
            if (activeDelegationsToMe.Count > 0)
            {
                var delegatorIds = activeDelegationsToMe.Select(d => d.FromEmployeeId).ToList();
                var delegatedDeptIds = await _db.Departments
                    .Where(d => d.ManagerEmployeeId.HasValue && delegatorIds.Contains(d.ManagerEmployeeId.Value))
                    .Select(d => d.DepartmentId)
                    .ToListAsync();
                var extraEmpIds = await _db.Employees
                    .Where(e => delegatedDeptIds.Contains(e.DepartmentId))
                    .Select(e => e.EmployeeId)
                    .ToListAsync();
                foreach (int eid in extraEmpIds) empIds.Add(eid);
            }

            var query = _db.LeaveRequests
                .Include(l => l.Employee).ThenInclude(e => e!.Department)
                .Include(l => l.ApproverEmployee)
                .Where(l => l.RequestType != "Resignation" && empIds.Contains(l.EmployeeId))
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(requestType))
            {
                query = query.Where(l => l.RequestType == requestType);
            }
            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(l => l.RequestStatus == status);
            }

            var list = await query.OrderByDescending(l => l.LeaveRequestId).ToListAsync();

            ViewBag.RequestType = requestType;
            ViewBag.Status = status;
            ViewBag.CanApprove = _scope.IsDeptManager || _scope.IsHrDirector || activeDelegationsToMe.Count > 0;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsManager = _scope.IsDeptManager || _scope.IsHrDirector;
            ViewBag.CurrentEmployeeId = myEmpId;
            ViewBag.Delegations = storeData.ApprovalDelegations.OrderByDescending(d => d.Id).ToList();
            ViewBag.ManagerCandidates = await _db.Employees.Where(e => e.WorkStatus == "Active").OrderBy(e => e.FullName).ToListAsync();

            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            string requestType,
            DateTime fromDate,
            DateTime toDate,
            decimal totalDays,
            string reason,
            bool isCompensatoryOt = false,
            IFormFile? attachmentFile = null,
            string? returnToEss = null)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Error"] = "Tài khoản kỹ thuật độc lập không có hồ sơ gửi đơn cá nhân.";
                return RedirectAfterAction(returnToEss);
            }

            if (toDate.Date < fromDate.Date || totalDays <= 0 || string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "Khoảng ngày, số lượng ngày/giờ hoặc lý do đơn từ không hợp lệ.";
                return RedirectAfterAction(returnToEss);
            }

            bool frozen = await _db.TimesheetPeriods.AnyAsync(t => t.PeriodMonth == fromDate.Month && t.PeriodYear == fromDate.Year && t.IsLocked);
            if (frozen)
            {
                TempData["Error"] = $"Kỳ bảng công tháng {fromDate:MM/yyyy} đã khóa sổ, không thể tạo đơn mới lùi vào kỳ đã khóa.";
                return RedirectAfterAction(returnToEss);
            }

            var storeData = _store.Read();
            var emp = await _db.Employees.Include(e => e.Department).FirstAsync(e => e.EmployeeId == empId.Value);

            // 1. Kiểm tra số dư phép năm & phép nghỉ bù
            if (requestType == "AnnualLeave")
            {
                int seniorityBonus = Math.Max(0, (int)((DateTime.Today - emp.HireDate).TotalDays / 365.25) / 5);
                decimal carryOver = DateTime.Today.Month <= 3 ? emp.CarryOverLeaveDays : 0m;
                decimal accrued = DateTime.Today.Month + seniorityBonus + carryOver + emp.CompensatoryLeaveDays;
                decimal used = await _db.LeaveRequests
                    .Where(l => l.EmployeeId == emp.EmployeeId && l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved" && l.FromDate.Year == DateTime.Today.Year)
                    .SumAsync(l => (decimal?)l.TotalDays) ?? 0m;

                if (totalDays > (accrued - used))
                {
                    TempData["Error"] = $"Số ngày phép khả dụng không đủ (Còn lại: {accrued - used} ngày gồm cả phép bù). Vui lòng chọn Nghỉ không lương.";
                    return RedirectAfterAction(returnToEss);
                }
            }

            // 2. Kiểm tra trần giờ làm thêm (OT) theo Điều 107 Bộ luật Lao động 2019 (Tháng ≤ 40h, Năm ≤ 200h)
            if (requestType == "Overtime")
            {
                decimal otHoursRequested = totalDays; // Đối với đơn Overtime, trường totalDays biểu thị số giờ tăng ca đăng ký
                decimal monthOt = await _db.AttendanceRecords
                    .Where(a => a.EmployeeId == emp.EmployeeId && a.WorkDate.Month == fromDate.Month && a.WorkDate.Year == fromDate.Year)
                    .SumAsync(a => (decimal?)a.OvertimeHours) ?? 0m;
                decimal yearOt = await _db.AttendanceRecords
                    .Where(a => a.EmployeeId == emp.EmployeeId && a.WorkDate.Year == fromDate.Year)
                    .SumAsync(a => (decimal?)a.OvertimeHours) ?? 0m;

                decimal maxMonth = storeData.Parameters.MaxMonthlyOtHours;
                decimal maxYear = storeData.Parameters.MaxYearlyOtHours;
                if (monthOt + otHoursRequested > maxMonth || yearOt + otHoursRequested > maxYear)
                {
                    TempData["Error"] = $"Vượt trần giờ làm thêm Bộ luật Lao động 2019: Tháng này đã có {monthOt}h/{maxMonth}h, cả năm {yearOt}h/{maxYear}h (Đang đăng ký thêm {otHoursRequested}h).";
                    return RedirectAfterAction(returnToEss);
                }
            }

            string? savedAttachment = null;
            if (attachmentFile != null && attachmentFile.Length > 0)
            {
                string ext = Path.GetExtension(attachmentFile.FileName).ToLowerInvariant();
                string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png" };
                if (attachmentFile.Length <= 5 * 1024 * 1024 && allowed.Contains(ext))
                {
                    string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "requests");
                    Directory.CreateDirectory(dir);
                    string fname = $"{Guid.NewGuid():N}{ext}";
                    using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                    await attachmentFile.CopyToAsync(stream);
                    savedAttachment = $"/uploads/requests/{fname}";
                }
            }

            int? managerId = emp.Department?.ManagerEmployeeId;
            int? delegatedFromId = null;
            if (managerId.HasValue)
            {
                var activeDel = storeData.ApprovalDelegations.FirstOrDefault(d =>
                    d.IsActive && d.FromEmployeeId == managerId.Value &&
                    d.FromDate.Date <= DateTime.Today && d.ToDate.Date >= DateTime.Today);
                if (activeDel != null)
                {
                    delegatedFromId = managerId;
                    managerId = activeDel.ToEmployeeId;
                }
            }

            var req = new LeaveRequest
            {
                EmployeeId = emp.EmployeeId,
                ApproverEmployeeId = managerId,
                DelegatedFromEmployeeId = delegatedFromId,
                RequestType = requestType,
                FromDate = fromDate.Date,
                ToDate = toDate.Date,
                TotalDays = totalDays,
                IsCompensatoryOt = requestType == "Overtime" && isCompensatoryOt,
                ApprovalStage = 1,
                Reason = reason.Trim(),
                AttachmentPath = savedAttachment,
                CreatedAt = DateTime.Now,
                RequestStatus = "Pending"
            };

            _db.LeaveRequests.Add(req);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("LEAVE_CREATE", "LeaveRequests", req.LeaveRequestId.ToString(), null,
                $"{requestType}: {totalDays} (CompOT={req.IsCompensatoryOt})");
            await _notify.SendAsync("truongphong", $"Đơn {requestType} mới từ {emp.FullName}",
                $"Thời gian: {fromDate:dd/MM} - {toDate:dd/MM} ({totalDays} {(requestType == "Overtime" ? "giờ" : "ngày")}).");

            TempData["Success"] = delegatedFromId.HasValue
                ? "Đã gửi đơn trực tuyến thành công (Tự động chuyển tới người nhận ủy quyền phê duyệt do Trưởng bộ phận vắng mặt)."
                : "Đã gửi đơn trực tuyến thành công.";
            return RedirectAfterAction(returnToEss);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelPending(int id, string? returnToEss = null)
        {
            var req = await _db.LeaveRequests.FindAsync(id);
            if (req != null && req.EmployeeId == _scope.CurrentEmployeeId && req.RequestStatus == "Pending")
            {
                req.RequestStatus = "Cancelled";
                await _db.SaveChangesAsync();
                await _audit.LogAsync("LEAVE_CANCEL", "LeaveRequests", id.ToString(), "Pending", "Cancelled");
                TempData["Success"] = $"Đã hủy đơn #{id}.";
            }
            return RedirectAfterAction(returnToEss);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveDelegation(int toEmployeeId, DateTime fromDate, DateTime toDate, string reason)
        {
            int? myEmpId = _scope.CurrentEmployeeId;
            if (!myEmpId.HasValue || toEmployeeId == myEmpId.Value || toDate.Date < fromDate.Date)
            {
                TempData["Error"] = "Thông tin ủy quyền phê duyệt không hợp lệ.";
                return RedirectToAction(nameof(Index));
            }

            var fromEmp = await _db.Employees.FindAsync(myEmpId.Value);
            var toEmp = await _db.Employees.FindAsync(toEmployeeId);
            if (fromEmp == null || toEmp == null) return RedirectToAction(nameof(Index));

            _store.Update(d =>
            {
                int nextId = d.ApprovalDelegations.Count == 0 ? 1 : d.ApprovalDelegations.Max(x => x.Id) + 1;
                d.ApprovalDelegations.Add(new ApprovalDelegationItem
                {
                    Id = nextId,
                    FromEmployeeId = fromEmp.EmployeeId,
                    FromEmployeeName = fromEmp.FullName,
                    ToEmployeeId = toEmp.EmployeeId,
                    ToEmployeeName = toEmp.FullName,
                    FromDate = fromDate.Date,
                    ToDate = toDate.Date,
                    Reason = string.IsNullOrWhiteSpace(reason) ? "Công tác / Nghỉ phép" : reason.Trim(),
                    IsActive = true
                });
            });

            await _audit.LogAsync("APPROVAL_DELEGATE_CREATE", "ApprovalDelegations", fromEmp.EmployeeCode, null, $"Ủy quyền cho {toEmp.FullName} ({fromDate:dd/MM} - {toDate:dd/MM})");
            TempData["Success"] = $"Đã thiết lập ủy quyền phê duyệt đơn từ cho {toEmp.FullName} từ {fromDate:dd/MM/yyyy} đến {toDate:dd/MM/yyyy}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RevokeDelegation(int id)
        {
            _store.Update(d =>
            {
                var item = d.ApprovalDelegations.FirstOrDefault(x => x.Id == id);
                if (item != null) item.IsActive = false;
            });
            await _audit.LogAsync("APPROVAL_DELEGATE_REVOKE", "ApprovalDelegations", id.ToString(), "Active", "Revoked");
            TempData["Success"] = "Đã thu hồi hiệu lực ủy quyền phê duyệt.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Decide(int id, bool approve, string? rejectReason)
        {
            var req = await _db.LeaveRequests.Include(l => l.Employee).ThenInclude(e => e!.UserAccount).FirstOrDefaultAsync(l => l.LeaveRequestId == id);
            if (req == null) return RedirectToAction(nameof(Index));

            int? myEmpId = _scope.CurrentEmployeeId;
            bool isDelegatedApprover = myEmpId.HasValue && _store.Read().ApprovalDelegations.Any(d =>
                d.IsActive && d.ToEmployeeId == myEmpId.Value && d.FromDate.Date <= DateTime.Today && d.ToDate.Date >= DateTime.Today);

            if (!_scope.HasPermission(HrmsModules.Attendance, "Approve") && !isDelegatedApprover)
            {
                return Forbid();
            }

            if (!approve)
            {
                req.RequestStatus = "Rejected";
                req.RejectReason = string.IsNullOrWhiteSpace(rejectReason) ? "Không phê duyệt theo kế hoạch nhân lực" : rejectReason.Trim();
            }
            else
            {
                bool isLongLeave = req.RequestType != "Overtime" && req.TotalDays > 3;
                if (req.RequestStatus == "Pending" && isLongLeave && !_scope.IsHrDirector)
                {
                    req.RequestStatus = "PendingHrDirector";
                    req.ApprovalStage = 2;
                    await _notify.SendAsync("gdnhansu", $"Đơn nghỉ dài ngày ({req.TotalDays} ngày) chờ GĐNS duyệt", req.Reason);
                }
                else
                {
                    req.RequestStatus = "Approved";
                    req.ApproverEmployeeId = myEmpId;
                    await SyncApprovedRequestToAttendanceAsync(req);
                }
            }

            await _db.SaveChangesAsync();
            if (req.Employee?.UserAccount != null)
            {
                await _notify.SendAsync(req.Employee.UserAccount.Username, $"Kết quả xét duyệt đơn #{req.LeaveRequestId} ({req.RequestType})", $"Trạng thái mới: {req.RequestStatus}.");
            }
            await _audit.LogAsync("LEAVE_DECIDE", "LeaveRequests", id.ToString(), null, req.RequestStatus);
            TempData["Success"] = $"Đã cập nhật trạng thái đơn #{id} thành {req.RequestStatus} (Tự động đồng bộ vào dữ liệu chấm công/quỹ phép bù).";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Tự động liên thông đơn từ đã duyệt cuối cùng sang bảng chấm công và quỹ phép nghỉ bù.
        /// </summary>
        private async Task SyncApprovedRequestToAttendanceAsync(LeaveRequest req)
        {
            var emp = req.Employee ?? await _db.Employees.FindAsync(req.EmployeeId);
            if (emp == null) return;

            var defaultShift = await _db.Shifts.OrderBy(s => s.ShiftId).FirstAsync();
            var holidays = _store.Read().Holidays.Select(h => h.HolidayDate.Date).ToHashSet();

            if (req.RequestType == "Overtime")
            {
                if (req.IsCompensatoryOt)
                {
                    emp.CompensatoryLeaveDays += Math.Round(req.TotalDays / 8m, 2);
                }
                else
                {
                    DateTime d = req.FromDate.Date;
                    var period = await EnsurePeriodAsync(d.Month, d.Year);
                    if (!period.IsLocked)
                    {
                        var rec = await _db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == emp.EmployeeId && a.WorkDate == d);
                        string dayType = holidays.Contains(d) ? "Holiday" : (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday ? "Weekend" : "Normal");
                        if (rec == null)
                        {
                            _db.AttendanceRecords.Add(new AttendanceRecord
                            {
                                TimesheetPeriodId = period.TimesheetPeriodId,
                                EmployeeId = emp.EmployeeId,
                                ShiftId = defaultShift.ShiftId,
                                WorkDate = d,
                                OvertimeHours = req.TotalDays,
                                WorkUnit = d.DayOfWeek == DayOfWeek.Sunday ? 0m : 1.0m,
                                DayType = dayType,
                                AttendanceSource = "ApprovedLeave",
                                AdjustReason = $"Đồng bộ đơn OT #{req.LeaveRequestId}"
                            });
                        }
                        else
                        {
                            rec.OvertimeHours = Math.Max(rec.OvertimeHours, req.TotalDays);
                            rec.DayType = dayType;
                            rec.AdjustReason = $"Đồng bộ đơn OT #{req.LeaveRequestId}";
                        }
                    }
                }
                return;
            }

            // Đồng bộ các ngày trong khoảng đơn (giới hạn tối đa 31 ngày đầu để tránh tạo hàng trăm dòng cho thai sản 6 tháng)
            DateTime endSync = req.ToDate.Date > req.FromDate.Date.AddDays(31) ? req.FromDate.Date.AddDays(31) : req.ToDate.Date;
            for (DateTime d = req.FromDate.Date; d <= endSync; d = d.AddDays(1))
            {
                if (d.DayOfWeek == DayOfWeek.Sunday) continue;
                var period = await EnsurePeriodAsync(d.Month, d.Year);
                if (period.IsLocked) continue;

                decimal syncedWorkUnit = (req.RequestType == "AnnualLeave" ||
                                          req.RequestType == "PersonalPaid" ||
                                          req.RequestType == "BusinessTrip" ||
                                          req.RequestType == "AttendanceExplanation" ||
                                          req.RequestType == "LateEarly")
                    ? 1.0m
                    : 0m;

                var rec = await _db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == emp.EmployeeId && a.WorkDate == d);
                if (rec == null)
                {
                    _db.AttendanceRecords.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = period.TimesheetPeriodId,
                        EmployeeId = emp.EmployeeId,
                        ShiftId = defaultShift.ShiftId,
                        WorkDate = d,
                        LateMinutes = 0,
                        WorkUnit = syncedWorkUnit,
                        DayType = "Normal",
                        AttendanceSource = "ApprovedLeave",
                        AdjustReason = $"Đồng bộ từ đơn #{req.LeaveRequestId} ({req.RequestType})"
                    });
                }
                else
                {
                    rec.LateMinutes = 0;
                    rec.WorkUnit = syncedWorkUnit;
                    rec.AttendanceSource = "ApprovedLeave";
                    rec.AdjustReason = $"Đồng bộ từ đơn #{req.LeaveRequestId} ({req.RequestType})";
                }
            }
        }

        private async Task<TimesheetPeriod> EnsurePeriodAsync(int month, int year)
        {
            var p = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == month && t.PeriodYear == year);
            if (p == null)
            {
                p = new TimesheetPeriod { PeriodMonth = month, PeriodYear = year, StandardWorkDays = 26m };
                _db.TimesheetPeriods.Add(p);
                await _db.SaveChangesAsync();
            }
            return p;
        }

        private IActionResult RedirectAfterAction(string? returnToEss)
        {
            if (!string.IsNullOrEmpty(returnToEss))
            {
                return RedirectToAction("MyRequests", "SelfService");
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
