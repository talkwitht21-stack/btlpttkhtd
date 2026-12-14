using System.Security.Claims;
using HRMS.Data;
using HRMS.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Security
{
    /// <summary>
    /// Bộ nhớ đệm dấu phiên bản phân quyền (Permission Stamp Cache) giúp kiểm tra quyền nhanh
    /// và tự động làm mới hoặc thu hồi phiên đăng nhập tức thời khi thay đổi quyền/khóa tài khoản.
    /// </summary>
    public class PermissionStampService
    {
        private long _globalStamp = DateTime.UtcNow.Ticks;

        public string CurrentStamp => _globalStamp.ToString();

        public void BumpStamp()
        {
            Interlocked.Exchange(ref _globalStamp, DateTime.UtcNow.Ticks);
        }

        public async Task<ClaimsPrincipal?> BuildPrincipalAsync(AppDbContext db, int accountId)
        {
            UserAccount? acc = await db.UserAccounts
                .Include(u => u.Employee)
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role!)
                        .ThenInclude(r => r.RolePermissions)
                            .ThenInclude(rp => rp.Permission)
                .FirstOrDefaultAsync(u => u.AccountId == accountId);

            if (acc == null) return null;

            // Tự động khóa nếu đã tới thời điểm hẹn khóa 24:00 ngày làm việc cuối
            if (acc.ScheduledLockAt.HasValue && acc.ScheduledLockAt.Value <= DateTime.Now && acc.AccountStatus == "Active")
            {
                acc.AccountStatus = "Inactive";
                await db.SaveChangesAsync();
            }

            if (acc.AccountStatus != "Active") return null;
            if (acc.Employee != null && acc.Employee.WorkStatus == "Resigned" &&
                (!acc.ScheduledLockAt.HasValue || acc.ScheduledLockAt.Value <= DateTime.Now))
            {
                return null;
            }

            var roles = acc.UserRoles
                .Where(ur => ur.Role != null)
                .Select(ur => ur.Role!)
                .ToList();

            // Xác định DataScope rộng nhất trong các vai trò được gán: Company > Department > Self
            string effectiveScope = "Self";
            if (roles.Any(r => r.DataScope == "Company")) effectiveScope = "Company";
            else if (roles.Any(r => r.DataScope == "Department")) effectiveScope = "Department";

            string displayName = acc.Employee?.FullName ?? "Quản trị viên Hệ thống";
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, acc.AccountId.ToString()),
                new(ClaimTypes.Name, acc.Username),
                new("FullName", displayName),
                new("EmployeeId", acc.EmployeeId?.ToString() ?? ""),
                new("DepartmentId", acc.Employee?.DepartmentId.ToString() ?? ""),
                new("DataScope", effectiveScope),
                new("PermissionStamp", CurrentStamp)
            };

            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role.RoleName));
            }

            var permCodes = roles
                .SelectMany(r => r.RolePermissions)
                .Where(rp => rp.Permission != null)
                .Select(rp => $"{rp.Permission!.ModuleCode}.{rp.Permission!.ActionType}")
                .Distinct();

            foreach (string code in permCodes)
            {
                claims.Add(new Claim("Permission", code));
            }

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            return new ClaimsPrincipal(identity);
        }

        public async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
        {
            if (context.Principal?.Identity?.IsAuthenticated != true) return;

            string? accIdStr = context.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(accIdStr, out int accountId))
            {
                context.RejectPrincipal();
                return;
            }

            string? cookieStamp = context.Principal.FindFirstValue("PermissionStamp");
            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();

            // Nếu dấu phân quyền đã thay đổi -> nạp lại toàn bộ Claims ngay lập tức
            if (cookieStamp != CurrentStamp)
            {
                var refreshed = await BuildPrincipalAsync(db, accountId);
                if (refreshed == null)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                }
                else
                {
                    context.ReplacePrincipal(refreshed);
                    context.ShouldRenew = true;
                }
                return;
            }

            // Kiểm tra nhanh tài khoản có vừa bị khóa hoặc hết hạn làm việc hay không
            var statusInfo = await db.UserAccounts
                .AsNoTracking()
                .Where(u => u.AccountId == accountId)
                .Select(u => new { u.AccountStatus, u.ScheduledLockAt })
                .FirstOrDefaultAsync();

            if (statusInfo == null || statusInfo.AccountStatus != "Active" ||
                (statusInfo.ScheduledLockAt.HasValue && statusInfo.ScheduledLockAt.Value <= DateTime.Now))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        }
    }
}
