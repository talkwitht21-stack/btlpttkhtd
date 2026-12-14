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
    /// Thiết lập 4 mô hình ca làm việc (Ca hành chính, Ca gãy có giờ nghỉ giữa ca, Ca xoay, Ca đêm),
    /// phân ca cá nhân, phân ca hàng loạt theo phòng ban, sao chép lịch phân ca tuần trước và xem bảng lưới phân ca.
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

        public async Task<IActionResult> Index(DateTime? weekStart, int? departmentId)
        {
            var shifts = await _db.Shifts.OrderBy(s => s.ShiftId).ToListAsync();
            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.Include(e => e.Department).Where(e => e.WorkStatus != "Resigned"));
            if (departmentId.HasValue)
            {
                empQuery = empQuery.Where(e => e.DepartmentId == departmentId.Value);
            }
            var employees = await empQuery.OrderBy(e => e.EmployeeCode).ToListAsync();

            DateTime baseDate = weekStart?.Date ?? DateTime.Today;
            int diffToMonday = ((int)baseDate.DayOfWeek == 0 ? 6 : (int)baseDate.DayOfWeek - 1);
            DateTime monday = baseDate.AddDays(-diffToMonday);
            DateTime sunday = monday.AddDays(6);

            var empIds = employees.Select(e => e.EmployeeId).ToList();
            var weekSchedules = await _db.AttendanceRecords
                .Include(a => a.Shift)
                .Where(a => empIds.Contains(a.EmployeeId) && a.WorkDate >= monday && a.WorkDate <= sunday)
                .ToListAsync();

            ViewBag.Employees = employees;
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").OrderBy(d => d.DepartmentName).ToListAsync();
            ViewBag.DepartmentId = departmentId;
            ViewBag.WeekMonday = monday;
            ViewBag.WeekSchedules = weekSchedules;

            return View(shifts);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Create")]
        public async Task<IActionResult> CreateShift(
            string shiftCode,
            string shiftName,
            string shiftModel,
            TimeSpan startTime,
            TimeSpan endTime,
            TimeSpan? breakStartTime,
            TimeSpan? breakEndTime,
            decimal standardHours,
            decimal nightAllowanceMultiplier = 1.30m,
            bool isNightShift = false)
        {
            string code = (shiftCode ?? "").Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(code) || await _db.Shifts.AnyAsync(s => s.ShiftCode == code))
            {
                TempData["Error"] = "Mã ca làm việc không hợp lệ hoặc đã tồn tại.";
                return RedirectToAction(nameof(Index));
            }

            bool nightFlag = isNightShift || shiftModel == "Night";
            _db.Shifts.Add(new Shift
            {
                ShiftCode = code,
                ShiftName = shiftName.Trim(),
                ShiftModel = string.IsNullOrWhiteSpace(shiftModel) ? "Administrative" : shiftModel,
                StartTime = startTime,
                EndTime = endTime,
                BreakStartTime = breakStartTime,
                BreakEndTime = breakEndTime,
                StandardHours = standardHours <= 0 ? 8m : standardHours,
                IsNightShift = nightFlag,
                NightAllowanceMultiplier = nightFlag ? Math.Max(1.30m, nightAllowanceMultiplier) : 1.00m,
                IsActive = true
            });
            await _db.SaveChangesAsync();
            await _audit.LogAsync("SHIFT_CREATE", "Shifts", code, null, $"{shiftName} ({shiftModel})");
            TempData["Success"] = $"Đã thiết lập ca làm việc {code} ({shiftModel}).";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Edit")]
        public async Task<IActionResult> ToggleShift(int id)
        {
            var s = await _db.Shifts.FindAsync(id);
            if (s != null)
            {
                s.IsActive = !s.IsActive;
                await _db.SaveChangesAsync();
                await _audit.LogAsync("SHIFT_TOGGLE", "Shifts", s.ShiftCode, null, $"IsActive={s.IsActive}");
                TempData["Success"] = $"Đã cập nhật trạng thái áp dụng của ca {s.ShiftCode}.";
            }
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

            int count = await AssignShiftToEmployeesAsync(new List<int> { employeeId }, shiftId, fromDate, toDate);
            await _audit.LogAsync("SHIFT_ASSIGN", "AttendanceRecords", employeeId.ToString(), null, $"Phân ca ShiftId={shiftId} cho {count} ngày");
            TempData["Success"] = $"Đã cập nhật bảng phân ca cá nhân cho {count} ngày làm việc.";
            return RedirectToAction(nameof(Index), new { weekStart = fromDate.ToString("yyyy-MM-dd") });
        }

        /// <summary>
        /// Phân ca hàng loạt cho toàn bộ nhân sự đang làm việc trong một Phòng ban / Bộ phận.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Create")]
        public async Task<IActionResult> AssignDepartmentShift(int departmentId, int shiftId, DateTime fromDate, DateTime toDate)
        {
            if (toDate.Date < fromDate.Date || (toDate.Date - fromDate.Date).TotalDays > 31)
            {
                TempData["Error"] = "Khoảng ngày phân ca hàng loạt phải hợp lệ và tối đa 31 ngày.";
                return RedirectToAction(nameof(Index));
            }

            var empIds = await _db.Employees
                .Where(e => e.DepartmentId == departmentId && e.WorkStatus != "Resigned")
                .Select(e => e.EmployeeId)
                .ToListAsync();

            if (empIds.Count == 0)
            {
                TempData["Warning"] = "Đơn vị được chọn hiện chưa có nhân sự đang làm việc.";
                return RedirectToAction(nameof(Index));
            }

            int count = await AssignShiftToEmployeesAsync(empIds, shiftId, fromDate, toDate);
            await _audit.LogAsync("SHIFT_BATCH_DEPT", "AttendanceRecords", $"Dept={departmentId}", null, $"Phân ca hàng loạt ShiftId={shiftId} ({count} lượt)");
            TempData["Success"] = $"Đã phân ca hàng loạt cho {empIds.Count} nhân sự ({count} lượt ca làm việc).";
            return RedirectToAction(nameof(Index), new { weekStart = fromDate.ToString("yyyy-MM-dd"), departmentId });
        }

        /// <summary>
        /// Sao chép toàn bộ lịch phân ca của tuần trước sang tuần đang chọn.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Create")]
        public async Task<IActionResult> CopyPreviousWeek(DateTime targetMonday, int? departmentId)
        {
            DateTime prevMonday = targetMonday.Date.AddDays(-7);
            DateTime prevSunday = prevMonday.AddDays(6);

            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.Where(e => e.WorkStatus != "Resigned"));
            if (departmentId.HasValue) empQuery = empQuery.Where(e => e.DepartmentId == departmentId.Value);
            var empIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();

            var prevRecords = await _db.AttendanceRecords
                .Where(a => empIds.Contains(a.EmployeeId) && a.WorkDate >= prevMonday && a.WorkDate <= prevSunday)
                .ToListAsync();

            if (prevRecords.Count == 0)
            {
                TempData["Warning"] = "Tuần trước chưa có dữ liệu phân ca để sao chép.";
                return RedirectToAction(nameof(Index), new { weekStart = targetMonday.ToString("yyyy-MM-dd"), departmentId });
            }

            int copied = 0;
            foreach (var prev in prevRecords)
            {
                DateTime targetDate = prev.WorkDate.AddDays(7);
                var period = await EnsureTimesheetPeriodAsync(targetDate.Month, targetDate.Year);
                if (period.IsLocked) continue;

                var existing = await _db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == prev.EmployeeId && a.WorkDate == targetDate);
                if (existing == null)
                {
                    _db.AttendanceRecords.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = period.TimesheetPeriodId,
                        EmployeeId = prev.EmployeeId,
                        ShiftId = prev.ShiftId,
                        WorkDate = targetDate,
                        DayType = targetDate.DayOfWeek == DayOfWeek.Saturday ? "Weekend" : "Normal",
                        WorkUnit = 0m,
                        AttendanceSource = "Assigned"
                    });
                    copied++;
                }
                else
                {
                    existing.ShiftId = prev.ShiftId;
                    copied++;
                }
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("SHIFT_COPY_WEEK", "AttendanceRecords", targetMonday.ToString("yyyy-MM-dd"), null, $"Sao chép {copied} lượt ca từ tuần trước");
            TempData["Success"] = $"Đã sao chép lịch phân ca tuần trước ({copied} lượt ca) sang tuần {targetMonday:dd/MM/yyyy}.";
            return RedirectToAction(nameof(Index), new { weekStart = targetMonday.ToString("yyyy-MM-dd"), departmentId });
        }

        private async Task<int> AssignShiftToEmployeesAsync(List<int> employeeIds, int shiftId, DateTime fromDate, DateTime toDate)
        {
            int count = 0;
            for (var d = fromDate.Date; d <= toDate.Date; d = d.AddDays(1))
            {
                if (d.DayOfWeek == DayOfWeek.Sunday) continue;

                var period = await EnsureTimesheetPeriodAsync(d.Month, d.Year);
                if (period.IsLocked) continue;

                foreach (int employeeId in employeeIds)
                {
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
                            WorkUnit = 0m,
                            AttendanceSource = "Assigned"
                        });
                        count++;
                    }
                    else
                    {
                        rec.ShiftId = shiftId;
                        count++;
                    }
                }
            }

            await _db.SaveChangesAsync();
            return count;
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
