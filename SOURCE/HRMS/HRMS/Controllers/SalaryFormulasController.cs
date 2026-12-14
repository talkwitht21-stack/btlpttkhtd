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
    /// Thiết lập bộ tham số tính lương pháp lý và cấu hình công thức tính lương động theo phiên bản hiệu lực.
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
        public async Task<IActionResult> Index(int? cloneId)
        {
            var formulas = await _db.SalaryFormulas
                .Include(f => f.ApprovedByEmployee)
                .OrderByDescending(f => f.FormulaId)
                .ToListAsync();

            if (cloneId.HasValue)
            {
                ViewBag.CloneSource = formulas.FirstOrDefault(f => f.FormulaId == cloneId.Value);
            }

            ViewBag.Parameters = _store.Read().Parameters;
            ViewBag.CanApprove = _scope.IsHrDirector;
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
                $"MinWage={input.RegionalMinWage:N0}; PersonalDed={input.PersonalTaxDeduction:N0}; BhxhCap={input.BhxhMaxCeiling:N0}");
            TempData["Success"] = "Đã cập nhật bộ tham số pháp lý tính lương, thuế TNCN và bảo hiểm.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Create")]
        public async Task<IActionResult> TestOrSubmitFormula(SalaryFormula input, string actionMode = "Test")
        {
            string code = (input.FormulaCode ?? "").Trim().ToUpper();
            var check = _engine.ValidateAndEvaluateFormula(input.ExpressionText, code);

            if (!check.IsValid)
            {
                TempData["Error"] = check.ErrorMessage;
                return RedirectToAction(nameof(Index));
            }

            if (actionMode == "Test")
            {
                TempData["Success"] = $"Kiểm thử công thức hợp lệ! Với bộ dữ liệu giả lập chuẩn (Lương CB 20tr, 26 công, 4h OT, PC 1.5tr, Thưởng 2tr) → Tổng thu nhập Gross = {check.SimulatedGross:N0} VND.";
                return RedirectToAction(nameof(Index));
            }

            // Kiểm tra trùng mã công thức
            if (string.IsNullOrWhiteSpace(code) || await _db.SalaryFormulas.AnyAsync(f => f.FormulaCode == code))
            {
                TempData["Error"] = "Mã công thức bị để trống hoặc đã tồn tại trong hệ thống.";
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
                // Vô hiệu hóa phiên bản cũ cùng nhóm đối tượng áp dụng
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
    }
}
