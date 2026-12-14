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
    /// Phân quyền truy cập hệ thống theo vai trò và phạm vi dữ liệu (tạo/sửa/xóa/nhân bản vai trò và gán cho tài khoản).
    /// </summary>
    [HasPermission(HrmsModules.System, "View")]
    public class RolesController : Controller
    {
        private readonly AppDbContext _db;
        private readonly PermissionStampService _stamp;
        private readonly AuditService _audit;

        public RolesController(AppDbContext db, PermissionStampService stamp, AuditService audit)
        {
            _db = db;
            _stamp = stamp;
            _audit = audit;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? roleId, int? cloneFromId, string tab = "matrix", string? userSearch = null, int? filterDeptId = null, int? filterRoleId = null)
        {
            var roles = await _db.Roles
                .Include(r => r.RolePermissions)
                .Include(r => r.UserRoles)
                .OrderBy(r => r.RoleId)
                .ToListAsync();

            var allPermissions = await _db.Permissions.ToListAsync();

            Role editRole;
            HashSet<int> selectedPermIds;

            if (cloneFromId.HasValue)
            {
                var src = roles.FirstOrDefault(r => r.RoleId == cloneFromId.Value);
                editRole = new Role
                {
                    RoleId = 0,
                    RoleName = src != null ? $"{src.RoleName} (Bản sao)" : "",
                    DataScope = src?.DataScope ?? "Self",
                    Description = src?.Description
                };
                selectedPermIds = src?.RolePermissions.Select(rp => rp.PermissionId).ToHashSet() ?? new();
                ViewBag.IsClone = true;
            }
            else if (roleId.HasValue && roleId.Value == 0)
            {
                editRole = new Role { RoleId = 0, DataScope = "Self" };
                selectedPermIds = new HashSet<int>();
            }
            else
            {
                var current = roleId.HasValue
                    ? roles.FirstOrDefault(r => r.RoleId == roleId.Value)
                    : roles.FirstOrDefault();
                editRole = current ?? new Role { RoleId = 0, DataScope = "Self" };
                selectedPermIds = current?.RolePermissions.Select(rp => rp.PermissionId).ToHashSet() ?? new();
            }

            var accountsQuery = _db.UserAccounts
                .Include(u => u.Employee).ThenInclude(e => e!.Department)
                .Include(u => u.UserRoles)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(userSearch))
            {
                string kw = userSearch.Trim();
                accountsQuery = accountsQuery.Where(u =>
                    u.Username.Contains(kw) ||
                    (u.Employee != null && u.Employee.FullName.Contains(kw)));
            }

            if (filterDeptId.HasValue)
            {
                accountsQuery = accountsQuery.Where(u => u.Employee != null && u.Employee.DepartmentId == filterDeptId.Value);
            }

            if (filterRoleId.HasValue)
            {
                accountsQuery = accountsQuery.Where(u => u.UserRoles.Any(ur => ur.RoleId == filterRoleId.Value));
            }

            ViewBag.Roles = roles;
            ViewBag.AllPermissions = allPermissions;
            ViewBag.SelectedPermIds = selectedPermIds;
            ViewBag.ActiveTab = tab;
            ViewBag.UserSearch = userSearch;
            ViewBag.FilterDeptId = filterDeptId;
            ViewBag.FilterRoleId = filterRoleId;
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").OrderBy(d => d.DepartmentName).ToListAsync();
            ViewBag.Accounts = await accountsQuery.OrderBy(u => u.AccountId).ToListAsync();

            return View(editRole);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> SaveRole(int roleId, string? roleName, string dataScope, string? description, List<int>? permissionIds)
        {
            permissionIds ??= new List<int>();
            string cleanName = (roleName ?? "").Trim();

            bool isDuplicate = await _db.Roles.AnyAsync(r => r.RoleId != roleId && r.RoleName == cleanName);
            if (string.IsNullOrWhiteSpace(cleanName) || isDuplicate)
            {
                TempData["Error"] = "Tên vai trò không hợp lệ hoặc đã tồn tại trong hệ thống.";
                return RedirectToAction(nameof(Index), new { roleId });
            }

            if (permissionIds.Count == 0)
            {
                TempData["Error"] = "Vui lòng chọn ít nhất một quyền chức năng cho vai trò này.";
                return RedirectToAction(nameof(Index), new { roleId });
            }

            if (dataScope != "Company" && dataScope != "Department" && dataScope != "Self")
            {
                dataScope = "Self";
            }

            var sysAdminPermIds = await _db.Permissions
                .Where(p => p.ModuleCode == HrmsModules.System &&
                            (p.ActionType == "View" || p.ActionType == "Create" || p.ActionType == "Edit" || p.ActionType == "Delete"))
                .Select(p => p.PermissionId)
                .ToListAsync();

            if (roleId > 0)
            {
                bool targetWasFullAdmin = await _db.RolePermissions
                    .Where(rp => rp.RoleId == roleId && sysAdminPermIds.Contains(rp.PermissionId))
                    .CountAsync() >= sysAdminPermIds.Count;
                bool losesSysAdminPerm = sysAdminPermIds.Any(reqId => !permissionIds.Contains(reqId));
                if (targetWasFullAdmin && losesSysAdminPerm)
                {
                    int otherActiveAdminCount = await CountActiveSystemAdminsExcludingRoleAsync(roleId);
                    if (otherActiveAdminCount == 0)
                    {
                        TempData["Error"] = "Không thể thu hồi quyền quản trị của tài khoản Quản trị viên hệ thống duy nhất.";
                        return RedirectToAction(nameof(Index), new { roleId });
                    }
                }
            }

            using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                Role role;
                string oldSnapshot;

                if (roleId == 0)
                {
                    oldSnapshot = "(Tạo mới vai trò)";
                    role = new Role
                    {
                        RoleName = cleanName,
                        DataScope = dataScope,
                        Description = description?.Trim()
                    };
                    _db.Roles.Add(role);
                    await _db.SaveChangesAsync();
                }
                else
                {
                    role = await _db.Roles
                        .Include(r => r.RolePermissions)
                            .ThenInclude(rp => rp.Permission)
                        .FirstAsync(r => r.RoleId == roleId);

                    var oldPerms = role.RolePermissions
                        .Where(rp => rp.Permission != null)
                        .Select(rp => $"{rp.Permission!.ModuleCode}.{rp.Permission.ActionType}");
                    oldSnapshot = $"Name={role.RoleName}; Scope={role.DataScope}; Perms=[{string.Join(",", oldPerms)}]";

                    role.RoleName = cleanName;
                    role.DataScope = dataScope;
                    role.Description = description?.Trim();

                    _db.RolePermissions.RemoveRange(role.RolePermissions);
                    await _db.SaveChangesAsync();
                }

                foreach (int pid in permissionIds.Distinct())
                {
                    _db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = pid });
                }
                await _db.SaveChangesAsync();

                var newPerms = await _db.Permissions
                    .Where(p => permissionIds.Contains(p.PermissionId))
                    .Select(p => $"{p.ModuleCode}.{p.ActionType}")
                    .ToListAsync();
                string newSnapshot = $"Name={role.RoleName}; Scope={role.DataScope}; Perms=[{string.Join(",", newPerms)}]";

                await _audit.LogAsync("ROLE_UPDATE_PERMISSIONS", "Roles", role.RoleId.ToString(), oldSnapshot, newSnapshot);
                await tx.CommitAsync();

                _stamp.BumpStamp();

                TempData["Success"] = "Cập nhật phân quyền thành công.";
                return RedirectToAction(nameof(Index), new { roleId = role.RoleId });
            }
            catch
            {
                await tx.RollbackAsync();
                TempData["Error"] = "Lưu phân quyền thất bại do lỗi hệ thống, vui lòng thử lại.";
                return RedirectToAction(nameof(Index), new { roleId });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Delete")]
        public async Task<IActionResult> DeleteRole(int roleId)
        {
            var role = await _db.Roles.Include(r => r.UserRoles).FirstOrDefaultAsync(r => r.RoleId == roleId);
            if (role == null) return RedirectToAction(nameof(Index));

            if (role.UserRoles.Count > 0 || role.RoleId <= 8)
            {
                TempData["Error"] = "Không thể xóa vai trò mặc định của hệ thống hoặc vai trò đang có người dùng được gán.";
                return RedirectToAction(nameof(Index), new { roleId });
            }

            string deletedName = role.RoleName;
            _db.Roles.Remove(role);
            await _db.SaveChangesAsync();
            _stamp.BumpStamp();

            await _audit.LogAsync("ROLE_DELETE", "Roles", roleId.ToString(), deletedName, null);
            TempData["Success"] = $"Đã xóa vai trò '{deletedName}'.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> AssignUserRoles(int accountId, List<int>? roleIds)
        {
            roleIds ??= new List<int>();
            if (roleIds.Count == 0)
            {
                TempData["Error"] = "Tài khoản phải được gán ít nhất 1 vai trò.";
                return RedirectToAction(nameof(Index), new { tab = "users" });
            }

            var account = await _db.UserAccounts
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.AccountId == accountId);

            if (account == null)
            {
                TempData["Error"] = "Không tìm thấy tài khoản người dùng.";
                return RedirectToAction(nameof(Index), new { tab = "users" });
            }

            var fullAdminRoleIds = await GetFullSystemAdminRoleIdsAsync();
            bool accountWasFullAdmin = account.UserRoles.Any(ur => fullAdminRoleIds.Contains(ur.RoleId));
            bool targetWillHaveSysAdmin = roleIds.Any(rid => fullAdminRoleIds.Contains(rid));

            if (accountWasFullAdmin && !targetWillHaveSysAdmin)
            {
                int otherAdmins = await CountActiveSystemAdminsExcludingAccountAsync(accountId);
                if (otherAdmins == 0)
                {
                    TempData["Error"] = "Không thể thu hồi quyền quản trị của tài khoản Quản trị viên hệ thống duy nhất.";
                    return RedirectToAction(nameof(Index), new { tab = "users" });
                }
            }

            string oldRoles = string.Join(", ", account.UserRoles.Where(ur => ur.Role != null).Select(ur => ur.Role!.RoleName));
            _db.UserRoles.RemoveRange(account.UserRoles);
            foreach (int rid in roleIds.Distinct())
            {
                _db.UserRoles.Add(new UserRole { AccountId = accountId, RoleId = rid });
            }
            await _db.SaveChangesAsync();

            var newRoleNames = await _db.Roles.Where(r => roleIds.Contains(r.RoleId)).Select(r => r.RoleName).ToListAsync();
            await _audit.LogAsync("ROLE_ASSIGN_USER", "UserRoles", account.Username, oldRoles, string.Join(", ", newRoleNames));

            _stamp.BumpStamp();
            TempData["Success"] = "Gán vai trò thành công.";
            return RedirectToAction(nameof(Index), new { tab = "users" });
        }

        private async Task<List<int>> GetFullSystemAdminRoleIdsAsync(int? excludedRoleId = null)
        {
            var sysPermIds = await _db.Permissions
                .Where(p => p.ModuleCode == HrmsModules.System &&
                            (p.ActionType == "View" || p.ActionType == "Create" || p.ActionType == "Edit" || p.ActionType == "Delete"))
                .Select(p => p.PermissionId)
                .ToListAsync();

            var rolePerms = await _db.RolePermissions
                .Where(rp => (!excludedRoleId.HasValue || rp.RoleId != excludedRoleId.Value) && sysPermIds.Contains(rp.PermissionId))
                .GroupBy(rp => rp.RoleId)
                .Select(g => new { RoleId = g.Key, Cnt = g.Count() })
                .ToListAsync();

            return rolePerms.Where(x => x.Cnt >= sysPermIds.Count).Select(x => x.RoleId).ToList();
        }

        private async Task<int> CountActiveSystemAdminsExcludingRoleAsync(int excludedRoleId)
        {
            var adminRoleIds = await GetFullSystemAdminRoleIdsAsync(excludedRoleId);
            return await _db.UserAccounts
                .CountAsync(u => u.AccountStatus == "Active" && u.UserRoles.Any(ur => adminRoleIds.Contains(ur.RoleId)));
        }

        private async Task<int> CountActiveSystemAdminsExcludingAccountAsync(int excludedAccountId)
        {
            var adminRoleIds = await GetFullSystemAdminRoleIdsAsync();
            return await _db.UserAccounts
                .CountAsync(u => u.AccountId != excludedAccountId &&
                                 u.AccountStatus == "Active" &&
                                 u.UserRoles.Any(ur => adminRoleIds.Contains(ur.RoleId)));
        }
    }
}
