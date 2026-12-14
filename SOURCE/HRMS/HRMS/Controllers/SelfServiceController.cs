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
    /// Cổng thông tin tự phục vụ của nhân viên (danh bạ nội bộ, hồ sơ cá nhân, lịch ca, chấm công, quỹ phép và phiếu lương).
    /// Dữ liệu được giới hạn theo phạm vi cá nhân của người dùng đăng nhập.
    /// </summary>
    [HasPermission(HrmsModules.Ess, "View")]
    public class SelfServiceController : Controller
    {
        private readonly AppDbContext _db;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public SelfServiceController(AppDbContext db, EncryptionService enc, ScopeService scope, AuditService audit, NotificationService notify)
        {
            _db = db;
            _enc = enc;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        public async Task<IActionResult> MyProfile(int? month, int? year)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Warning"] = "Tài khoản quản trị kỹ thuật độc lập không có hồ sơ nhân sự cá nhân.";
                return RedirectToAction("Index", "Home");
            }

            int m = month ?? DateTime.Today.Month;
            int y = year ?? DateTime.Today.Year;

            var emp = await _db.Employees
                .Include(e => e.Department).Include(e => e.Position)
                .Include(e => e.InsuranceProfile).Include(e => e.Dependents)
                .FirstAsync(e => e.EmployeeId == empId.Value);

            var attendance = await _db.AttendanceRecords.Include(a => a.Shift)
                .Where(a => a.EmployeeId == empId.Value && a.WorkDate.Month == m && a.WorkDate.Year == y)
                .OrderBy(a => a.WorkDate).ToListAsync();

            var requests = await _db.LeaveRequests
                .Where(l => l.EmployeeId == empId.Value)
                .OrderByDescending(l => l.LeaveRequestId).Take(15).ToListAsync();

            int seniorityYears = Math.Max(0, (int)((DateTime.Today - emp.HireDate).TotalDays / 365.25));
            decimal entitlement = 12m + seniorityYears / 5 + emp.CarryOverLeaveDays;
            decimal used = await _db.LeaveRequests
                .Where(l => l.EmployeeId == emp.EmployeeId && l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved" && l.FromDate.Year == DateTime.Today.Year)
                .SumAsync(l => (decimal?)l.TotalDays) ?? 0m;

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.Attendance = attendance;
            ViewBag.Requests = requests;
            ViewBag.LeaveEntitlement = entitlement;
            ViewBag.LeaveUsed = used;
            ViewBag.MaskedCccd = _enc.MaskValue(emp.NationalIdEncrypted, true);
            ViewBag.MaskedBank = _enc.MaskValue(emp.BankAccountEncrypted, true);
            ViewBag.Pending = string.IsNullOrEmpty(emp.PendingProfileJson) ? null : JsonSerializer.Deserialize<PendingProfileUpdateDto>(emp.PendingProfileJson);
            ViewBag.Schedule = await _db.AttendanceRecords.Include(a => a.Shift)
                .Where(a => a.EmployeeId == empId.Value && a.WorkDate >= DateTime.Today)
                .OrderBy(a => a.WorkDate).Take(7).ToListAsync();

            return View(emp);
        }

        /// <summary>Nhân viên gửi đề xuất cập nhật thông tin cá nhân chờ bộ phận Nhân sự duyệt.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Ess, "Edit")]
        public async Task<IActionResult> RequestProfileUpdate(string phoneNumber, string address, string maritalStatus)
        {
            int? empId = _scope.CurrentEmployeeId;
            var emp = empId.HasValue ? await _db.Employees.FindAsync(empId.Value) : null;
            if (emp == null || string.IsNullOrWhiteSpace(phoneNumber)) { TempData["Error"] = "Thông tin đề xuất không hợp lệ."; return RedirectToAction(nameof(MyProfile)); }

            emp.PendingProfileJson = JsonSerializer.Serialize(new PendingProfileUpdateDto
            {
                PhoneNumber = phoneNumber.Trim(),
                Address = address?.Trim() ?? "",
                MaritalStatus = maritalStatus
            });
            await _db.SaveChangesAsync();
            await _audit.LogAsync("EMPLOYEE_SELF_UPDATE_REQUEST", "Employees", emp.EmployeeCode, null, emp.PendingProfileJson);
            await _notify.SendAsync("nhansu", $"Đề xuất cập nhật hồ sơ từ {emp.FullName}", "Nhân viên yêu cầu cập nhật thông tin cá nhân, chờ Nhân sự phê duyệt.");
            TempData["Success"] = "Đã gửi đề xuất cập nhật thông tin cá nhân, trạng thái: Chờ HR duyệt.";
            return RedirectToAction(nameof(MyProfile));
        }

        /// <summary>Chỉ hiển thị các phiếu lương của kỳ đã khóa sổ và phát hành.</summary>
        public async Task<IActionResult> MyPayslips()
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue) return RedirectToAction("Index", "Home");

            var list = await _db.PayrollDetails
                .Include(d => d.PayrollPeriod)
                .Where(d => d.EmployeeId == empId.Value && d.PayrollPeriod!.PayrollStatus == "Locked")
                .OrderByDescending(d => d.PayrollPeriod!.PeriodYear).ThenByDescending(d => d.PayrollPeriod!.PeriodMonth)
                .ToListAsync();
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> Payslip(int detailId)
        {
            var detail = await _db.PayrollDetails
                .Include(d => d.PayrollPeriod)
                .Include(d => d.Employee).ThenInclude(e => e!.Department)
                .Include(d => d.Employee).ThenInclude(e => e!.Position)
                .Include(d => d.TaxCalculationDetail)
                .FirstOrDefaultAsync(d => d.PayrollDetailId == detailId && d.EmployeeId == _scope.CurrentEmployeeId && d.PayrollPeriod!.PayrollStatus == "Locked");

            if (detail == null)
            {
                TempData["Error"] = "Không tìm thấy phiếu lương hoặc phiếu lương chưa được phát hành.";
                return RedirectToAction(nameof(MyPayslips));
            }
            ViewBag.BankMasked = _enc.MaskValue(detail.Employee?.BankAccountEncrypted, true);
            return View("~/Views/Payroll/Payslip.cshtml", detail);
        }

        /// <summary>Danh bạ nội bộ: chỉ hiển thị thông tin liên hệ công việc, ẩn dữ liệu nhạy cảm.</summary>
        public async Task<IActionResult> Directory(string? search)
        {
            var q = _db.Employees.Include(e => e.Department).Include(e => e.Position)
                .Where(e => e.WorkStatus != "Resigned");
            if (!string.IsNullOrWhiteSpace(search))
            {
                string kw = search.Trim();
                q = q.Where(e => e.FullName.Contains(kw) || e.WorkEmail.Contains(kw) || e.Department!.DepartmentName.Contains(kw));
            }
            ViewBag.Search = search;
            return View(await q.OrderBy(e => e.FullName).ToListAsync());
        }
    }
}
