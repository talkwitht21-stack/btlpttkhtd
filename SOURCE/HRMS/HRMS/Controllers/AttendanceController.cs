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
    /// Quản lý đồng bộ dữ liệu chấm công (nhập tệp CSV máy chấm công / chấm công trực tuyến)
    /// và điều chỉnh dữ liệu chấm công (tự động khóa chỉnh sửa khi kỳ công hoặc kỳ lương đã chốt sổ).
    /// </summary>
    [HasPermission(HrmsModules.Attendance, "View")]
    public class AttendanceController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;

        public AttendanceController(AppDbContext db, ScopeService scope, AuditService audit)
        {
            _db = db;
            _scope = scope;
            _audit = audit;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? month, int? year)
        {
            int m = month ?? DateTime.Today.Month;
            int y = year ?? DateTime.Today.Year;

            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.AsQueryable());
            var empIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();

            var list = await _db.AttendanceRecords
                .Include(a => a.Employee)
                .Include(a => a.Shift)
                .Include(a => a.TimesheetPeriod)
                .Where(a => a.WorkDate.Month == m && a.WorkDate.Year == y && empIds.Contains(a.EmployeeId))
                .OrderByDescending(a => a.WorkDate).ThenBy(a => a.EmployeeId)
                .Take(100)
                .ToListAsync();

            var period = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == m && t.PeriodYear == y);
            bool payrollLocked = await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == m && p.PeriodYear == y && p.PayrollStatus == "Locked");

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.IsPeriodLocked = (period?.IsLocked ?? false) || payrollLocked;
            ViewBag.CanAdjust = _scope.IsCbRole || _scope.IsHrDirector;
            ViewBag.Employees = await empQuery.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.FullName).ToListAsync();

            return View(list);
        }

        /// <summary>
        /// Ghi nhận chấm công trực tuyến trên hệ thống (tự động gộp bản ghi trùng trong ngày theo nhân viên).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> WebPunch()
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Error"] = "Tài khoản quản trị độc lập không có hồ sơ chấm công cá nhân.";
                return RedirectToAction(nameof(Index));
            }

            DateTime today = DateTime.Today;
            if (await IsMonthFrozenAsync(today.Month, today.Year))
            {
                TempData["Error"] = "Kỳ bảng công hoặc bảng lương tháng này đã khóa sổ, không thể ghi chấm công mới.";
                return RedirectToAction(nameof(Index));
            }

            var period = await GetOrCreatePeriodAsync(today.Month, today.Year);
            var defaultShift = await _db.Shifts.OrderBy(s => s.ShiftId).FirstAsync();

            var rec = await _db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == empId.Value && a.WorkDate == today);
            if (rec == null)
            {
                int late = Math.Max(0, (int)(DateTime.Now.TimeOfDay - defaultShift.StartTime).TotalMinutes);
                _db.AttendanceRecords.Add(new AttendanceRecord
                {
                    TimesheetPeriodId = period.TimesheetPeriodId,
                    EmployeeId = empId.Value,
                    ShiftId = defaultShift.ShiftId,
                    WorkDate = today,
                    CheckInTime = DateTime.Now,
                    LateMinutes = late,
                    WorkUnit = 1.0m,
                    DayType = today.DayOfWeek == DayOfWeek.Saturday ? "Weekend" : "Normal"
                });
                TempData["Success"] = "Đã ghi nhận chấm công Giờ vào thành công.";
            }
            else
            {
                rec.CheckOutTime = DateTime.Now;
                if (rec.WorkUnit == 0) rec.WorkUnit = 1.0m;
                TempData["Success"] = "Đã đồng bộ cập nhật Giờ ra thành công (tự động gộp bản ghi quẹt trùng trong ngày).";
            }

            await _db.SaveChangesAsync();
            return RedirectToAction(nameof(Index), new { month = today.Month, year = today.Year });
        }

        /// <summary>
        /// Đồng bộ tệp nhật ký CSV từ máy chấm công sinh trắc học (Định dạng dòng: EmployeeCode,yyyy-MM-dd,HH:mm,HH:mm,OT).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Edit")]
        public async Task<IActionResult> SyncDeviceCsv(string? csvLines)
        {
            if (string.IsNullOrWhiteSpace(csvLines))
            {
                TempData["Error"] = "Vui lòng nhập hoặc dán dữ liệu log máy chấm công.";
                return RedirectToAction(nameof(Index));
            }

            var shift = await _db.Shifts.OrderBy(s => s.ShiftId).FirstAsync();
            int synced = 0;

            foreach (string rawLine in csvLines.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = rawLine.Trim().Split(',');
                if (parts.Length < 4) continue;

                string empCode = parts[0].Trim();
                if (!DateTime.TryParse(parts[1].Trim(), out DateTime workDate)) continue;
                if (await IsMonthFrozenAsync(workDate.Month, workDate.Year)) continue;

                var emp = await _db.Employees.FirstOrDefaultAsync(e => e.EmployeeCode == empCode);
                if (emp == null) continue;

                TimeSpan.TryParse(parts[2].Trim(), out TimeSpan inTs);
                TimeSpan.TryParse(parts[3].Trim(), out TimeSpan outTs);
                decimal ot = parts.Length >= 5 && decimal.TryParse(parts[4].Trim(), out decimal parsedOt) ? parsedOt : 0m;

                var period = await GetOrCreatePeriodAsync(workDate.Month, workDate.Year);
                var rec = await _db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == emp.EmployeeId && a.WorkDate == workDate.Date);
                int late = Math.Max(0, (int)(inTs - shift.StartTime).TotalMinutes);

                if (rec == null)
                {
                    _db.AttendanceRecords.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = period.TimesheetPeriodId,
                        EmployeeId = emp.EmployeeId,
                        ShiftId = shift.ShiftId,
                        WorkDate = workDate.Date,
                        CheckInTime = workDate.Date.Add(inTs),
                        CheckOutTime = workDate.Date.Add(outTs),
                        LateMinutes = late,
                        OvertimeHours = ot,
                        DayType = workDate.DayOfWeek == DayOfWeek.Saturday ? "Weekend" : "Normal",
                        WorkUnit = 1.0m
                    });
                }
                else
                {
                    rec.CheckInTime = workDate.Date.Add(inTs);
                    rec.CheckOutTime = workDate.Date.Add(outTs);
                    rec.LateMinutes = late;
                    rec.OvertimeHours = ot;
                    rec.WorkUnit = 1.0m;
                }
                synced++;
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("ATTENDANCE_SYNC_CSV", "AttendanceRecords", DateTime.Today.ToString("yyyy-MM-dd"), null, $"Đồng bộ {synced} dòng công từ máy chấm công");
            TempData["Success"] = $"Đồng bộ và lọc trùng thành công {synced} bản ghi từ máy chấm công.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Điều chỉnh dữ liệu chấm công (bắt buộc có lý do giải trình và tự động chặn nếu kỳ công hoặc kỳ lương đã khóa sổ).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Edit")]
        public async Task<IActionResult> Adjust(int recordId, decimal workUnit, decimal overtimeHours, string dayType, string? adjustReason)
        {
            var rec = await _db.AttendanceRecords.Include(a => a.Employee).FirstOrDefaultAsync(a => a.AttendanceRecordId == recordId);
            if (rec == null) return RedirectToAction(nameof(Index));

            if (await IsMonthFrozenAsync(rec.WorkDate.Month, rec.WorkDate.Year))
            {
                TempData["Error"] = $"Kỳ {rec.WorkDate:MM/yyyy} đã khóa sổ bảng công hoặc bảng lương, không thể điều chỉnh dữ liệu chấm công.";
                return RedirectToAction(nameof(Index), new { month = rec.WorkDate.Month, year = rec.WorkDate.Year });
            }

            if (string.IsNullOrWhiteSpace(adjustReason))
            {
                TempData["Error"] = "Vui lòng nhập lý do giải trình khi điều chỉnh chấm công.";
                return RedirectToAction(nameof(Index), new { month = rec.WorkDate.Month, year = rec.WorkDate.Year });
            }

            string oldVal = $"Unit={rec.WorkUnit}; OT={rec.OvertimeHours}; Day={rec.DayType}";
            rec.WorkUnit = Math.Clamp(workUnit, 0m, 1.5m);
            rec.OvertimeHours = Math.Max(0m, overtimeHours);
            rec.DayType = dayType;
            rec.AdjustReason = adjustReason.Trim();
            await _db.SaveChangesAsync();

            await _audit.LogAsync("ATTENDANCE_ADJUST", "AttendanceRecords", recordId.ToString(), oldVal,
                $"Unit={rec.WorkUnit}; OT={rec.OvertimeHours}; Reason={rec.AdjustReason}");

            TempData["Success"] = $"Đã điều chỉnh công ngày {rec.WorkDate:dd/MM/yyyy} của {rec.Employee?.FullName}.";
            return RedirectToAction(nameof(Index), new { month = rec.WorkDate.Month, year = rec.WorkDate.Year });
        }

        private async Task<bool> IsMonthFrozenAsync(int month, int year)
        {
            bool tsLocked = await _db.TimesheetPeriods.AnyAsync(t => t.PeriodMonth == month && t.PeriodYear == year && t.IsLocked);
            bool prLocked = await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == month && p.PeriodYear == year && p.PayrollStatus == "Locked");
            return tsLocked || prLocked;
        }

        private async Task<TimesheetPeriod> GetOrCreatePeriodAsync(int month, int year)
        {
            var p = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == month && t.PeriodYear == year);
            if (p == null)
            {
                p = new TimesheetPeriod { PeriodMonth = month, PeriodYear = year, StandardWorkDays = 26.0m };
                _db.TimesheetPeriods.Add(p);
                await _db.SaveChangesAsync();
            }
            return p;
        }
    }
}
