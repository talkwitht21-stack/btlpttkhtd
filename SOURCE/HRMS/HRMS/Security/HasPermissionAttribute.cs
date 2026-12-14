using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HRMS.Security
{
    /// <summary>
    /// Bộ lọc kiểm tra quyền truy cập mức chức năng theo vai trò và quyền được cấp.
    /// Cách dùng: [HasPermission(HrmsModules.Payroll, "Approve")]
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HasPermissionAttribute : TypeFilterAttribute
    {
        public HasPermissionAttribute(string moduleCode, string actionType = "View")
            : base(typeof(PermissionFilter))
        {
            Arguments = new object[] { moduleCode, actionType };
        }

        private class PermissionFilter : IAuthorizationFilter
        {
            private readonly string _requiredClaim;

            public PermissionFilter(string moduleCode, string actionType)
            {
                _requiredClaim = $"{moduleCode}.{actionType}";
            }

            public void OnAuthorization(AuthorizationFilterContext context)
            {
                var user = context.HttpContext.User;
                if (user.Identity?.IsAuthenticated != true)
                {
                    context.Result = new ChallengeResult();
                    return;
                }

                if (!user.HasClaim("Permission", _requiredClaim))
                {
                    context.Result = new ForbidResult();
                }
            }
        }
    }
}
