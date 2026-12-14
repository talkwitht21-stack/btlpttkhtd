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
    /// Quản lý tài khoản người dùng (tìm kiếm, lọc theo phòng ban/vai trò/trạng thái, tạo mới, khóa/mở khóa, đặt lại mật khẩu).
    /// </summary>
    [HasPermission(HrmsModules.System, "View")]
    public class UserAccountsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly PermissionStampService _stamp;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public UserAccountsController(AppDbContext db, PermissionStampService stamp, AuditService audit, NotificationService notify)
        {
            _db = db;
            _stamp = stamp;
            _audit = audit;
            _notify = notify;
        }

        public async Task<IActionResult> Index(string? search, int? departmentId, int? roleId, string? status)
        {
            var query = _db.UserAccounts
                .Include(u => u.Employee).ThenInclude(e => e!.Department)
                .Include(u => u.UserRoles).ThenInclude(ur => ur.Role)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                string kw = search.Trim();
                query = query.Where(u =>
                    u.Username.Contains(kw) ||
                    (u.Employee != null && (u.Employee.FullName.Contains(kw) || u.Employee.EmployeeCode.Contains(kw))));
            }

            if (departmentId.HasValue)
            {
                query = query.Where(u => u.Employee != null && u.Employee.DepartmentId == departmentId.Value);
            }

            if (roleId.HasValue)
            {
                query = query.Where(u => u.UserRoles.Any(ur => ur.RoleId == roleId.Value));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(u => u.AccountStatus == status);
            }

            var accounts = await query.OrderBy(u => u.AccountId).ToListAsync();

            var usedEmpIds = await _db.UserAccounts.Where(a => a.EmployeeId.HasValue).Select(a => a.EmployeeId!.Value).ToListAsync();
            ViewBag.UnlinkedEmployees = await _db.Employees
                .Where(e => !usedEmpIds.Contains(e.EmployeeId) && e.WorkStatus != "Resigned")
                .OrderBy(e => e.EmployeeCode)
                .ToListAsync();
            ViewBag.Roles = await _db.Roles.OrderBy(r => r.RoleId).ToListAsync();
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").OrderBy(d => d.DepartmentName).ToListAsync();
            ViewBag.Search = search;
            ViewBag.DepartmentId = departmentId;
            ViewBag.RoleId = roleId;
            ViewBag.Status = status;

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

            await _notify.SendAsync(acc.Username, "Thông báo cấp mới tài khoản hệ thống HRMS", $"Tài khoản đăng nhập {acc.Username} đã được kích hoạt trên hệ thống Quản lý Nhân sự.");
            await _audit.LogAsync("USER_CREATE", "UserAccounts", acc.Username, null, $"Khởi tạo tài khoản liên kết EmployeeId={employeeId}");
            TempData["Success"] = $"Đã tạo tài khoản {acc.Username} và gửi thông báo kích hoạt thành công.";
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
            await _notify.SendAsync(acc.Username, "Cập nhật trạng thái tài khoản", $"Tài khoản {acc.Username} đã chuyển sang trạng thái: {acc.AccountStatus}.");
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

            await _notify.SendAsync(acc.Username, "Thông báo đặt lại mật khẩu đăng nhập", $"Quản trị viên đã đặt lại mật khẩu và mở khóa cho tài khoản {acc.Username}.");
            await _audit.LogAsync("ADMIN_RESET_PASSWORD", "UserAccounts", acc.Username, null, "Quản trị viên đặt lại mật khẩu");
            TempData["Success"] = $"Đã đặt lại mật khẩu cho {acc.Username} và gửi thông báo.";
            return RedirectToAction(nameof(Index));
        }
    }
}
