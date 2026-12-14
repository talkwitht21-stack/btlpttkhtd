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
    /// Quản lý tài khoản người dùng (tạo mới, khóa/mở khóa, đặt lại mật khẩu).
    /// </summary>
    [HasPermission(HrmsModules.System, "View")]
    public class UserAccountsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly PermissionStampService _stamp;
        private readonly AuditService _audit;

        public UserAccountsController(AppDbContext db, PermissionStampService stamp, AuditService audit)
        {
            _db = db;
            _stamp = stamp;
            _audit = audit;
        }

        public async Task<IActionResult> Index()
        {
            var accounts = await _db.UserAccounts
                .Include(u => u.Employee)
                .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
                .OrderBy(u => u.AccountId)
                .ToListAsync();

            var usedEmpIds = accounts.Where(a => a.EmployeeId.HasValue).Select(a => a.EmployeeId!.Value).ToHashSet();
            ViewBag.UnlinkedEmployees = await _db.Employees
                .Where(e => !usedEmpIds.Contains(e.EmployeeId) && e.WorkStatus != "Resigned")
                .ToListAsync();
            ViewBag.Roles = await _db.Roles.OrderBy(r => r.RoleId).ToListAsync();

            return View(accounts);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Create")]
        public async Task<IActionResult> Create(string username, string password, int? employeeId, int roleId)
        {
            string cleanUser = (username ?? "").Trim();
            if (string.IsNullOrWhiteSpace(cleanUser) || string.IsNullOrWhiteSpace(password) || password.Length < 6)
            {
                TempData["Error"] = "Tên đăng nhập không hợp lệ hoặc mật khẩu dưới 6 ký tự.";
                return RedirectToAction(nameof(Index));
            }

            if (await _db.UserAccounts.AnyAsync(u => u.Username == cleanUser))
            {
                TempData["Error"] = "Tên đăng nhập đã tồn tại trong hệ thống.";
                return RedirectToAction(nameof(Index));
            }

            var acc = new UserAccount
            {
                Username = cleanUser,
                PasswordHash = EncryptionService.HashPasswordSha256(password),
                EmployeeId = employeeId,
                AccountStatus = "Active"
            };
            _db.UserAccounts.Add(acc);
            await _db.SaveChangesAsync();

            _db.UserRoles.Add(new UserRole { AccountId = acc.AccountId, RoleId = roleId });
            await _db.SaveChangesAsync();

            await _audit.LogAsync("USER_CREATE", "UserAccounts", acc.Username, null, $"Khởi tạo tài khoản liên kết EmployeeId={employeeId}");
            TempData["Success"] = $"Đã tạo tài khoản {acc.Username} thành công.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> ToggleStatus(int accountId)
        {
            var acc = await _db.UserAccounts.FindAsync(accountId);
            if (acc == null) return RedirectToAction(nameof(Index));

            if (acc.Username == "admin")
            {
                TempData["Error"] = "Không thể khóa tài khoản Quản trị viên gốc của hệ thống.";
                return RedirectToAction(nameof(Index));
            }

            string oldStatus = acc.AccountStatus;
            acc.AccountStatus = acc.AccountStatus == "Active" ? "Locked" : "Active";
            acc.FailedAttempts = 0;
            await _db.SaveChangesAsync();

            _stamp.BumpStamp();
            await _audit.LogAsync("USER_TOGGLE_STATUS", "UserAccounts", acc.Username, oldStatus, acc.AccountStatus);
            TempData["Success"] = $"Đã chuyển trạng thái tài khoản {acc.Username} sang {acc.AccountStatus}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> ResetPassword(int accountId, string newPassword)
        {
            if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                TempData["Error"] = "Mật khẩu mới phải từ 6 ký tự trở lên.";
                return RedirectToAction(nameof(Index));
            }

            var acc = await _db.UserAccounts.FindAsync(accountId);
            if (acc == null) return RedirectToAction(nameof(Index));

            acc.PasswordHash = EncryptionService.HashPasswordSha256(newPassword);
            acc.FailedAttempts = 0;
            if (acc.AccountStatus == "Locked") acc.AccountStatus = "Active";
            await _db.SaveChangesAsync();

            await _audit.LogAsync("ADMIN_RESET_PASSWORD", "UserAccounts", acc.Username, null, "Quản trị viên đặt lại mật khẩu");
            TempData["Success"] = $"Đã đặt lại mật khẩu cho {acc.Username}.";
            return RedirectToAction(nameof(Index));
        }
    }
}
