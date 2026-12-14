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
    /// Thiết lập danh mục ca làm việc và lập bảng phân ca cho nhân sự theo ngày/tuần.
    /// </summary>
    [HasPermission(HrmsModules.Attendance, "View")]
    public class ShiftsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;

        public ShiftsController(AppDbContext db, ScopeService scope, AuditService audit)
        {
            _db = db;
            _scope = scope;
            _audit = audit;
        }

        public async Task<IActionResult> Index()
        {
            var shifts = await _db.Shifts.OrderBy(s => s.ShiftId).ToListAsync();
            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.Where(e => e.WorkStatus != "Resigned"));

            ViewBag.Employees = await empQuery.OrderBy(e => e.FullName).ToListAsync();
            ViewBag.RecentSchedules = await _db.AttendanceRecords
                .Include(a => a.Employee)
                .Include(a => a.Shift)
                .OrderByDescending(a => a.WorkDate)
                .Take(20)
                .ToListAsync();

            return View(shifts);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Create")]
        public async Task<IActionResult> CreateShift(string shiftCode, string shiftName, TimeSpan startTime, TimeSpan endTime, decimal standardHours, bool isNightShift = false)
        {
            string code = (shiftCode ?? "").Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(code) || await _db.Shifts.AnyAsync(s => s.ShiftCode == code))
            {
                TempData["Error"] = "Mã ca làm việc không hợp lệ hoặc đã tồn tại.";
                return RedirectToAction(nameof(Index));
            }

            _db.Shifts.Add(new Shift
            {
                ShiftCode = code,
                ShiftName = shiftName.Trim(),
                StartTime = startTime,
                EndTime = endTime,
                StandardHours = standardHours,
                IsNightShift = isNightShift
            });
            await _db.SaveChangesAsync();
            await _audit.LogAsync("SHIFT_CREATE", "Shifts", code, null, shiftName);
            TempData["Success"] = $"Đã thiết lập ca làm việc {code}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Create")]
        public async Task<IActionResult> AssignShift(int employeeId, int shiftId, DateTime fromDate, DateTime toDate)
        {
            if (toDate.Date < fromDate.Date || (toDate.Date - fromDate.Date).TotalDays > 31)
            {
                TempData["Error"] = "Khoảng ngày phân ca phải hợp lệ và tối đa 31 ngày.";
                return RedirectToAction(nameof(Index));
            }

            int count = 0;
            for (var d = fromDate.Date; d <= toDate.Date; d = d.AddDays(1))
            {
                if (d.DayOfWeek == DayOfWeek.Sunday) continue;

                var period = await EnsureTimesheetPeriodAsync(d.Month, d.Year);
                if (period.IsLocked) continue;

                var rec = await _db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == employeeId && a.WorkDate == d);
                if (rec == null)
                {
                    _db.AttendanceRecords.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = period.TimesheetPeriodId,
                        EmployeeId = employeeId,
                        ShiftId = shiftId,
                        WorkDate = d,
                        DayType = d.DayOfWeek == DayOfWeek.Saturday ? "Weekend" : "Normal",
                        WorkUnit = 0m
                    });
                    count++;
                }
                else
                {
                    rec.ShiftId = shiftId;
                    count++;
                }
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("SHIFT_ASSIGN", "AttendanceRecords", employeeId.ToString(), null, $"Phân ca ShiftId={shiftId} cho {count} ngày");
            TempData["Success"] = $"Đã cập nhật bảng phân ca cho {count} ngày làm việc.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<TimesheetPeriod> EnsureTimesheetPeriodAsync(int month, int year)
        {
            var period = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == month && t.PeriodYear == year);
            if (period == null)
            {
                period = new TimesheetPeriod { PeriodMonth = month, PeriodYear = year, StandardWorkDays = 26.0m, IsLocked = false };
                _db.TimesheetPeriods.Add(period);
                await _db.SaveChangesAsync();
            }
            return period;
        }
    }
}
