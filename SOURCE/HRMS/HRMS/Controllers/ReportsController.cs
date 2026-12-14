using System.Text.Json;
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
    /// Thống kê nhân sự đa chiều (quân số ngày, độ tuổi, thâm niên, tỷ lệ nghỉ việc, tiến độ định biên, quỹ lương Trung tâm chi phí)
    /// và Trung tâm xem trước / xuất báo cáo quản trị &amp; pháp lý Excel.
    /// </summary>
    public class ReportsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;

        public ReportsController(AppDbContext db, AppJsonStore store, ScopeService scope, AuditService audit)
        {
            _db = db;
            _store = store;
            _scope = scope;
            _audit = audit;
        }

        public class LabelCountRow
        {
            public string Label { get; set; } = "";
            public int Count { get; set; }
            public decimal RatePercent { get; set; }
        }

        public class CostCenterRow
        {
            public string CostCenterCode { get; set; } = "";
            public string DepartmentCode { get; set; } = "";
            public string DepartmentName { get; set; } = "";
            public int EmployeeCount { get; set; }
            public decimal TotalGross { get; set; }
            public decimal EmployerInsurance { get; set; }
            public decimal EmployeeInsurance { get; set; }
            public decimal TotalPit { get; set; }
            public decimal TotalNet { get; set; }
        }

        public class RecruitmentProgressRow
        {
            public string DepartmentName { get; set; } = "";
            public string PositionTitle { get; set; } = "";
            public int HeadcountLimit { get; set; }
            public int CurrentActive { get; set; }
            public int ApprovedOpenings { get; set; }
            public int VacancyGap { get; set; }
        }

        public class LaborPreviewRow
        {
            public string EmployeeCode { get; set; } = "";
            public string FullName { get; set; } = "";
            public string GenderText { get; set; } = "";
            public string DateOfBirthText { get; set; } = "";
            public string DepartmentName { get; set; } = "";
            public string PositionTitle { get; set; } = "";
            public string ContractType { get; set; } = "";
            public string HireDateText { get; set; } = "";
            public string WorkStatus { get; set; } = "";
        }

        public class BhxhPreviewRow
        {
            public string FullName { get; set; } = "";
            public string SocialInsuranceNumber { get; set; } = "";
            public string ChangeType { get; set; } = "";
            public decimal InsuranceSalaryBase { get; set; }
            public decimal EmployerContribution { get; set; }
            public decimal EmployeeContribution { get; set; }
            public string HospitalCode { get; set; } = "";
            public string Note { get; set; } = "";
        }

        [HasPermission(HrmsModules.Statistics, "View")]
        public async Task<IActionResult> Statistics(DateTime? asOfDate, int? departmentId)
        {
            DateTime date = (asOfDate ?? DateTime.Today).Date;
            var accessibleDeptIds = await _scope.GetAccessibleDepartmentIdsAsync();

            var empQuery = await _scope.ApplyEmployeeScopeAsync(
                _db.Employees.Include(e => e.Department).Include(e => e.Position).Include(e => e.LaborContracts));
            if (departmentId.HasValue && accessibleDeptIds.Contains(departmentId.Value))
            {
                empQuery = empQuery.Where(e => e.DepartmentId == departmentId.Value);
            }

            var employees = await empQuery.ToListAsync();
            var empIds = employees.Select(e => e.EmployeeId).ToHashSet();

            var terminated = await _db.LeaveRequests
                .Where(l => l.RequestType == "Resignation" && l.RequestStatus == "Completed" && empIds.Contains(l.EmployeeId))
                .GroupBy(l => l.EmployeeId)
                .ToDictionaryAsync(g => g.Key, g => g.Max(x => x.ToDate));

            var onBoard = employees
                .Where(e => e.HireDate <= date && !(terminated.TryGetValue(e.EmployeeId, out var td) && td < date))
                .ToList();

            // Chấm công & nghỉ phép trong ngày đang xem
            int presentToday = await _db.AttendanceRecords
                .CountAsync(a => a.WorkDate == date && empIds.Contains(a.EmployeeId) && a.WorkUnit > 0);
            int onLeaveToday = await _db.LeaveRequests
                .CountAsync(l => l.RequestStatus == "Approved" &&
                                 l.RequestType != "Resignation" &&
                                 l.RequestType != "Overtime" &&
                                 l.RequestType != "AttendanceExplanation" &&
                                 l.FromDate <= date && l.ToDate >= date &&
                                 empIds.Contains(l.EmployeeId));

            var byDept = onBoard
                .GroupBy(e => e.Department?.DepartmentName ?? "Khác")
                .Select(g => new LabelCountRow { Label = g.Key, Count = g.Count() })
                .OrderByDescending(x => x.Count)
                .ToList();

            var byStatus = onBoard
                .GroupBy(e => e.WorkStatus)
                .Select(g => new LabelCountRow { Label = g.Key, Count = g.Count() })
                .ToList();

            // Cơ cấu độ tuổi
            var ageBands = new List<LabelCountRow>
            {
                new() { Label = "Dưới 25 tuổi", Count = onBoard.Count(e => CalcYears(e.DateOfBirth, date) < 25) },
                new() { Label = "25 – 34 tuổi", Count = onBoard.Count(e => { int a = CalcYears(e.DateOfBirth, date); return a >= 25 && a <= 34; }) },
                new() { Label = "35 – 44 tuổi", Count = onBoard.Count(e => { int a = CalcYears(e.DateOfBirth, date); return a >= 35 && a <= 44; }) },
                new() { Label = "Từ 45 tuổi trở lên", Count = onBoard.Count(e => CalcYears(e.DateOfBirth, date) >= 45) }
            };

            // Cơ cấu thâm niên
            var seniorityBands = new List<LabelCountRow>
            {
                new() { Label = "Dưới 1 năm", Count = onBoard.Count(e => (date - e.HireDate).TotalDays < 365.25) },
                new() { Label = "1 – 3 năm", Count = onBoard.Count(e => { double y = (date - e.HireDate).TotalDays / 365.25; return y >= 1 && y < 3; }) },
                new() { Label = "3 – 5 năm", Count = onBoard.Count(e => { double y = (date - e.HireDate).TotalDays / 365.25; return y >= 3 && y < 5; }) },
                new() { Label = "Từ 5 năm trở lên", Count = onBoard.Count(e => (date - e.HireDate).TotalDays / 365.25 >= 5) }
            };

            // Tỷ lệ nghỉ việc (Turnover Rate %) theo đơn vị trong 12 tháng gần nhất
            DateTime yearAgo = date.AddMonths(-12);
            var turnoverRows = employees
                .GroupBy(e => e.Department?.DepartmentName ?? "Khác")
                .Select(g =>
                {
                    int activeCnt = g.Count(e => e.WorkStatus != "Resigned");
                    int leaverCnt = g.Count(e =>
                        (e.WorkStatus == "Resigned" && e.ResignationDate >= yearAgo) ||
                        (terminated.TryGetValue(e.EmployeeId, out var rDate) && rDate >= yearAgo && rDate <= date));
                    int denom = Math.Max(1, activeCnt + leaverCnt);
                    return new LabelCountRow
                    {
                        Label = g.Key,
                        Count = leaverCnt,
                        RatePercent = Math.Round((decimal)leaverCnt / denom * 100m, 1)
                    };
                })
                .OrderByDescending(x => x.RatePercent)
                .ToList();

            // Tiến độ tuyển dụng so với định biên
            var positions = await _db.Positions
                .Include(p => p.Department)
                .Include(p => p.Employees)
                .Include(p => p.RecruitmentRequests)
                .Where(p => accessibleDeptIds.Contains(p.DepartmentId) &&
                            (!departmentId.HasValue || p.DepartmentId == departmentId.Value))
                .OrderBy(p => p.DepartmentId)
                .ToListAsync();

            var quotaRows = positions.Select(p =>
            {
                int currentActive = p.Employees.Count(e => e.WorkStatus != "Resigned");
                int approvedQty = p.RecruitmentRequests
                    .Where(r => r.RequestStatus == "Approved" || r.RequestStatus == "InProgress")
                    .Sum(r => r.Quantity);
                return new RecruitmentProgressRow
                {
                    DepartmentName = p.Department?.DepartmentName ?? "",
                    PositionTitle = p.PositionTitle,
                    HeadcountLimit = p.HeadcountLimit,
                    CurrentActive = currentActive,
                    ApprovedOpenings = approvedQty,
                    VacancyGap = Math.Max(0, p.HeadcountLimit - currentActive)
                };
            }).ToList();

            // Phân bổ chi phí lương kỳ gần nhất theo Trung tâm chi phí (ẩn nếu vai trò không được xem lương? Vẫn cho GĐ/C&B/Kế toán/GĐNS)
            bool canViewCost = _scope.IsBoard || _scope.IsHrDirector || _scope.IsCbRole || _scope.IsAccountant || _scope.IsDeptManager;
            var costRows = new List<CostCenterRow>();
            string costPeriodLabel = "";
            if (canViewCost)
            {
                var latestPeriod = await _db.PayrollPeriods
                    .OrderByDescending(p => p.PeriodYear).ThenByDescending(p => p.PeriodMonth)
                    .FirstOrDefaultAsync();
                if (latestPeriod != null)
                {
                    costPeriodLabel = $"{latestPeriod.PeriodMonth:D2}/{latestPeriod.PeriodYear} ({latestPeriod.PayrollStatus})";
                    costRows = await BuildCostCenterRowsAsync(latestPeriod.PeriodMonth, latestPeriod.PeriodYear, departmentId, empIds);
                }
            }

            var months = Enumerable.Range(0, 6).Select(i => new DateTime(date.Year, date.Month, 1).AddMonths(-5 + i)).ToList();

            ViewBag.AsOfDate = date;
            ViewBag.DepartmentId = departmentId;
            ViewBag.Departments = await _db.Departments
                .Where(d => accessibleDeptIds.Contains(d.DepartmentId) && d.DepartmentStatus == "Active")
                .OrderBy(d => d.DepartmentName)
                .ToListAsync();
            ViewBag.Total = onBoard.Count;
            ViewBag.PresentToday = presentToday;
            ViewBag.OnLeaveToday = onLeaveToday;
            ViewBag.ByDept = byDept;
            ViewBag.ByStatus = byStatus;
            ViewBag.AgeBands = ageBands;
            ViewBag.SeniorityBands = seniorityBands;
            ViewBag.TurnoverRows = turnoverRows;
            ViewBag.QuotaRows = quotaRows;
            ViewBag.CostRows = costRows;
            ViewBag.CostPeriodLabel = costPeriodLabel;
            ViewBag.CanViewCost = canViewCost;
            ViewBag.MonthLabels = months.Select(m => $"{m.Month:D2}/{m.Year}").ToList();
            ViewBag.Hires = months.Select(m => employees.Count(e => e.HireDate.Year == m.Year && e.HireDate.Month == m.Month)).ToList();
            ViewBag.Leavers = months.Select(m => terminated.Values.Count(d => d.Year == m.Year && d.Month == m.Month)).ToList();
            return View();
        }

        [HasPermission(HrmsModules.Reports, "View")]
        public async Task<IActionResult> ExportCenter(int? month, int? year, int? departmentId, string? previewType)
        {
            int m = month ?? 11;
            int y = year ?? 2026;
            string preview = string.IsNullOrWhiteSpace(previewType) ? "costcenter" : previewType.Trim().ToLowerInvariant();

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.DepartmentId = departmentId;
            ViewBag.PreviewType = preview;
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").OrderBy(d => d.DepartmentName).ToListAsync();

            if (preview == "labor")
            {
                var q = _db.Employees.Include(e => e.Department).Include(e => e.Position).Include(e => e.LaborContracts).AsQueryable();
                if (departmentId.HasValue) q = q.Where(e => e.DepartmentId == departmentId.Value);
                var emps = await q.OrderBy(e => e.EmployeeCode).ToListAsync();
                ViewBag.LaborPreview = emps.Select(e =>
                {
                    var c = e.LaborContracts.Where(x => x.ContractType != "Appendix").OrderByDescending(x => x.StartDate).FirstOrDefault();
                    return new LaborPreviewRow
                    {
                        EmployeeCode = e.EmployeeCode,
                        FullName = e.FullName,
                        GenderText = e.Gender == "Male" ? "Nam" : "Nữ",
                        DateOfBirthText = e.DateOfBirth.ToString("dd/MM/yyyy"),
                        DepartmentName = e.Department?.DepartmentName ?? "",
                        PositionTitle = e.Position?.PositionTitle ?? "",
                        ContractType = c?.ContractType ?? "Chưa ký HĐ",
                        HireDateText = e.HireDate.ToString("dd/MM/yyyy"),
                        WorkStatus = e.WorkStatus
                    };
                }).ToList();
            }
            else if (preview == "bhxh")
            {
                var q = _db.InsuranceAdjustments
                    .Include(a => a.InsuranceProfile).ThenInclude(p => p!.Employee).ThenInclude(e => e!.Department)
                    .Where(a => a.PeriodMonth == m && a.PeriodYear == y);
                if (departmentId.HasValue)
                {
                    q = q.Where(a => a.InsuranceProfile != null && a.InsuranceProfile.Employee != null && a.InsuranceProfile.Employee.DepartmentId == departmentId.Value);
                }
                var list = await q.ToListAsync();
                ViewBag.BhxhPreview = list.Select(a => new BhxhPreviewRow
                {
                    FullName = a.InsuranceProfile?.Employee?.FullName ?? "",
                    SocialInsuranceNumber = a.InsuranceProfile?.SocialInsuranceNumber ?? "",
                    ChangeType = a.ChangeType,
                    InsuranceSalaryBase = a.InsuranceSalaryBase,
                    EmployerContribution = Math.Round(a.InsuranceSalaryBase * a.EmployerRate / 100m, 0),
                    EmployeeContribution = Math.Round(a.InsuranceSalaryBase * a.EmployeeRate / 100m, 0),
                    HospitalCode = a.InsuranceProfile?.HospitalCode ?? "",
                    Note = a.Note ?? ""
                }).ToList();
            }
            else
            {
                ViewBag.CostPreview = await BuildCostCenterRowsAsync(m, y, departmentId, null);
            }

            return View();
        }

        [HttpGet]
        [HasPermission(HrmsModules.Reports, "Export")]
        public async Task<IActionResult> ExportLaborUsage(int? departmentId = null)
        {
            var q = _db.Employees.Include(e => e.Department).Include(e => e.Position).Include(e => e.LaborContracts).AsQueryable();
            if (departmentId.HasValue) q = q.Where(e => e.DepartmentId == departmentId.Value);
            var emps = await q.OrderBy(e => e.EmployeeCode).ToListAsync();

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

        [HttpGet]
        [HasPermission(HrmsModules.Reports, "Export")]
        public async Task<IActionResult> ExportInsurance(int month = 11, int year = 2026, int? departmentId = null)
        {
            var q = _db.InsuranceAdjustments
                .Include(a => a.InsuranceProfile).ThenInclude(p => p!.Employee)
                .Where(a => a.PeriodMonth == month && a.PeriodYear == year);
            if (departmentId.HasValue)
            {
                q = q.Where(a => a.InsuranceProfile != null && a.InsuranceProfile.Employee != null && a.InsuranceProfile.Employee.DepartmentId == departmentId.Value);
            }
            var list = await q.ToListAsync();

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

        [HttpGet]
        [HasPermission(HrmsModules.Reports, "Export")]
        public async Task<IActionResult> ExportPayrollAllocation(int month = 11, int year = 2026, int? departmentId = null)
        {
            var rows = await BuildCostCenterRowsAsync(month, year, departmentId, null);

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("PhanBoQuyLuong");
            ws.Cell(1, 1).Value = $"BẢNG PHÂN BỔ QUỸ LƯƠNG THEO TRUNG TÂM CHI PHÍ - KỲ {month:D2}/{year}";
            ws.Cell(1, 1).Style.Font.Bold = true;
            string[] h = { "Mã Trung tâm CP", "Mã đơn vị", "Phòng ban", "Số NV", "Tổng Gross", "DN đóng BHXH (21,5%)", "NLĐ đóng BHXH (10,5%)", "Thuế TNCN", "Tổng Net chi trả" };
            for (int i = 0; i < h.Length; i++) { ws.Cell(3, i + 1).Value = h[i]; ws.Cell(3, i + 1).Style.Font.Bold = true; }
            int r = 4;
            foreach (var g in rows)
            {
                ws.Cell(r, 1).Value = g.CostCenterCode;
                ws.Cell(r, 2).Value = g.DepartmentCode;
                ws.Cell(r, 3).Value = g.DepartmentName;
                ws.Cell(r, 4).Value = g.EmployeeCount;
                ws.Cell(r, 5).Value = g.TotalGross;
                ws.Cell(r, 6).Value = g.EmployerInsurance;
                ws.Cell(r, 7).Value = g.EmployeeInsurance;
                ws.Cell(r, 8).Value = g.TotalPit;
                ws.Cell(r, 9).Value = g.TotalNet;
                r++;
            }
            ws.Columns().AdjustToContents();
            await _audit.LogAsync("REPORT_EXPORT_PAYROLL_ALLOC", "PayrollDetails", $"{month:D2}/{year}", null, $"{rows.Count} trung tâm chi phí");
            return Excel(wb, $"BaoCao_PhanBoQuyLuong_{month:D2}_{year}.xlsx");
        }

        private async Task<List<CostCenterRow>> BuildCostCenterRowsAsync(int month, int year, int? departmentId, HashSet<int>? scopedEmpIds)
        {
            var prm = _store.Read().Parameters;
            decimal ratio = prm.EmployeeInsuranceRate > 0 ? prm.EmployerInsuranceRate / prm.EmployeeInsuranceRate : (21.5m / 10.5m);

            var q = _db.PayrollDetails
                .Include(d => d.Employee).ThenInclude(e => e!.Department)
                .Where(d => d.PayrollPeriod!.PeriodMonth == month && d.PayrollPeriod.PeriodYear == year);

            if (departmentId.HasValue) q = q.Where(d => d.Employee != null && d.Employee.DepartmentId == departmentId.Value);
            if (scopedEmpIds != null) q = q.Where(d => scopedEmpIds.Contains(d.EmployeeId));

            var details = await q.ToListAsync();
            return details
                .GroupBy(d => new
                {
                    CostCenter = d.Employee?.Department?.CostCenterCode ?? "CC-GEN",
                    DeptCode = d.Employee?.Department?.DepartmentCode ?? "",
                    DeptName = d.Employee?.Department?.DepartmentName ?? "Khác"
                })
                .Select(g => new CostCenterRow
                {
                    CostCenterCode = g.Key.CostCenter,
                    DepartmentCode = g.Key.DeptCode,
                    DepartmentName = g.Key.DeptName,
                    EmployeeCount = g.Count(),
                    TotalGross = g.Sum(x => x.GrossSalary),
                    EmployerInsurance = g.Sum(x => Math.Round(x.InsuranceDeduction * ratio, 0, MidpointRounding.AwayFromZero)),
                    EmployeeInsurance = g.Sum(x => x.InsuranceDeduction),
                    TotalPit = g.Sum(x => x.PersonalIncomeTaxAmount),
                    TotalNet = g.Sum(x => x.NetSalary)
                })
                .OrderBy(r => r.CostCenterCode)
                .ToList();
        }

        private static int CalcYears(DateTime dob, DateTime asOf)
        {
            int age = asOf.Year - dob.Year;
            if (dob.Date > asOf.AddYears(-age)) age--;
            return age;
        }

        private FileContentResult Excel(XLWorkbook wb, string name)
        {
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name);
        }
    }
}
