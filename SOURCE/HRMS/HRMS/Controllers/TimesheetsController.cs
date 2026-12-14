using ClosedXML.Excel;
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
    /// Quản lý quỹ phép năm chi tiết (phép cộng dồn theo tháng làm việc, phép thâm niên, phép nghỉ bù OT,
    /// kết chuyển đầu năm & hủy phép tồn quá hạn sau 31/03) và đối soát tổng hợp bảng công tháng,
    /// trình khóa sổ 2 bước (C&B tổng hợp -> Giám đốc Nhân sự phê duyệt khóa sổ) kèm xuất Excel.
    /// </summary>
    [HasPermission(HrmsModules.Attendance, "View")]
    public class TimesheetsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public TimesheetsController(AppDbContext db, ScopeService scope, AuditService audit, NotificationService notify)
        {
            _db = db;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        public class LeaveSummaryRow
        {
            public Employee Employee { get; set; } = null!;
            public int AccruedMonthlyDays { get; set; }
            public int SeniorityYears { get; set; }
            public int SeniorityBonusDays { get; set; }
            public decimal CarryOverValidDays { get; set; }
            public decimal CompensatoryDays { get; set; }
            public decimal TotalEntitlement { get; set; }
            public decimal UsedDays { get; set; }
            public decimal RemainingDays => Math.Max(0, TotalEntitlement - UsedDays);
        }

        public class MonthlyTimesheetRow
        {
            public Employee Employee { get; set; } = null!;
            public decimal ActualWorkUnits { get; set; }
            public decimal PaidLeaveDays { get; set; }
            public decimal UnpaidLeaveDays { get; set; }
            public int TotalLateMinutes { get; set; }
            public decimal NightHours { get; set; }
            public decimal OtNormalHours { get; set; }
            public decimal OtWeekendHours { get; set; }
            public decimal OtHolidayHours { get; set; }
        }

        public async Task<IActionResult> Index(int? month, int? year)
        {
            var periods = await _db.TimesheetPeriods
                .Include(t => t.LockedByEmployee)
                .Include(t => t.AttendanceRecords)
                .OrderByDescending(t => t.PeriodYear).ThenByDescending(t => t.PeriodMonth)
                .ToListAsync();

            int selMonth = month ?? (periods.FirstOrDefault()?.PeriodMonth ?? DateTime.Today.Month);
            int selYear = year ?? (periods.FirstOrDefault()?.PeriodYear ?? DateTime.Today.Year);

            var employees = await _db.Employees
                .Include(e => e.Department)
                .Where(e => e.WorkStatus != "Resigned")
                .OrderBy(e => e.EmployeeCode)
                .ToListAsync();

            var approvedAnnualLeaves = await _db.LeaveRequests
                .Where(l => l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved" && l.FromDate.Year == DateTime.Today.Year)
                .ToListAsync();

            int curYear = DateTime.Today.Year;
            var leaveRows = employees.Select(e =>
            {
                int monthsWorkedThisYear = e.HireDate.Year < curYear
                    ? DateTime.Today.Month
                    : Math.Max(1, DateTime.Today.Month - e.HireDate.Month + (e.HireDate.Day <= 15 ? 1 : 0));
                monthsWorkedThisYear = Math.Clamp(monthsWorkedThisYear, 0, 12);

                int years = Math.Max(0, (int)((DateTime.Today - e.HireDate).TotalDays / 365.25));
                int bonus = years / 5;
                decimal carryValid = e.CarryOverLeaveDays;
                decimal used = approvedAnnualLeaves.Where(l => l.EmployeeId == e.EmployeeId).Sum(l => l.TotalDays);
                return new LeaveSummaryRow
                {
                    Employee = e,
                    AccruedMonthlyDays = monthsWorkedThisYear,
                    SeniorityYears = years,
                    SeniorityBonusDays = bonus,
                    CarryOverValidDays = carryValid,
                    CompensatoryDays = e.CompensatoryLeaveDays,
                    TotalEntitlement = monthsWorkedThisYear + bonus + carryValid + e.CompensatoryLeaveDays,
                    UsedDays = used
                };
            }).ToList();

            var summaryRows = await BuildMonthlySummaryAsync(selMonth, selYear, employees);
            int pendingReqsInMonth = await _db.LeaveRequests.CountAsync(l =>
                l.RequestType != "Resignation" &&
                l.FromDate.Month == selMonth && l.FromDate.Year == selYear &&
                (l.RequestStatus == "Pending" || l.RequestStatus == "PendingHrDirector"));

            ViewBag.SelectedMonth = selMonth;
            ViewBag.SelectedYear = selYear;
            ViewBag.SummaryRows = summaryRows;
            ViewBag.PendingRequestsCount = pendingReqsInMonth;
            ViewBag.LeaveRows = leaveRows;
            ViewBag.CanLock = _scope.IsCbRole || _scope.IsHrDirector;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            return View(periods);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Edit")]
        public async Task<IActionResult> SubmitForClosing(int month, int year, decimal standardWorkDays = 26m)
        {
            var period = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == month && t.PeriodYear == year);
            if (period == null)
            {
                period = new TimesheetPeriod { PeriodMonth = month, PeriodYear = year, StandardWorkDays = standardWorkDays };
                _db.TimesheetPeriods.Add(period);
            }

            period.StandardWorkDays = standardWorkDays;
            period.ClosingStatus = "SubmittedByCb";
            period.SubmittedByEmployeeId = _scope.CurrentEmployeeId;
            period.SubmittedAt = DateTime.Now;
            await _db.SaveChangesAsync();

            await _notify.SendAsync("gdnhansu", $"Trình phê duyệt khóa sổ bảng công kỳ {month}/{year}", "Chuyên viên C&B đã hoàn tất đối soát công và trình Giám đốc Nhân sự khóa sổ.");
            await _audit.LogAsync("TIMESHEET_SUBMIT_CLOSING", "TimesheetPeriods", $"{month}/{year}", "Open", "SubmittedByCb");
            TempData["Success"] = $"Chuyên viên C&B đã tổng hợp và trình Giám đốc Nhân sự phê duyệt khóa sổ bảng công kỳ {month}/{year}.";
            return RedirectToAction(nameof(Index), new { month, year });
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
                return RedirectToAction(nameof(Index), new { month, year });
            }

            var period = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == month && t.PeriodYear == year);
            if (period == null)
            {
                period = new TimesheetPeriod { PeriodMonth = month, PeriodYear = year, StandardWorkDays = standardWorkDays };
                _db.TimesheetPeriods.Add(period);
            }

            period.StandardWorkDays = standardWorkDays;
            period.IsLocked = lockNow;
            period.ClosingStatus = lockNow ? "Locked" : "Open";
            period.LockedByEmployeeId = lockNow ? _scope.CurrentEmployeeId : null;
            period.LockedAt = lockNow ? DateTime.Now : null;

            await _db.SaveChangesAsync();
            await _audit.LogAsync(lockNow ? "TIMESHEET_LOCK" : "TIMESHEET_UNLOCK", "TimesheetPeriods", $"{month}/{year}", null, $"IsLocked={lockNow}");

            TempData["Success"] = lockNow
                ? $"Đã phê duyệt khóa sổ bảng công kỳ {month}/{year} thành công. Sẵn sàng tính lương."
                : $"Đã mở khóa bảng công kỳ {month}/{year}.";
            return RedirectToAction(nameof(Index), new { month, year });
        }

        /// <summary>
        /// Tất toán / Hủy phép tồn năm trước quá hạn sau Quý I (31/03).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Edit")]
        public async Task<IActionResult> ExpireCarryOverLeave()
        {
            var emps = await _db.Employees.Where(e => e.CarryOverLeaveDays > 0).ToListAsync();
            int count = emps.Count;
            foreach (var e in emps)
            {
                e.CarryOverLeaveDays = 0m;
            }
            await _db.SaveChangesAsync();
            await _audit.LogAsync("LEAVE_EXPIRE_Q1_CARRYOVER", "Employees", DateTime.Today.Year.ToString(), null, $"Đã hủy phép tồn quá hạn Quý I cho {count} nhân sự");
            TempData["Success"] = $"Đã thực thi quyết toán hủy phép tồn năm trước sau hạn Quý I (31/03) cho {count} nhân sự.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> ExportExcel(int month, int year)
        {
            var employees = await _db.Employees
                .Include(e => e.Department)
                .Where(e => e.WorkStatus != "Resigned")
                .OrderBy(e => e.EmployeeCode)
                .ToListAsync();

            var rows = await BuildMonthlySummaryAsync(month, year, employees);

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add($"BangCong_{month:D2}_{year}");
            string[] headers = { "Mã NV", "Họ và tên", "Đơn vị", "Tổng công hưởng lương", "Công phép/công tác", "Nghỉ không lương/BHXH", "Phút đi muộn", "Giờ ca đêm", "OT 150% (h)", "OT 200% (h)", "OT 300% (h)" };
            for (int c = 0; c < headers.Length; c++)
            {
                ws.Cell(1, c + 1).Value = headers[c];
                ws.Cell(1, c + 1).Style.Font.Bold = true;
            }

            int r = 2;
            foreach (var row in rows)
            {
                ws.Cell(r, 1).Value = row.Employee.EmployeeCode;
                ws.Cell(r, 2).Value = row.Employee.FullName;
                ws.Cell(r, 3).Value = row.Employee.Department?.DepartmentName ?? "";
                ws.Cell(r, 4).Value = row.ActualWorkUnits;
                ws.Cell(r, 5).Value = row.PaidLeaveDays;
                ws.Cell(r, 6).Value = row.UnpaidLeaveDays;
                ws.Cell(r, 7).Value = row.TotalLateMinutes;
                ws.Cell(r, 8).Value = row.NightHours;
                ws.Cell(r, 9).Value = row.OtNormalHours;
                ws.Cell(r, 10).Value = row.OtWeekendHours;
                ws.Cell(r, 11).Value = row.OtHolidayHours;
                r++;
            }
            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BangCongTongHop_{month:D2}_{year}.xlsx");
        }

        private async Task<List<MonthlyTimesheetRow>> BuildMonthlySummaryAsync(int month, int year, List<Employee> employees)
        {
            var records = await _db.AttendanceRecords
                .Where(a => a.WorkDate.Month == month && a.WorkDate.Year == year)
                .ToListAsync();

            var leaves = await _db.LeaveRequests
                .Where(l => l.RequestType != "Resignation" && l.RequestType != "Overtime" &&
                            l.RequestStatus == "Approved" && l.FromDate.Month == month && l.FromDate.Year == year)
                .ToListAsync();

            return employees.Select(e =>
            {
                var empRecs = records.Where(a => a.EmployeeId == e.EmployeeId).ToList();
                var empLeaves = leaves.Where(l => l.EmployeeId == e.EmployeeId).ToList();
                return new MonthlyTimesheetRow
                {
                    Employee = e,
                    ActualWorkUnits = empRecs.Sum(x => x.WorkUnit),
                    PaidLeaveDays = empLeaves.Where(l => l.RequestType == "AnnualLeave" || l.RequestType == "PersonalPaid" || l.RequestType == "BusinessTrip").Sum(l => l.TotalDays),
                    UnpaidLeaveDays = empLeaves.Where(l => l.RequestType == "UnpaidLeave" || l.RequestType == "SickLeave" || l.RequestType == "MaternityLeave").Sum(l => l.TotalDays),
                    TotalLateMinutes = empRecs.Sum(x => x.LateMinutes),
                    NightHours = empRecs.Sum(x => x.NightHours),
                    OtNormalHours = empRecs.Where(x => x.DayType == "Normal").Sum(x => x.OvertimeHours),
                    OtWeekendHours = empRecs.Where(x => x.DayType == "Weekend").Sum(x => x.OvertimeHours),
                    OtHolidayHours = empRecs.Where(x => x.DayType == "Holiday").Sum(x => x.OvertimeHours)
                };
            }).ToList();
        }
    }
}
