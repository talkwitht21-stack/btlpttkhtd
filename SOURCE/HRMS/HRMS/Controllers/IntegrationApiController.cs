using HRMS.Data;
using HRMS.Models;
using HRMS.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Cổng API Tích hợp Mở chuẩn REST/JSON xác thực qua khóa X-Api-Key:
    /// 1. Nhận dữ liệu quẹt thẻ máy chấm công sinh trắc học (POST /api/integration/attendance-logs)
    /// 2. Xuất chứng từ phân bổ quỹ lương theo Trung tâm chi phí cho phần mềm Kế toán (GET /api/integration/payroll-allocation)
    /// 3. Xuất lô lệnh chi trả lương cho Cổng Ngân hàng doanh nghiệp (GET /api/integration/bank-payment-batch)
    /// </summary>
    [ApiController]
    [Route("api/integration")]
    [AllowAnonymous]
    public class IntegrationApiController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly EncryptionService _enc;
        private readonly AuditService _audit;

        public IntegrationApiController(AppDbContext db, AppJsonStore store, EncryptionService enc, AuditService audit)
        {
            _db = db;
            _store = store;
            _enc = enc;
            _audit = audit;
        }

        public class AttendanceLogBatchDto
        {
            public List<AttendanceDeviceEntryDto> Logs { get; set; } = new();
        }

        public class AttendanceDeviceEntryDto
        {
            public string EmployeeCode { get; set; } = "";
            public DateTime WorkDate { get; set; }
            public List<string> Punches { get; set; } = new();
            public decimal ExplicitOt { get; set; }
        }

        private bool IsAuthorizedApiKey()
        {
            string expected = _store.Read().RoundingConfig.IntegrationApiKey;
            if (!Request.Headers.TryGetValue("X-Api-Key", out var provided)) return false;
            return !string.IsNullOrWhiteSpace(expected) &&
                   string.Equals(provided.ToString().Trim(), expected.Trim(), StringComparison.Ordinal);
        }

        [HttpPost("attendance-logs")]
        public async Task<IActionResult> PushAttendanceLogs([FromBody] AttendanceLogBatchDto payload)
        {
            if (!IsAuthorizedApiKey())
            {
                return Unauthorized(new { error = "Khóa tích hợp X-Api-Key không hợp lệ hoặc bị thiếu." });
            }

            if (payload?.Logs == null || payload.Logs.Count == 0)
            {
                return BadRequest(new { error = "Danh sách log chấm công gửi lên trống." });
            }

            var storeData = _store.Read();
            var holidays = storeData.Holidays.Select(h => h.HolidayDate.Date).ToHashSet();
            int graceMinutes = storeData.RoundingConfig.LateGraceMinutes;
            var defaultShift = await _db.Shifts.OrderBy(s => s.ShiftId).FirstAsync();

            int processed = 0;
            int skippedFrozen = 0;

            foreach (var entry in payload.Logs)
            {
                DateTime workDate = entry.WorkDate.Date;
                bool frozen = await _db.TimesheetPeriods.AnyAsync(t => t.PeriodMonth == workDate.Month && t.PeriodYear == workDate.Year && t.IsLocked) ||
                              await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == workDate.Month && p.PeriodYear == workDate.Year && p.PayrollStatus == "Locked");
                if (frozen)
                {
                    skippedFrozen++;
                    continue;
                }

                var emp = await _db.Employees.FirstOrDefaultAsync(e => e.EmployeeCode == entry.EmployeeCode.Trim());
                if (emp == null) continue;

                var punchTimes = entry.Punches
                    .Select(p => TimeSpan.TryParse(p, out var ts) ? (TimeSpan?)ts : null)
                    .Where(ts => ts.HasValue)
                    .Select(ts => ts!.Value)
                    .ToList();
                if (punchTimes.Count == 0) continue;

                TimeSpan earliestIn = punchTimes.Min();
                TimeSpan latestOut = punchTimes.Max();

                var period = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == workDate.Month && t.PeriodYear == workDate.Year);
                if (period == null)
                {
                    period = new TimesheetPeriod { PeriodMonth = workDate.Month, PeriodYear = workDate.Year, StandardWorkDays = 26m };
                    _db.TimesheetPeriods.Add(period);
                    await _db.SaveChangesAsync();
                }

                var rec = await _db.AttendanceRecords.Include(a => a.Shift)
                    .FirstOrDefaultAsync(a => a.EmployeeId == emp.EmployeeId && a.WorkDate == workDate);
                var shift = rec?.Shift ?? defaultShift;

                int rawLate = Math.Max(0, (int)(earliestIn - shift.StartTime).TotalMinutes);
                int late = rawLate <= graceMinutes ? 0 : rawLate;
                string dayType = holidays.Contains(workDate)
                    ? "Holiday"
                    : (workDate.DayOfWeek == DayOfWeek.Saturday || workDate.DayOfWeek == DayOfWeek.Sunday ? "Weekend" : "Normal");

                decimal ot = entry.ExplicitOt;
                if (ot == 0m && !shift.IsNightShift && latestOut > shift.EndTime.Add(TimeSpan.FromMinutes(30)))
                {
                    ot = Math.Round((decimal)(latestOut - shift.EndTime).TotalHours, 1);
                }

                decimal nightHrs = shift.IsNightShift ? shift.StandardHours : 0m;
                if (rec == null)
                {
                    _db.AttendanceRecords.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = period.TimesheetPeriodId,
                        EmployeeId = emp.EmployeeId,
                        ShiftId = shift.ShiftId,
                        WorkDate = workDate,
                        CheckInTime = workDate.Add(earliestIn),
                        CheckOutTime = punchTimes.Count > 1 ? workDate.Add(latestOut) : null,
                        LateMinutes = late,
                        NightHours = nightHrs,
                        WorkUnit = 1.0m,
                        OvertimeHours = ot,
                        DayType = dayType,
                        AttendanceSource = "IntegrationApi"
                    });
                }
                else
                {
                    rec.CheckInTime = workDate.Add(earliestIn);
                    if (punchTimes.Count > 1) rec.CheckOutTime = workDate.Add(latestOut);
                    rec.LateMinutes = late;
                    rec.NightHours = nightHrs;
                    rec.WorkUnit = 1.0m;
                    if (ot > 0) rec.OvertimeHours = ot;
                    rec.DayType = dayType;
                    rec.AttendanceSource = "IntegrationApi";
                }
                processed++;
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("API_SYNC_ATTENDANCE", "AttendanceRecords", DateTime.Now.ToString("yyyy-MM-dd HH:mm"), null, $"Processed={processed}; SkippedFrozen={skippedFrozen}");
            return Ok(new { processed, skippedFrozen, message = $"Đồng bộ thành công {processed} bản ghi chấm công qua REST API." });
        }

        [HttpGet("payroll-allocation")]
        public async Task<IActionResult> GetPayrollAllocation([FromQuery] int month = 11, [FromQuery] int year = 2026)
        {
            if (!IsAuthorizedApiKey())
            {
                return Unauthorized(new { error = "Khóa tích hợp X-Api-Key không hợp lệ hoặc bị thiếu." });
            }

            var period = await _db.PayrollPeriods.FirstOrDefaultAsync(p => p.PeriodMonth == month && p.PeriodYear == year);
            if (period == null)
            {
                return NotFound(new { error = $"Không tìm thấy kỳ lương {month:D2}/{year}." });
            }

            var prm = _store.Read().Parameters;
            decimal ratio = prm.EmployeeInsuranceRate > 0 ? prm.EmployerInsuranceRate / prm.EmployeeInsuranceRate : (21.5m / 10.5m);

            var details = await _db.PayrollDetails
                .Include(d => d.Employee).ThenInclude(e => e!.Department)
                .Where(d => d.PayrollPeriodId == period.PayrollPeriodId)
                .ToListAsync();

            var allocation = details
                .GroupBy(d => new
                {
                    CostCenterCode = d.Employee?.Department?.CostCenterCode ?? "CC-GEN",
                    DepartmentCode = d.Employee?.Department?.DepartmentCode ?? "",
                    DepartmentName = d.Employee?.Department?.DepartmentName ?? ""
                })
                .Select(g => new
                {
                    g.Key.CostCenterCode,
                    g.Key.DepartmentCode,
                    g.Key.DepartmentName,
                    EmployeeCount = g.Count(),
                    TotalGross = g.Sum(x => x.GrossSalary),
                    EmployerInsurance215 = g.Sum(x => Math.Round(x.InsuranceDeduction * ratio, 0, MidpointRounding.AwayFromZero)),
                    EmployeeInsurance105 = g.Sum(x => x.InsuranceDeduction),
                    TotalPersonalIncomeTax = g.Sum(x => x.PersonalIncomeTaxAmount),
                    TotalNet = g.Sum(x => x.NetSalary)
                })
                .OrderBy(x => x.CostCenterCode)
                .ToList();

            await _audit.LogAsync("API_GET_ALLOCATION", "PayrollPeriods", $"{month:D2}/{year}", null, $"Truy xuất chứng từ kế toán ({allocation.Count} Cost Center)");
            return Ok(new
            {
                period = $"{month:D2}/{year}",
                status = period.PayrollStatus,
                currency = "VND",
                allocation
            });
        }

        [HttpGet("bank-payment-batch")]
        public async Task<IActionResult> GetBankPaymentBatch([FromQuery] int month = 11, [FromQuery] int year = 2026)
        {
            if (!IsAuthorizedApiKey())
            {
                return Unauthorized(new { error = "Khóa tích hợp X-Api-Key không hợp lệ hoặc bị thiếu." });
            }

            var period = await _db.PayrollPeriods.FirstOrDefaultAsync(p => p.PeriodMonth == month && p.PeriodYear == year);
            if (period == null || period.PayrollStatus != "Locked")
            {
                return BadRequest(new { error = $"Kỳ lương {month:D2}/{year} chưa khóa sổ Cấp 3, chưa thể cấp lô lệnh chi ngân hàng." });
            }

            var details = await _db.PayrollDetails
                .Include(d => d.Employee)
                .Where(d => d.PayrollPeriodId == period.PayrollPeriodId && d.NetSalary > 0)
                .OrderBy(d => d.Employee!.EmployeeCode)
                .ToListAsync();

            var beneficiaries = details.Select(d => new
            {
                employeeCode = d.Employee?.EmployeeCode,
                beneficiaryName = d.Employee?.FullName,
                bankName = d.Employee?.BankName,
                bankAccount = _enc.Decrypt(d.Employee?.BankAccountEncrypted),
                amount = d.NetSalary,
                description = $"CHI LUONG T{month:D2}/{year} - {d.Employee?.EmployeeCode}"
            }).ToList();

            await _audit.LogAsync("API_GET_BANK_BATCH", "PayrollPeriods", $"{month:D2}/{year}", null, $"Truy xuất {beneficiaries.Count} giao dịch chi lương");
            return Ok(new
            {
                period = $"{month:D2}/{year}",
                status = period.PayrollStatus,
                currency = "VND",
                totalAmount = beneficiaries.Sum(x => x.amount),
                transactionCount = beneficiaries.Count,
                beneficiaries
            });
        }
    }
}
