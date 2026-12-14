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
    /// Quản lý tạo và phê duyệt đơn từ trực tuyến (Cấp 1 Trưởng bộ phận, trên 3 ngày chuyển Giám đốc Nhân sự).
    /// </summary>
    [HasPermission(HrmsModules.Attendance, "View")]
    public class LeaveRequestsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public LeaveRequestsController(AppDbContext db, ScopeService scope, AuditService audit, NotificationService notify)
        {
            _db = db;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.AsQueryable());
            var empIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();

            var list = await _db.LeaveRequests
                .Include(l => l.Employee).ThenInclude(e => e!.Department)
                .Include(l => l.ApproverEmployee)
                .Where(l => l.RequestType != "Resignation" && empIds.Contains(l.EmployeeId))
                .OrderByDescending(l => l.LeaveRequestId)
                .ToListAsync();

            ViewBag.CanApprove = _scope.IsDeptManager || _scope.IsHrDirector;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string requestType, DateTime fromDate, DateTime toDate, decimal totalDays, string reason)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Error"] = "Tài khoản kỹ thuật độc lập không có hồ sơ gửi đơn cá nhân.";
                return RedirectToAction(nameof(Index));
            }

            if (toDate.Date < fromDate.Date || totalDays <= 0 || string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "Khoảng ngày hoặc lý do đơn từ không hợp lệ.";
                return RedirectToAction(nameof(Index));
            }

            // Kiểm tra số dư phép năm nếu xin nghỉ phép năm
            var emp = await _db.Employees.Include(e => e.Department).FirstAsync(e => e.EmployeeId == empId.Value);
            if (requestType == "AnnualLeave")
            {
                int seniorityBonus = Math.Max(0, (int)((DateTime.Today - emp.HireDate).TotalDays / 365.25) / 5);
                decimal accrued = DateTime.Today.Month + seniorityBonus + emp.CarryOverLeaveDays;
                decimal used = await _db.LeaveRequests
                    .Where(l => l.EmployeeId == emp.EmployeeId && l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved" && l.FromDate.Year == DateTime.Today.Year)
                    .SumAsync(l => (decimal?)l.TotalDays) ?? 0m;

                if (totalDays > (accrued - used))
                {
                    TempData["Error"] = $"Số ngày phép năm khả dụng không đủ (Còn lại: {accrued - used} ngày). Vui lòng chọn Nghỉ không lương.";
                    return RedirectToAction(nameof(Index));
                }
            }

            var req = new LeaveRequest
            {
                EmployeeId = emp.EmployeeId,
                ApproverEmployeeId = emp.Department?.ManagerEmployeeId,
                RequestType = requestType,
                FromDate = fromDate.Date,
                ToDate = toDate.Date,
                TotalDays = totalDays,
                Reason = reason.Trim(),
                CreatedAt = DateTime.Now,
                RequestStatus = "Pending"
            };

            _db.LeaveRequests.Add(req);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("LEAVE_CREATE", "LeaveRequests", req.LeaveRequestId.ToString(), null, $"{requestType}: {totalDays} ngày");
            await _notify.SendAsync("truongphong", $"Đơn {requestType} mới từ {emp.FullName}", $"Thời gian: {fromDate:dd/MM} - {toDate:dd/MM} ({totalDays} ngày).");

            TempData["Success"] = "Đã gửi đơn trực tuyến thành công.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Approve")]
        public async Task<IActionResult> Decide(int id, bool approve, string? rejectReason)
        {
            var req = await _db.LeaveRequests.Include(l => l.Employee).FirstOrDefaultAsync(l => l.LeaveRequestId == id);
            if (req == null) return RedirectToAction(nameof(Index));

            if (!approve)
            {
                req.RequestStatus = "Rejected";
                req.RejectReason = string.IsNullOrWhiteSpace(rejectReason) ? "Không phê duyệt theo kế hoạch nhân lực" : rejectReason.Trim();
            }
            else
            {
                // Đơn nghỉ dài trên 3 ngày cần chuyển tiếp Giám đốc Nhân sự duyệt cấp 2
                if (req.RequestStatus == "Pending" && req.TotalDays > 3 && !_scope.IsHrDirector)
                {
                    req.RequestStatus = "PendingHrDirector";
                    await _notify.SendAsync("gdnhansu", $"Đơn nghỉ dài ngày ({req.TotalDays} ngày) chờ GĐNS duyệt", req.Reason);
                }
                else
                {
                    req.RequestStatus = "Approved";
                    req.ApproverEmployeeId = _scope.CurrentEmployeeId;
                }
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("LEAVE_DECIDE", "LeaveRequests", id.ToString(), null, req.RequestStatus);
            TempData["Success"] = $"Đã cập nhật trạng thái đơn #{id} thành {req.RequestStatus}.";
            return RedirectToAction(nameof(Index));
        }
    }
}
