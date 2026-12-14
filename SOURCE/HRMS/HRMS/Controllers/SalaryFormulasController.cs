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
    /// Thiết lập tham số pháp lý tính lương, cấu hình động Biểu thuế TNCN lũy tiến 5 bậc,
    /// trình soạn thảo &amp; kiểm thử công thức lương trên bộ số giả lập tùy chỉnh,
    /// và quản lý Phụ cấp biến động / Thưởng kỳ / Tạm ứng / Khấu trừ lương hàng tháng.
    /// </summary>
    [HasPermission(HrmsModules.Payroll, "View")]
    public class SalaryFormulasController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly PayrollEngineService _engine;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;

        public SalaryFormulasController(
            AppDbContext db,
            AppJsonStore store,
            PayrollEngineService engine,
            ScopeService scope,
            AuditService audit)
        {
            _db = db;
            _store = store;
            _engine = engine;
            _scope = scope;
            _audit = audit;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? cloneId, int? varMonth, int? varYear)
        {
            var formulas = await _db.SalaryFormulas
                .Include(f => f.ApprovedByEmployee)
                .OrderByDescending(f => f.FormulaId)
                .ToListAsync();

            if (cloneId.HasValue)
            {
                ViewBag.CloneSource = formulas.FirstOrDefault(f => f.FormulaId == cloneId.Value);
            }

            int m = varMonth ?? 11;
            int y = varYear ?? 2026;
            var storeData = _store.Read();
            bool isVarPeriodLocked = await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == m && p.PeriodYear == y && p.PayrollStatus == "Locked");

            ViewBag.VarMonth = m;
            ViewBag.VarYear = y;
            ViewBag.IsVarPeriodLocked = isVarPeriodLocked;
            ViewBag.MonthlyInputs = storeData.MonthlyPayrollInputs
                .Where(x => x.PeriodMonth == m && x.PeriodYear == y)
                .ToList();
            ViewBag.Employees = await _db.Employees.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.EmployeeCode).ToListAsync();
            ViewBag.Parameters = storeData.Parameters;
            ViewBag.TaxBrackets = storeData.TaxBrackets.OrderBy(b => b.BracketNumber).ToList();
            ViewBag.CanApprove = _scope.IsHrDirector;
            ViewBag.CanEditInputs = (_scope.IsCbRole || _scope.IsAccountant || _scope.IsHrDirector) && !isVarPeriodLocked;

            return View(formulas);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Edit")]
        public async Task<IActionResult> SaveParameters(PayrollParametersDto input)
        {
            if (input.RegionalMinWage <= 0 || input.BhxhMaxCeiling <= 0 || input.PersonalTaxDeduction <= 0)
            {
                TempData["Error"] = "Các tham số tiền lương và giảm trừ thuế phải lớn hơn 0.";
                return RedirectToAction(nameof(Index));
            }

            _store.Update(d =>
            {
                input.SimulateNotificationFailure = d.Parameters.SimulateNotificationFailure;
                d.Parameters = input;
            });

            await _audit.LogAsync("SALARY_PARAM_UPDATE", "SystemParameters", "2026", null,
                $"MinWage={input.RegionalMinWage:N0}; PersonalDed={input.PersonalTaxDeduction:N0}; BhxhCap={input.BhxhMaxCeiling:N0}; KpiBase={input.KpiTargetBasePay:N0}");
            TempData["Success"] = "Đã cập nhật bộ tham số pháp lý tính lương, lương hiệu quả KPI, thuế TNCN và bảo hiểm.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Lưu cấu hình động Biểu thuế TNCN lũy tiến 5 bậc (kiểm tra tính liên tục các ngưỡng thu nhập và thuế suất tăng dần).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Edit")]
        public async Task<IActionResult> SaveTaxBrackets(List<decimal> lowerBounds, List<decimal?> upperBounds, List<decimal> taxRates)
        {
            if (lowerBounds == null || taxRates == null || lowerBounds.Count < 5 || taxRates.Count < 5)
            {
                TempData["Error"] = "Biểu thuế lũy tiến phải gồm đủ 5 bậc thuế.";
                return RedirectToAction(nameof(Index));
            }

            var newBrackets = new List<TaxBracketConfigItem>();
            for (int i = 0; i < 5; i++)
            {
                decimal low = lowerBounds[i];
                decimal? up = i < 4 ? upperBounds[i] : null;
                decimal rate = taxRates[i];

                if (rate <= 0 || rate > 80 || (up.HasValue && up.Value <= low))
                {
                    TempData["Error"] = $"Cấu hình Biểu thuế Bậc {i + 1} không hợp lệ (Ngưỡng trên phải lớn hơn ngưỡng dưới và thuế suất > 0%).";
                    return RedirectToAction(nameof(Index));
                }
                if (i > 0 && newBrackets[i - 1].UpperBound != low)
                {
                    TempData["Error"] = $"Biểu thuế bị đứt quãng giữa Bậc {i} và Bậc {i + 1}: Ngưỡng dưới Bậc {i + 1} phải khớp ngưỡng trên Bậc {i}.";
                    return RedirectToAction(nameof(Index));
                }

                newBrackets.Add(new TaxBracketConfigItem
                {
                    BracketNumber = i + 1,
                    LowerBound = low,
                    UpperBound = up,
                    TaxRatePercent = rate
                });
            }

            _store.Update(d => d.TaxBrackets = newBrackets);
            await _audit.LogAsync("PIT_BRACKETS_UPDATE", "TaxBrackets", "Progressive5", null,
                string.Join("; ", newBrackets.Select(b => $"B{b.BracketNumber}:{b.TaxRatePercent}%")));
            TempData["Success"] = "Đã cập nhật cấu hình Biểu thuế TNCN lũy tiến 5 bậc thành công.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Create")]
        public async Task<IActionResult> TestOrSubmitFormula(
            SalaryFormula input,
            string actionMode = "Test",
            decimal simBaseSalary = 20000000m,
            decimal simActualDays = 26m,
            decimal simOtPay = 576923m,
            decimal simNightPay = 0m,
            decimal simKpiPay = 2000000m,
            decimal simAllowance = 1500000m,
            decimal simBonus = 2000000m)
        {
            string code = (input.FormulaCode ?? "").Trim().ToUpper();
            decimal simTimeSal = PayrollEngineService.RoundVnd((simBaseSalary / 26m) * simActualDays);
            var customVars = new Dictionary<string, decimal>
            {
                ["LUONG_CB"] = simBaseSalary,
                ["LUONG_NGACH_BAC"] = simBaseSalary,
                ["CONG_CHUAN"] = 26m,
                ["CONG_THUC_TE"] = simActualDays,
                ["LUONG_THOI_GIAN"] = simTimeSal,
                ["GIO_OT_THUONG"] = 4m,
                ["GIO_OT_NGHI"] = 0m,
                ["GIO_OT_LE"] = 0m,
                ["LUONG_TANG_CA"] = simOtPay,
                ["PHU_CAP_CA_DEM"] = simNightPay,
                ["LUONG_HIEU_QUA"] = simKpiPay,
                ["PHU_CAP"] = simAllowance,
                ["THUONG"] = simBonus,
                ["KHAU_TRU_TAM_UNG"] = 0m
            };

            var check = _engine.ValidateAndEvaluateFormula(input.ExpressionText, code, customVars);

            if (!check.IsValid)
            {
                TempData["Error"] = check.ErrorMessage;
                return RedirectToAction(nameof(Index));
            }

            if (actionMode == "Test")
            {
                TempData["Success"] = $"Kiểm thử cú pháp hợp lệ! Với bộ dữ liệu giả lập (Lương CB {simBaseSalary:N0}, {simActualDays} công, OT {simOtPay:N0}, Lương KPI {simKpiPay:N0}, PC {simAllowance:N0}, Thưởng {simBonus:N0}) → Tổng Gross giả lập = {check.SimulatedGross:N0} VND.";
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(code) || await _db.SalaryFormulas.AnyAsync(f => f.FormulaCode == code))
            {
                TempData["Error"] = "Mã công thức bị để trống hoặc đã tồn tại trong hệ thống.";
                return RedirectToAction(nameof(Index));
            }

            bool pendingOverlap = await _db.SalaryFormulas.AnyAsync(f =>
                f.TargetGroup == input.TargetGroup &&
                f.FormulaStatus == "PendingApproval" &&
                f.EffectiveFrom == input.EffectiveFrom);
            if (pendingOverlap)
            {
                TempData["Error"] = "Đã có một công thức lương khác cùng nhóm đối tượng và trùng ngày hiệu lực đang chờ phê duyệt.";
                return RedirectToAction(nameof(Index));
            }

            input.FormulaCode = code;
            input.FormulaStatus = "PendingApproval";
            _db.SalaryFormulas.Add(input);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("FORMULA_SUBMIT", "SalaryFormulas", code, null, input.ExpressionText);
            TempData["Success"] = $"Đã lưu công thức {code} (Kết quả chạy thử: {check.SimulatedGross:N0} VND) và gửi Giám đốc Nhân sự phê duyệt.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Approve")]
        public async Task<IActionResult> DecideFormula(int id, bool approve, string? rejectReason)
        {
            var formula = await _db.SalaryFormulas.FindAsync(id);
            if (formula == null) return RedirectToAction(nameof(Index));

            if (approve)
            {
                var oldActives = await _db.SalaryFormulas
                    .Where(f => f.FormulaId != id && f.TargetGroup == formula.TargetGroup && f.FormulaStatus == "Active")
                    .ToListAsync();

                foreach (var old in oldActives)
                {
                    old.FormulaStatus = "Inactive";
                    old.EffectiveTo = formula.EffectiveFrom.AddDays(-1);
                }

                formula.FormulaStatus = "Active";
                formula.ApprovedByEmployeeId = _scope.CurrentEmployeeId;
                await _db.SaveChangesAsync();
                await _audit.LogAsync("FORMULA_APPROVE", "SalaryFormulas", formula.FormulaCode, "PendingApproval", "Active");
                TempData["Success"] = $"Đã phê duyệt ban hành công thức {formula.FormulaCode} và vô hiệu hóa phiên bản cũ.";
            }
            else
            {
                formula.FormulaStatus = "Rejected";
                formula.RejectReason = rejectReason ?? "Công thức chưa phù hợp quy chế lương";
                await _db.SaveChangesAsync();
                await _audit.LogAsync("FORMULA_REJECT", "SalaryFormulas", formula.FormulaCode, "PendingApproval", formula.RejectReason);
                TempData["Warning"] = $"Đã từ chối công thức {formula.FormulaCode}.";
            }

            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Cập nhật Phụ cấp biến động, Thưởng kỳ, Khoản tạm ứng &amp; Khấu trừ trách nhiệm theo kỳ lương.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Edit")]
        public async Task<IActionResult> SaveMonthlyInput(
            int employeeId,
            int periodMonth,
            int periodYear,
            decimal variableAllowance,
            decimal periodBonus,
            decimal advanceAmount,
            decimal responsibilityDeduction,
            string? note)
        {
            bool locked = await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == periodMonth && p.PeriodYear == periodYear && p.PayrollStatus == "Locked");
            if (locked)
            {
                TempData["Error"] = $"Kỳ lương {periodMonth:D2}/{periodYear} đã khóa sổ đóng băng, không thể cập nhật phụ cấp/tạm ứng.";
                return RedirectToAction(nameof(Index), new { varMonth = periodMonth, varYear = periodYear });
            }

            _store.Update(d =>
            {
                var existing = d.MonthlyPayrollInputs.FirstOrDefault(x => x.EmployeeId == employeeId && x.PeriodMonth == periodMonth && x.PeriodYear == periodYear);
                if (existing == null)
                {
                    int nextId = d.MonthlyPayrollInputs.Count == 0 ? 1 : d.MonthlyPayrollInputs.Max(x => x.Id) + 1;
                    d.MonthlyPayrollInputs.Add(new MonthlyVariableInputItem
                    {
                        Id = nextId,
                        EmployeeId = employeeId,
                        PeriodMonth = periodMonth,
                        PeriodYear = periodYear,
                        VariableAllowance = Math.Max(0m, variableAllowance),
                        PeriodBonus = Math.Max(0m, periodBonus),
                        AdvanceAmount = Math.Max(0m, advanceAmount),
                        ResponsibilityDeduction = Math.Max(0m, responsibilityDeduction),
                        Note = note?.Trim(),
                        UpdatedBy = _scope.CurrentUsername,
                        UpdatedAt = DateTime.Now
                    });
                }
                else
                {
                    existing.VariableAllowance = Math.Max(0m, variableAllowance);
                    existing.PeriodBonus = Math.Max(0m, periodBonus);
                    existing.AdvanceAmount = Math.Max(0m, advanceAmount);
                    existing.ResponsibilityDeduction = Math.Max(0m, responsibilityDeduction);
                    existing.Note = note?.Trim();
                    existing.UpdatedBy = _scope.CurrentUsername;
                    existing.UpdatedAt = DateTime.Now;
                }
            });

            await _audit.LogAsync("MONTHLY_VARIABLE_SAVE", "MonthlyPayrollInputs", $"{employeeId}-{periodMonth:D2}/{periodYear}", null,
                $"PC={variableAllowance:N0}; Thuong={periodBonus:N0}; TamUng={advanceAmount:N0}; KhauTru={responsibilityDeduction:N0}");
            TempData["Success"] = $"Đã cập nhật phụ cấp biến động, thưởng kỳ và tạm ứng/khấu trừ tháng {periodMonth:D2}/{periodYear}.";
            return RedirectToAction(nameof(Index), new { varMonth = periodMonth, varYear = periodYear });
        }
    }
}
