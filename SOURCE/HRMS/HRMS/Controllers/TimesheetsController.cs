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
    /// Quản lý quỹ phép năm (12 ngày chuẩn + thâm niên + phép tồn quý I)
    /// và tổng hợp, khóa sổ bảng công định kỳ phục vụ tính lương.
    /// </summary>
    [HasPermission(HrmsModules.Attendance, "View")]
    public class TimesheetsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;

        public TimesheetsController(AppDbContext db, ScopeService scope, AuditService audit)
        {
            _db = db;
            _scope = scope;
            _audit = audit;
        }

        public class LeaveSummaryRow
        {
            public Employee Employee { get; set; } = null!;
            public int SeniorityYears { get; set; }
            public int SeniorityBonusDays { get; set; }
            public decimal TotalEntitlement { get; set; }
            public decimal UsedDays { get; set; }
            public decimal RemainingDays => Math.Max(0, TotalEntitlement - UsedDays);
        }

        public async Task<IActionResult> Index()
        {
            var periods = await _db.TimesheetPeriods
                .Include(t => t.LockedByEmployee)
                .Include(t => t.AttendanceRecords)
                .OrderByDescending(t => t.PeriodYear).ThenByDescending(t => t.PeriodMonth)
                .ToListAsync();

            var employees = await _db.Employees.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.EmployeeCode).ToListAsync();
            var approvedAnnualLeaves = await _db.LeaveRequests
                .Where(l => l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved" && l.FromDate.Year == DateTime.Today.Year)
                .ToListAsync();

            var leaveRows = employees.Select(e =>
            {
                int years = Math.Max(0, (int)((DateTime.Today - e.HireDate).TotalDays / 365.25));
                int bonus = years / 5;
                decimal used = approvedAnnualLeaves.Where(l => l.EmployeeId == e.EmployeeId).Sum(l => l.TotalDays);
                return new LeaveSummaryRow
                {
                    Employee = e,
                    SeniorityYears = years,
                    SeniorityBonusDays = bonus,
                    TotalEntitlement = 12m + bonus + e.CarryOverLeaveDays,
                    UsedDays = used
                };
            }).ToList();

            ViewBag.LeaveRows = leaveRows;
            ViewBag.CanLock = _scope.IsCbRole || _scope.IsHrDirector;
            return View(periods);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Edit")]
        public async Task<IActionResult> CreateOrLockPeriod(int month, int year, decimal standardWorkDays = 26m, bool lockNow = true)
        {
            bool payrollLocked = await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == month && p.PeriodYear == year && p.PayrollStatus == "Locked");
            if (payrollLocked)
            {
                TempData["Error"] = "Kỳ lương tháng này đã khóa sổ đóng băng, không thể mở khóa bảng công.";
                return RedirectToAction(nameof(Index));
            }

            var period = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == month && t.PeriodYear == year);
            if (period == null)
            {
                period = new TimesheetPeriod { PeriodMonth = month, PeriodYear = year, StandardWorkDays = standardWorkDays };
                _db.TimesheetPeriods.Add(period);
            }

            period.StandardWorkDays = standardWorkDays;
            period.IsLocked = lockNow;
            period.LockedByEmployeeId = lockNow ? _scope.CurrentEmployeeId : null;
            period.LockedAt = lockNow ? DateTime.Now : null;

            await _db.SaveChangesAsync();
            await _audit.LogAsync(lockNow ? "TIMESHEET_LOCK" : "TIMESHEET_UNLOCK", "TimesheetPeriods", $"{month}/{year}", null, $"IsLocked={lockNow}");

            TempData["Success"] = lockNow
                ? $"Đã tổng hợp và khóa sổ bảng công kỳ {month}/{year} thành công. Sẵn sàng tính lương."
                : $"Đã mở khóa bảng công kỳ {month}/{year}.";
            return RedirectToAction(nameof(Index));
        }
    }
}
