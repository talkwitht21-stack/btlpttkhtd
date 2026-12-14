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
    /// Quản lý đồng bộ dữ liệu chấm công (Chấm công Web/Di động kèm xác thực bán kính GPS & dải IP Wi-Fi nội bộ;
    /// đồng bộ tệp CSV/log quẹt thô nhiều lần trong ngày tự lọc giờ vào sớm nhất - giờ ra muộn nhất & tự nhận diện ngày lễ)
    /// và điều chỉnh dữ liệu chấm công có lưu vết.
    /// </summary>
    [HasPermission(HrmsModules.Attendance, "View")]
    public class AttendanceController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;

        public AttendanceController(AppDbContext db, AppJsonStore store, ScopeService scope, AuditService audit)
        {
            _db = db;
            _store = store;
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
                .Take(120)
                .ToListAsync();

            var period = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == m && t.PeriodYear == y);
            bool payrollLocked = await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == m && p.PeriodYear == y && p.PayrollStatus == "Locked");

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.IsPeriodLocked = (period?.IsLocked ?? false) || payrollLocked;
            ViewBag.CanAdjust = _scope.IsCbRole || _scope.IsHrDirector;
            ViewBag.Employees = await empQuery.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.FullName).ToListAsync();

            if (_scope.CurrentEmployeeId.HasValue)
            {
                var myEmp = await _db.Employees.Include(e => e.Department).FirstOrDefaultAsync(e => e.EmployeeId == _scope.CurrentEmployeeId.Value);
                ViewBag.MyDepartment = myEmp?.Department;
            }

            return View(list);
        }

        /// <summary>
        /// Ghi nhận chấm công di động / Web kèm xác thực tọa độ GPS trong bán kính văn phòng và/hoặc dải IP Wi-Fi nội bộ.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> WebPunch(double? latitude, double? longitude, string? clientWifiIp, string? returnToEss = null)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Error"] = "Tài khoản quản trị độc lập không có hồ sơ chấm công cá nhân.";
                return RedirectAfterPunch(returnToEss);
            }

            DateTime today = DateTime.Today;
            if (await IsMonthFrozenAsync(today.Month, today.Year))
            {
                TempData["Error"] = "Kỳ bảng công hoặc bảng lương tháng này đã khóa sổ, không thể ghi chấm công mới.";
                return RedirectAfterPunch(returnToEss);
            }

            var emp = await _db.Employees.Include(e => e.Department).FirstAsync(e => e.EmployeeId == empId.Value);
            var dept = emp.Department;
            double officeLat = dept?.OfficeLatitude ?? 20.9756;
            double officeLon = dept?.OfficeLongitude ?? 105.8189;
            int maxRadius = dept?.AllowedRadiusMeters ?? 350;
            string allowedPrefix = dept?.AllowedWifiIpPrefix ?? "192.168.";

            double punchLat = latitude ?? officeLat;
            double punchLon = longitude ?? officeLon;
            string remoteIp = !string.IsNullOrWhiteSpace(clientWifiIp)
                ? clientWifiIp.Trim()
                : (HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1");

            double distMeters = CalculateHaversineMeters(officeLat, officeLon, punchLat, punchLon);
            bool gpsValid = distMeters <= maxRadius;
            bool wifiValid = remoteIp.StartsWith(allowedPrefix, StringComparison.OrdinalIgnoreCase) ||
                             remoteIp == "127.0.0.1" || remoteIp == "::1";

            // Nếu người dùng truyền tọa độ lệch quá bán kính văn phòng và IP Wi-Fi cũng ngoài mạng nội bộ -> chặn chấm công
            if (latitude.HasValue && longitude.HasValue && !gpsValid && (!string.IsNullOrWhiteSpace(clientWifiIp) && !wifiValid))
            {
                TempData["Error"] = $"Từ chối chấm công: Vị trí GPS cách văn phòng {distMeters:N0}m (vượt bán kính cho phép {maxRadius}m) và địa chỉ IP {remoteIp} không thuộc mạng Wi-Fi nội bộ ({allowedPrefix}*).";
                return RedirectAfterPunch(returnToEss);
            }
            if (latitude.HasValue && longitude.HasValue && !gpsValid && string.IsNullOrWhiteSpace(clientWifiIp))
            {
                TempData["Error"] = $"Từ chối chấm công: Vị trí GPS hiện tại cách văn phòng {distMeters:N0}m (vượt bán kính cho phép {maxRadius}m).";
                return RedirectAfterPunch(returnToEss);
            }

            var storeData = _store.Read();
            int graceMinutes = storeData.RoundingConfig.LateGraceMinutes;
            bool isHoliday = storeData.Holidays.Any(h => h.HolidayDate.Date == today);

            var period = await GetOrCreatePeriodAsync(today.Month, today.Year);
            var rec = await _db.AttendanceRecords.Include(a => a.Shift).FirstOrDefaultAsync(a => a.EmployeeId == empId.Value && a.WorkDate == today);
            var shift = rec?.Shift ?? await _db.Shifts.Where(s => s.IsActive).OrderBy(s => s.ShiftId).FirstAsync();

            if (rec == null || !rec.CheckInTime.HasValue)
            {
                int rawLate = Math.Max(0, (int)(DateTime.Now.TimeOfDay - shift.StartTime).TotalMinutes);
                int late = rawLate <= graceMinutes ? 0 : rawLate;
                string dayType = isHoliday ? "Holiday" : (today.DayOfWeek == DayOfWeek.Saturday || today.DayOfWeek == DayOfWeek.Sunday ? "Weekend" : "Normal");

                if (rec == null)
                {
                    _db.AttendanceRecords.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = period.TimesheetPeriodId,
                        EmployeeId = empId.Value,
                        ShiftId = shift.ShiftId,
                        WorkDate = today,
                        CheckInTime = DateTime.Now,
                        LateMinutes = late,
                        NightHours = shift.IsNightShift ? shift.StandardHours : 0m,
                        WorkUnit = 1.0m,
                        DayType = dayType,
                        AttendanceSource = "WebGps",
                        GpsCoordinates = $"{punchLat:F4},{punchLon:F4} ({distMeters:N0}m)",
                        PunchIpAddress = remoteIp
                    });
                }
                else
                {
                    rec.CheckInTime = DateTime.Now;
                    rec.LateMinutes = late;
                    rec.NightHours = shift.IsNightShift ? shift.StandardHours : 0m;
                    rec.WorkUnit = 1.0m;
                    rec.DayType = dayType;
                    rec.AttendanceSource = "WebGps";
                    rec.GpsCoordinates = $"{punchLat:F4},{punchLon:F4} ({distMeters:N0}m)";
                    rec.PunchIpAddress = remoteIp;
                }
                TempData["Success"] = $"Đã ghi nhận chấm công Giờ vào thành công (Khoảng cách GPS: {distMeters:N0}m, IP: {remoteIp}).";
            }
            else
            {
                rec.CheckOutTime = DateTime.Now;
                if (rec.WorkUnit == 0) rec.WorkUnit = 1.0m;
                rec.GpsCoordinates = $"{punchLat:F4},{punchLon:F4} ({distMeters:N0}m)";
                rec.PunchIpAddress = remoteIp;
                TempData["Success"] = $"Đã đồng bộ cập nhật Giờ ra thành công (Khoảng cách GPS: {distMeters:N0}m).";
            }

            await _db.SaveChangesAsync();
            return RedirectAfterPunch(returnToEss, today.Month, today.Year);
        }

        /// <summary>
        /// Đồng bộ dữ liệu máy chấm công hỗ trợ cả tệp tải lên (.csv/.txt) và chuỗi văn bản;
        /// tự động gộp nhiều lần quẹt thô trong cùng 1 ngày (lấy giờ vào sớm nhất & giờ ra muộn nhất) và tự gắn ngày Lễ.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Attendance, "Edit")]
        public async Task<IActionResult> SyncDeviceCsv(string? csvLines, IFormFile? csvFile)
        {
            string combinedText = csvLines ?? "";
            if (csvFile != null && csvFile.Length > 0)
            {
                using var reader = new StreamReader(csvFile.OpenReadStream());
                combinedText = combinedText + "\n" + await reader.ReadToEndAsync();
            }

            if (string.IsNullOrWhiteSpace(combinedText))
            {
                TempData["Error"] = "Vui lòng nhập dữ liệu log hoặc chọn tệp CSV/TXT từ máy chấm công.";
                return RedirectToAction(nameof(Index));
            }

            var storeData = _store.Read();
            var holidayDates = storeData.Holidays.Select(h => h.HolidayDate.Date).ToHashSet();
            int graceMinutes = storeData.RoundingConfig.LateGraceMinutes;
            var defaultShift = await _db.Shifts.OrderBy(s => s.ShiftId).FirstAsync();

            // Gom nhóm theo (EmployeeCode, WorkDate) để xử lý cả log thô nhiều lần quẹt (MãNV,yyyy-MM-dd,HH:mm) lẫn dòng tổng hợp (MãNV,yyyy-MM-dd,In,Out,OT)
            var groupedLogs = new Dictionary<(string EmpCode, DateTime Date), (List<TimeSpan> Punches, decimal ExplicitOt)>();

            foreach (string rawLine in combinedText.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = rawLine.Trim().Split(',');
                if (parts.Length < 3) continue;

                string empCode = parts[0].Trim();
                if (!DateTime.TryParse(parts[1].Trim(), out DateTime parsedDt)) continue;
                DateTime workDate = parsedDt.Date;

                var key = (empCode, workDate);
                if (!groupedLogs.TryGetValue(key, out var entry))
                {
                    entry = (new List<TimeSpan>(), 0m);
                }

                if (TimeSpan.TryParse(parts[2].Trim(), out TimeSpan ts1)) entry.Punches.Add(ts1);
                if (parts.Length >= 4 && TimeSpan.TryParse(parts[3].Trim(), out TimeSpan ts2)) entry.Punches.Add(ts2);
                if (parts.Length >= 5 && decimal.TryParse(parts[4].Trim(), out decimal otVal)) entry.ExplicitOt = Math.Max(entry.ExplicitOt, otVal);

                groupedLogs[key] = entry;
            }

            int synced = 0;
            foreach (var kv in groupedLogs)
            {
                string empCode = kv.Key.EmpCode;
                DateTime workDate = kv.Key.Date;
                if (kv.Value.Punches.Count == 0) continue;
                if (await IsMonthFrozenAsync(workDate.Month, workDate.Year)) continue;

                var emp = await _db.Employees.FirstOrDefaultAsync(e => e.EmployeeCode == empCode);
                if (emp == null) continue;

                TimeSpan earliestIn = kv.Value.Punches.Min();
                TimeSpan latestOut = kv.Value.Punches.Max();

                var period = await GetOrCreatePeriodAsync(workDate.Month, workDate.Year);
                var rec = await _db.AttendanceRecords.Include(a => a.Shift)
                    .FirstOrDefaultAsync(a => a.EmployeeId == emp.EmployeeId && a.WorkDate == workDate);
                var activeShift = rec?.Shift ?? defaultShift;

                int rawLate = Math.Max(0, (int)(earliestIn - activeShift.StartTime).TotalMinutes);
                int late = rawLate <= graceMinutes ? 0 : rawLate;
                string dayType = holidayDates.Contains(workDate)
                    ? "Holiday"
                    : (workDate.DayOfWeek == DayOfWeek.Saturday || workDate.DayOfWeek == DayOfWeek.Sunday ? "Weekend" : "Normal");

                decimal ot = kv.Value.ExplicitOt;
                if (ot == 0m && !activeShift.IsNightShift && latestOut > activeShift.EndTime.Add(TimeSpan.FromMinutes(30)))
                {
                    ot = Math.Round((decimal)(latestOut - activeShift.EndTime).TotalHours, 1);
                }

                if (rec == null)
                {
                    _db.AttendanceRecords.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = period.TimesheetPeriodId,
                        EmployeeId = emp.EmployeeId,
                        ShiftId = activeShift.ShiftId,
                        WorkDate = workDate,
                        CheckInTime = workDate.Add(earliestIn),
                        CheckOutTime = latestOut > earliestIn ? workDate.Add(latestOut) : null,
                        LateMinutes = late,
                        OvertimeHours = ot,
                        NightHours = activeShift.IsNightShift ? activeShift.StandardHours : 0m,
                        DayType = dayType,
                        WorkUnit = 1.0m,
                        AttendanceSource = "Biometric"
                    });
                }
                else
                {
                    rec.CheckInTime = workDate.Add(earliestIn);
                    if (latestOut > earliestIn) rec.CheckOutTime = workDate.Add(latestOut);
                    rec.LateMinutes = late;
                    rec.OvertimeHours = ot;
                    rec.NightHours = activeShift.IsNightShift ? activeShift.StandardHours : rec.NightHours;
                    rec.DayType = dayType;
                    rec.WorkUnit = 1.0m;
                    rec.AttendanceSource = "Biometric";
                }
                synced++;
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("ATTENDANCE_SYNC_CSV", "AttendanceRecords", DateTime.Today.ToString("yyyy-MM-dd"), null, $"Đồng bộ & gộp quẹt trùng {synced} bản ghi công");
            TempData["Success"] = $"Đồng bộ, tự nhận diện ngày lễ và lọc trùng thành công {synced} bản ghi công.";
            return RedirectToAction(nameof(Index));
        }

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

            string oldVal = $"Unit={rec.WorkUnit}; OT={rec.OvertimeHours}; Day={rec.DayType}; Late={rec.LateMinutes}";
            rec.WorkUnit = Math.Clamp(workUnit, 0m, 1.5m);
            rec.OvertimeHours = Math.Max(0m, overtimeHours);
            rec.DayType = dayType;
            if (rec.WorkUnit >= 1.0m) rec.LateMinutes = 0;
            rec.AttendanceSource = "ManualAdjust";
            rec.AdjustReason = adjustReason.Trim();
            await _db.SaveChangesAsync();

            await _audit.LogAsync("ATTENDANCE_ADJUST", "AttendanceRecords", recordId.ToString(), oldVal,
                $"Unit={rec.WorkUnit}; OT={rec.OvertimeHours}; Day={rec.DayType}; Reason={rec.AdjustReason}");

            TempData["Success"] = $"Đã điều chỉnh công ngày {rec.WorkDate:dd/MM/yyyy} của {rec.Employee?.FullName}.";
            return RedirectToAction(nameof(Index), new { month = rec.WorkDate.Month, year = rec.WorkDate.Year });
        }

        private IActionResult RedirectAfterPunch(string? returnToEss, int? month = null, int? year = null)
        {
            if (!string.IsNullOrEmpty(returnToEss))
            {
                return RedirectToAction("MyAttendance", "SelfService");
            }
            return RedirectToAction(nameof(Index), new { month, year });
        }

        private static double CalculateHaversineMeters(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371000.0;
            double dLat = (lat2 - lat1) * Math.PI / 180.0;
            double dLon = (lon2 - lon1) * Math.PI / 180.0;
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return R * c;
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
