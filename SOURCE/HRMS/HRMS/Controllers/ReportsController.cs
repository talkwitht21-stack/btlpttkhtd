using ClosedXML.Excel;
using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Thống kê nhân sự trực quan và xuất các báo cáo sử dụng lao động, BHXH (mẫu D02-LT), phân bổ quỹ lương.
    /// </summary>
    public class ReportsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly EncryptionService _enc;
        private readonly AuditService _audit;

        public ReportsController(AppDbContext db, EncryptionService enc, AuditService audit)
        {
            _db = db;
            _enc = enc;
            _audit = audit;
        }

        [HasPermission(HrmsModules.Statistics, "View")]
        public async Task<IActionResult> Statistics(DateTime? asOfDate)
        {
            DateTime date = (asOfDate ?? DateTime.Today).Date;

            // Quân số tại ngày chọn: đã vào làm trước ngày đó và chưa chấm dứt hợp đồng trước ngày đó
            var employees = await _db.Employees.Include(e => e.Department).Include(e => e.LaborContracts).ToListAsync();
            var terminated = await _db.LeaveRequests
                .Where(l => l.RequestType == "Resignation" && l.RequestStatus == "Completed")
                .ToDictionaryAsync(l => l.EmployeeId, l => l.ToDate);

            var onBoard = employees.Where(e => e.HireDate <= date && !(terminated.TryGetValue(e.EmployeeId, out var td) && td < date)).ToList();

            ViewBag.AsOfDate = date;
            ViewBag.Total = onBoard.Count;
            ViewBag.ByDept = onBoard.GroupBy(e => e.Department?.DepartmentName ?? "Khác").Select(g => new { Name = g.Key, Count = g.Count() }).OrderByDescending(x => x.Count).ToList();
            ViewBag.ByStatus = onBoard.GroupBy(e => e.WorkStatus).Select(g => new { Name = g.Key, Count = g.Count() }).ToList();

            // Biến động nhân sự 6 tháng gần nhất (tuyển mới / nghỉ việc)
            var months = Enumerable.Range(0, 6).Select(i => new DateTime(date.Year, date.Month, 1).AddMonths(-5 + i)).ToList();
            ViewBag.MonthLabels = months.Select(m => $"{m.Month:D2}/{m.Year}").ToList();
            ViewBag.Hires = months.Select(m => employees.Count(e => e.HireDate.Year == m.Year && e.HireDate.Month == m.Month)).ToList();
            ViewBag.Leavers = months.Select(m => terminated.Values.Count(d => d.Year == m.Year && d.Month == m.Month)).ToList();
            return View();
        }

        [HasPermission(HrmsModules.Reports, "View")]
        public IActionResult ExportCenter() => View();

        /// <summary>Báo cáo tình hình sử dụng lao động.</summary>
        [HttpGet]
        [HasPermission(HrmsModules.Reports, "Export")]
        public async Task<IActionResult> ExportLaborUsage()
        {
            var emps = await _db.Employees.Include(e => e.Department).Include(e => e.Position)
                .Include(e => e.LaborContracts).OrderBy(e => e.EmployeeCode).ToListAsync();

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("SuDungLaoDong");
            ws.Cell(1, 1).Value = "BÁO CÁO TÌNH HÌNH SỬ DỤNG LAO ĐỘNG";
            ws.Cell(1, 1).Style.Font.Bold = true;
            string[] h = { "STT", "Mã NV", "Họ tên", "Giới tính", "Ngày sinh", "Phòng ban", "Chức danh", "Loại HĐLĐ", "Ngày vào làm", "Trạng thái" };
            for (int i = 0; i < h.Length; i++) { ws.Cell(3, i + 1).Value = h[i]; ws.Cell(3, i + 1).Style.Font.Bold = true; }
            int r = 4, stt = 1;
            foreach (var e in emps)
            {
                var c = e.LaborContracts.Where(x => x.ContractType != "Appendix").OrderByDescending(x => x.StartDate).FirstOrDefault();
                ws.Cell(r, 1).Value = stt++;
                ws.Cell(r, 2).Value = e.EmployeeCode;
                ws.Cell(r, 3).Value = e.FullName;
                ws.Cell(r, 4).Value = e.Gender == "Male" ? "Nam" : "Nữ";
                ws.Cell(r, 5).Value = e.DateOfBirth.ToString("dd/MM/yyyy");
                ws.Cell(r, 6).Value = e.Department?.DepartmentName;
                ws.Cell(r, 7).Value = e.Position?.PositionTitle;
                ws.Cell(r, 8).Value = c?.ContractType;
                ws.Cell(r, 9).Value = e.HireDate.ToString("dd/MM/yyyy");
                ws.Cell(r, 10).Value = e.WorkStatus;
                r++;
            }
            ws.Columns().AdjustToContents();
            await _audit.LogAsync("REPORT_EXPORT_LABOR", "Employees", "ExportLaborUsage", null, $"{emps.Count} dòng");
            return Excel(wb, "BaoCao_SuDungLaoDong.xlsx");
        }

        /// <summary>Báo cáo BHXH - bảng kê biến động và trích nộp theo mẫu D02-LT.</summary>
        [HttpGet]
        [HasPermission(HrmsModules.Reports, "Export")]
        public async Task<IActionResult> ExportInsurance(int month = 11, int year = 2026)
        {
            var list = await _db.InsuranceAdjustments
                .Include(a => a.InsuranceProfile).ThenInclude(p => p!.Employee)
                .Where(a => a.PeriodMonth == month && a.PeriodYear == year)
                .ToListAsync();

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("D02-LT");
            ws.Cell(1, 1).Value = $"DANH SÁCH LAO ĐỘNG THAM GIA BHXH, BHYT, BHTN (Mẫu D02-LT) - KỲ {month:D2}/{year}";
            ws.Cell(1, 1).Style.Font.Bold = true;
            string[] h = { "STT", "Họ tên", "Mã số BHXH", "Loại biến động", "Mức lương đóng", "DN đóng (21,5%)", "NLĐ đóng (10,5%)", "Nơi KCB", "Ghi chú" };
            for (int i = 0; i < h.Length; i++) { ws.Cell(3, i + 1).Value = h[i]; ws.Cell(3, i + 1).Style.Font.Bold = true; }
            int r = 4, stt = 1;
            foreach (var a in list)
            {
                ws.Cell(r, 1).Value = stt++;
                ws.Cell(r, 2).Value = a.InsuranceProfile?.Employee?.FullName;
                ws.Cell(r, 3).Value = a.InsuranceProfile?.SocialInsuranceNumber;
                ws.Cell(r, 4).Value = a.ChangeType;
                ws.Cell(r, 5).Value = a.InsuranceSalaryBase;
                ws.Cell(r, 6).Value = Math.Round(a.InsuranceSalaryBase * a.EmployerRate / 100m, 0);
                ws.Cell(r, 7).Value = Math.Round(a.InsuranceSalaryBase * a.EmployeeRate / 100m, 0);
                ws.Cell(r, 8).Value = a.InsuranceProfile?.HospitalCode;
                ws.Cell(r, 9).Value = a.Note;
                r++;
            }
            ws.Columns().AdjustToContents();
            await _audit.LogAsync("REPORT_EXPORT_BHXH", "InsuranceAdjustments", $"{month:D2}/{year}", null, $"{list.Count} dòng");
            return Excel(wb, $"BaoCao_BHXH_D02LT_{month:D2}_{year}.xlsx");
        }

        /// <summary>Phân bổ quỹ lương theo phòng ban (trung tâm chi phí) phục vụ hạch toán kế toán.</summary>
        [HttpGet]
        [HasPermission(HrmsModules.Reports, "Export")]
        public async Task<IActionResult> ExportPayrollAllocation(int month = 11, int year = 2026)
        {
            var details = await _db.PayrollDetails
                .Include(d => d.Employee).ThenInclude(e => e!.Department)
                .Where(d => d.PayrollPeriod!.PeriodMonth == month && d.PayrollPeriod.PeriodYear == year)
                .ToListAsync();

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("PhanBoQuyLuong");
            ws.Cell(1, 1).Value = $"BẢNG PHÂN BỔ QUỸ LƯƠNG THEO PHÒNG BAN - KỲ {month:D2}/{year}";
            ws.Cell(1, 1).Style.Font.Bold = true;
            string[] h = { "Mã đơn vị", "Phòng ban", "Số NV", "Tổng Gross", "BHXH NLĐ", "Thuế TNCN", "Tổng Net" };
            for (int i = 0; i < h.Length; i++) { ws.Cell(3, i + 1).Value = h[i]; ws.Cell(3, i + 1).Style.Font.Bold = true; }
            int r = 4;
            foreach (var g in details.GroupBy(d => d.Employee!.Department))
            {
                ws.Cell(r, 1).Value = g.Key?.DepartmentCode;
                ws.Cell(r, 2).Value = g.Key?.DepartmentName;
                ws.Cell(r, 3).Value = g.Count();
                ws.Cell(r, 4).Value = g.Sum(x => x.GrossSalary);
                ws.Cell(r, 5).Value = g.Sum(x => x.InsuranceDeduction);
                ws.Cell(r, 6).Value = g.Sum(x => x.PersonalIncomeTaxAmount);
                ws.Cell(r, 7).Value = g.Sum(x => x.NetSalary);
                r++;
            }
            ws.Columns().AdjustToContents();
            await _audit.LogAsync("REPORT_EXPORT_PAYROLL_ALLOC", "PayrollDetails", $"{month:D2}/{year}", null, $"{details.Count} dòng");
            return Excel(wb, $"BaoCao_PhanBoQuyLuong_{month:D2}_{year}.xlsx");
        }

        private FileContentResult Excel(XLWorkbook wb, string name)
        {
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
        }
    }
}
