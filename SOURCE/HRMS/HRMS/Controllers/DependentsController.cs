using HRMS.Data;
using HRMS.Models;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Quản lý thông tin người phụ thuộc giảm trừ gia cảnh thuế TNCN (6.200.000 VND/tháng):
    /// Nhân viên tự khai báo đính kèm giấy khai sinh/chứng từ -> Nhân sự/C&B thẩm định phê duyệt hoặc từ chối có lý do.
    /// </summary>
    [Authorize]
    public class DependentsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public DependentsController(AppDbContext db, ScopeService scope, AuditService audit, NotificationService notify, IWebHostEnvironment env)
        {
            _db = db;
            _scope = scope;
            _audit = audit;
            _notify = notify;
            _env = env;
        }

        [HttpGet]
        [HasPermission(HrmsModules.Profile, "View")]
        public async Task<IActionResult> Index(string? status)
        {
            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.Where(e => e.WorkStatus != "Resigned"));
            var allowedEmpIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();

            var query = _db.Dependents
                .Include(d => d.Employee)
                .Where(d => allowedEmpIds.Contains(d.EmployeeId))
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(d => d.ApprovalStatus == status);
            }

            var list = await query.OrderByDescending(d => d.DependentId).ToListAsync();

            ViewBag.Status = status;
            ViewBag.Employees = await empQuery.OrderBy(e => e.FullName).ToListAsync();
            ViewBag.CanApprove = _scope.IsHrRole || _scope.IsCbRole;
            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Dependent model, IFormFile? documentFile, string? returnToEss = null)
        {
            if (!_scope.IsHrRole && !_scope.IsCbRole && _scope.CurrentEmployeeId.HasValue)
            {
                model.EmployeeId = _scope.CurrentEmployeeId.Value;
            }

            if (string.IsNullOrWhiteSpace(model.FullName) || string.IsNullOrWhiteSpace(model.NationalIdNumber))
            {
                TempData["Error"] = "Vui lòng nhập đầy đủ họ tên và mã định danh người phụ thuộc.";
                return RedirectAfterAction(returnToEss);
            }

            if (await _db.Dependents.AnyAsync(d => d.NationalIdNumber == model.NationalIdNumber.Trim()))
            {
                TempData["Error"] = "Mã định danh người phụ thuộc đã được đăng ký giảm trừ trước đó.";
                return RedirectAfterAction(returnToEss);
            }

            if (documentFile != null && documentFile.Length > 0)
            {
                string ext = Path.GetExtension(documentFile.FileName).ToLowerInvariant();
                string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png" };
                if (documentFile.Length > 5 * 1024 * 1024 || !allowed.Contains(ext))
                {
                    TempData["Error"] = "Chứng từ người phụ thuộc phải là tệp PDF/JPG/PNG tối đa 5 MB.";
                    return RedirectAfterAction(returnToEss);
                }

                string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "dependents");
                Directory.CreateDirectory(dir);
                string fname = $"{Guid.NewGuid():N}{ext}";
                using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                await documentFile.CopyToAsync(stream);
                model.DocumentPath = $"/uploads/dependents/{fname}";
            }

            bool autoApproved = _scope.IsHrRole || _scope.IsCbRole;
            model.NationalIdNumber = model.NationalIdNumber.Trim();
            model.IsApproved = autoApproved;
            model.ApprovalStatus = autoApproved ? "Approved" : "Pending";

            _db.Dependents.Add(model);
            await _db.SaveChangesAsync();

            if (!autoApproved)
            {
                await _notify.SendAsync("nhansu", $"Yêu cầu thẩm định Người phụ thuộc mới: {model.FullName}", $"Nhân sự mã #{model.EmployeeId} vừa gửi hồ sơ giảm trừ gia cảnh chờ duyệt.");
            }

            await _audit.LogAsync("DEPENDENT_CREATE", "Dependents", model.NationalIdNumber, null, $"Thêm NPT {model.FullName} (Status={model.ApprovalStatus})");
            TempData["Success"] = autoApproved
                ? "Đã thêm và kích hoạt giảm trừ người phụ thuộc."
                : "Đã gửi khai báo người phụ thuộc kèm chứng từ, chờ bộ phận Nhân sự/C&B thẩm định.";
            return RedirectAfterAction(returnToEss);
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
                dep.ApprovalStatus = dep.IsApproved ? "Approved" : "Pending";
                dep.RejectReason = null;
                await _db.SaveChangesAsync();
                await _audit.LogAsync("DEPENDENT_APPROVE", "Dependents", dep.NationalIdNumber, null, $"IsApproved={dep.IsApproved}");
                TempData["Success"] = "Đã cập nhật trạng thái duyệt giảm trừ gia cảnh.";
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> Reject(int id, string? rejectReason)
        {
            var dep = await _db.Dependents.FindAsync(id);
            if (dep != null)
            {
                dep.IsApproved = false;
                dep.ApprovalStatus = "Rejected";
                dep.RejectReason = string.IsNullOrWhiteSpace(rejectReason) ? "Thiếu chứng từ chứng minh quan hệ phụ thuộc" : rejectReason.Trim();
                await _db.SaveChangesAsync();
                await _audit.LogAsync("DEPENDENT_REJECT", "Dependents", dep.NationalIdNumber, null, dep.RejectReason);
                TempData["Warning"] = $"Đã từ chối hồ sơ người phụ thuộc {dep.FullName}.";
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> UpdateEffectiveTo(int id, DateTime? effectiveTo)
        {
            var dep = await _db.Dependents.FindAsync(id);
            if (dep != null)
            {
                dep.EffectiveTo = effectiveTo;
                await _db.SaveChangesAsync();
                await _audit.LogAsync("DEPENDENT_END_DATE", "Dependents", dep.NationalIdNumber, null, $"EffectiveTo={effectiveTo:yyyy-MM-dd}");
                TempData["Success"] = "Đã cập nhật thời hạn kết thúc giảm trừ gia cảnh.";
            }
            return RedirectToAction(nameof(Index));
        }

        private IActionResult RedirectAfterAction(string? returnToEss)
        {
            if (!string.IsNullOrEmpty(returnToEss))
            {
                return RedirectToAction("MyProfile", "SelfService");
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
