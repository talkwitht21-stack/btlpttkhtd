using System.Security.Claims;
using HRMS.Data;
using HRMS.Models;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Services
{
    /// <summary>
    /// Dịch vụ kiểm tra phạm vi dữ liệu (Toàn công ty / Phòng ban / Cá nhân) và thông tin phiên người dùng hiện tại.
    /// </summary>
    public class ScopeService
    {
        private readonly AppDbContext _db;
        private readonly IHttpContextAccessor _http;

        public ScopeService(AppDbContext db, IHttpContextAccessor http)
        {
            _db = db;
            _http = http;
        }

        public ClaimsPrincipal? User => _http.HttpContext?.User;

        public int? CurrentAccountId
        {
            get
            {
                string? val = User?.FindFirstValue(ClaimTypes.NameIdentifier);
                return int.TryParse(val, out int id) ? id : null;
            }
        }

        public int? CurrentEmployeeId
        {
            get
            {
                string? val = User?.FindFirstValue("EmployeeId");
                return int.TryParse(val, out int id) ? id : null;
            }
        }

        public int? CurrentDepartmentId
        {
            get
            {
                string? val = User?.FindFirstValue("DepartmentId");
                return int.TryParse(val, out int id) ? id : null;
            }
        }

        public string CurrentDataScope => User?.FindFirstValue("DataScope") ?? "Self";

        public string CurrentUsername => User?.Identity?.Name ?? "";

        public bool HasPermission(string moduleCode, string actionType = "View")
            => User?.HasClaim("Permission", $"{moduleCode}.{actionType}") == true;

        public bool IsInRoleContains(string keyword)
            => User?.FindAll(ClaimTypes.Role).Any(c => c.Value.Contains(keyword, StringComparison.OrdinalIgnoreCase)) == true;

        public bool IsHrRole => IsInRoleContains("Chuyên viên Nhân sự") || IsInRoleContains("Chuyên viên NS") || IsHrDirector;
        public bool IsCbRole => IsInRoleContains("Chuyên viên Tiền lương") || IsHrDirector;
        public bool IsHrDirector => IsInRoleContains("Giám đốc Nhân sự");
        public bool IsAccountant => IsInRoleContains("Kế toán");
        public bool IsBoard => IsInRoleContains("Ban Giám đốc");
        public bool IsDeptManager => IsInRoleContains("Trưởng bộ phận") || IsInRoleContains("Quản lý cấp trung");
        public bool IsSysAdmin => IsInRoleContains("Quản trị viên");

        /// <summary>
        /// Trả về danh sách DepartmentId thuộc phạm vi quản lý (bao gồm cả đơn vị con trên cây tổ chức).
        /// </summary>
        public async Task<HashSet<int>> GetAccessibleDepartmentIdsAsync()
        {
            var allDepts = await _db.Departments.AsNoTracking()
                .Select(d => new { d.DepartmentId, d.ParentDepartmentId, d.ManagerEmployeeId })
                .ToListAsync();

            if (CurrentDataScope == "Company")
            {
                return allDepts.Select(d => d.DepartmentId).ToHashSet();
            }

            var result = new HashSet<int>();
            int? myEmpId = CurrentEmployeeId;
            int? myDeptId = CurrentDepartmentId;

            var roots = allDepts
                .Where(d => (myDeptId.HasValue && d.DepartmentId == myDeptId.Value) ||
                            (myEmpId.HasValue && d.ManagerEmployeeId == myEmpId.Value))
                .Select(d => d.DepartmentId)
                .ToList();

            var queue = new Queue<int>(roots);
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (!result.Add(current)) continue;
                foreach (var child in allDepts.Where(d => d.ParentDepartmentId == current))
                {
                    queue.Enqueue(child.DepartmentId);
                }
            }

            return result;
        }

        /// <summary>
        /// Áp dụng bộ lọc phạm vi dữ liệu lên tập truy vấn Nhân viên theo quyền của phiên đăng nhập.
        /// </summary>
        public async Task<IQueryable<Employee>> ApplyEmployeeScopeAsync(IQueryable<Employee> query)
        {
            string scope = CurrentDataScope;
            if (scope == "Company") return query;

            if (scope == "Department")
            {
                var deptIds = await GetAccessibleDepartmentIdsAsync();
                return query.Where(e => deptIds.Contains(e.DepartmentId));
            }

            int myEmpId = CurrentEmployeeId ?? -1;
            return query.Where(e => e.EmployeeId == myEmpId);
        }
    }
}
