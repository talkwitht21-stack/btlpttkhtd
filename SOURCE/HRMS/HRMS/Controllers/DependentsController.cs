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
    /// Quản lý thông tin người phụ thuộc giảm trừ gia cảnh thuế TNCN (6.200.000 VND/tháng).
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class DependentsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;

        public DependentsController(AppDbContext db, ScopeService scope, AuditService audit)
        {
            _db = db;
            _scope = scope;
            _audit = audit;
        }

        public async Task<IActionResult> Index()
        {
            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.Where(e => e.WorkStatus != "Resigned"));
            var allowedEmpIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();

            var list = await _db.Dependents
                .Include(d => d.Employee)
                .Where(d => allowedEmpIds.Contains(d.EmployeeId))
                .OrderByDescending(d => d.DependentId)
                .ToListAsync();

            ViewBag.Employees = await empQuery.OrderBy(e => e.FullName).ToListAsync();
            ViewBag.CanApprove = _scope.IsHrRole || _scope.IsCbRole;
            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Dependent model)
        {
            if (string.IsNullOrWhiteSpace(model.FullName) || string.IsNullOrWhiteSpace(model.NationalIdNumber))
            {
                TempData["Error"] = "Vui lòng nhập đầy đủ họ tên và mã định danh người phụ thuộc.";
                return RedirectToAction(nameof(Index));
            }

            if (await _db.Dependents.AnyAsync(d => d.NationalIdNumber == model.NationalIdNumber.Trim()))
            {
                TempData["Error"] = "Mã định danh người phụ thuộc đã được đăng ký giảm trừ trước đó.";
                return RedirectToAction(nameof(Index));
            }

            model.NationalIdNumber = model.NationalIdNumber.Trim();
            model.IsApproved = _scope.IsHrRole || _scope.IsCbRole;
            _db.Dependents.Add(model);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("DEPENDENT_CREATE", "Dependents", model.NationalIdNumber, null, $"Thêm NPT {model.FullName} cho EmployeeId={model.EmployeeId}");
            TempData["Success"] = "Đã ghi nhận hồ sơ người phụ thuộc.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> ToggleApprove(int id)
        {
            var dep = await _db.Dependents.FindAsync(id);
            if (dep != null)
            {
                dep.IsApproved = !dep.IsApproved;
                await _db.SaveChangesAsync();
                await _audit.LogAsync("DEPENDENT_APPROVE", "Dependents", dep.NationalIdNumber, null, $"IsApproved={dep.IsApproved}");
                TempData["Success"] = "Đã cập nhật trạng thái duyệt giảm trừ gia cảnh.";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
