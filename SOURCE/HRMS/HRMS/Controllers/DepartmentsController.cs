using System.Text.RegularExpressions;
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
    /// Quản lý cơ cấu tổ chức, phân cấp đơn vị và định biên nhân sự theo chức danh.
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class DepartmentsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AuditService _audit;

        public DepartmentsController(AppDbContext db, AuditService audit)
        {
            _db = db;
            _audit = audit;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? selectedId, int? parentForNew)
        {
            var allDepts = await _db.Departments
                .Include(d => d.ManagerEmployee)
                .Include(d => d.Employees)
                .Include(d => d.Positions).ThenInclude(p => p.Employees)
                .OrderBy(d => d.HierarchyLevel).ThenBy(d => d.DepartmentCode)
                .ToListAsync();

            Department model;
            if (parentForNew.HasValue)
            {
                var parent = allDepts.FirstOrDefault(d => d.DepartmentId == parentForNew.Value);
                model = new Department
                {
                    DepartmentId = 0,
                    ParentDepartmentId = parent?.DepartmentId,
                    HierarchyLevel = Math.Min(6, (parent?.HierarchyLevel ?? 0) + 1),
                    EffectiveDate = DateTime.Today,
                    DepartmentStatus = "Active"
                };
                ViewBag.IsNewMode = true;
            }
            else if (selectedId == 0)
            {
                model = new Department { DepartmentId = 0, HierarchyLevel = 1, EffectiveDate = DateTime.Today, DepartmentStatus = "Active" };
                ViewBag.IsNewMode = true;
            }
            else
            {
                model = (selectedId.HasValue
                    ? allDepts.FirstOrDefault(d => d.DepartmentId == selectedId.Value)
                    : allDepts.FirstOrDefault())
                    ?? new Department { DepartmentId = 0, HierarchyLevel = 1, EffectiveDate = DateTime.Today };
            }

            ViewBag.AllDepartments = allDepts;
            ViewBag.ActiveEmployees = await _db.Employees
                .Where(e => e.WorkStatus == "Active")
                .OrderBy(e => e.FullName)
                .ToListAsync();

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> Save(Department input)
        {
            string code = (input.DepartmentCode ?? "").Trim().ToUpper();
            string name = (input.DepartmentName ?? "").Trim();

            // Kiểm tra trùng mã đơn vị, ký tự hợp lệ và tên đơn vị bắt buộc
            bool invalidCode = string.IsNullOrWhiteSpace(code) || !Regex.IsMatch(code, @"^[A-Z0-9_-]+$");
            bool duplicateCode = await _db.Departments.AnyAsync(d => d.DepartmentId != input.DepartmentId && d.DepartmentCode == code);
            if (invalidCode || duplicateCode || string.IsNullOrWhiteSpace(name))
            {
                TempData["Error"] = "Mã đơn vị đã tồn tại hoặc thiếu thông tin bắt buộc";
                return RedirectToAction(nameof(Index), new { selectedId = input.DepartmentId });
            }

            // Trưởng đơn vị phải đang có trạng thái Đang làm việc
            if (input.ManagerEmployeeId.HasValue)
            {
                bool validManager = await _db.Employees.AnyAsync(e => e.EmployeeId == input.ManagerEmployeeId.Value && e.WorkStatus == "Active");
                if (!validManager)
                {
                    TempData["Error"] = "Người được gán làm Trưởng đơn vị phải đang ở trạng thái Đang làm việc.";
                    return RedirectToAction(nameof(Index), new { selectedId = input.DepartmentId });
                }
            }

            // Kiểm tra tính phi chu trình của cây tổ chức và giới hạn tối đa 6 cấp bậc
            int computedLevel = 1;
            if (input.ParentDepartmentId.HasValue)
            {
                if (input.DepartmentId > 0 && input.ParentDepartmentId.Value == input.DepartmentId)
                {
                    TempData["Error"] = "Cấu trúc phân cấp không hợp lệ: Không thể chọn đơn vị con làm đơn vị cha";
                    return RedirectToAction(nameof(Index), new { selectedId = input.DepartmentId });
                }

                var allNodes = await _db.Departments.AsNoTracking()
                    .Select(d => new { d.DepartmentId, d.ParentDepartmentId, d.HierarchyLevel })
                    .ToListAsync();

                // Duyệt ngược từ đơn vị cha lên gốc để phát hiện chu trình
                int? cursor = input.ParentDepartmentId;
                int hop = 0;
                while (cursor.HasValue)
                {
                    hop++;
                    if ((input.DepartmentId > 0 && cursor.Value == input.DepartmentId) || hop > 10)
                    {
                        TempData["Error"] = "Cấu trúc phân cấp không hợp lệ: Không thể chọn đơn vị con làm đơn vị cha";
                        return RedirectToAction(nameof(Index), new { selectedId = input.DepartmentId });
                    }
                    var parentNode = allNodes.FirstOrDefault(x => x.DepartmentId == cursor.Value);
                    cursor = parentNode?.ParentDepartmentId;
                }

                var directParent = allNodes.FirstOrDefault(x => x.DepartmentId == input.ParentDepartmentId.Value);
                computedLevel = (directParent?.HierarchyLevel ?? 1) + 1;
                if (computedLevel > 6)
                {
                    TempData["Error"] = "Cây cơ cấu tổ chức chỉ cho phép tối đa 6 cấp bậc.";
                    return RedirectToAction(nameof(Index), new { selectedId = input.DepartmentId });
                }
            }

            if (input.DepartmentId == 0)
            {
                var entity = new Department
                {
                    DepartmentCode = code,
                    DepartmentName = name,
                    ParentDepartmentId = input.ParentDepartmentId,
                    ManagerEmployeeId = input.ManagerEmployeeId,
                    HierarchyLevel = computedLevel,
                    EffectiveDate = input.EffectiveDate == default ? DateTime.Today : input.EffectiveDate,
                    DepartmentStatus = "Active"
                };
                _db.Departments.Add(entity);
                await _db.SaveChangesAsync();

                await _audit.LogAsync("DEPT_CREATE", "Departments", entity.DepartmentCode, null,
                    $"Name={entity.DepartmentName}; Parent={entity.ParentDepartmentId}; Level={entity.HierarchyLevel}");
                TempData["Success"] = "Thêm mới đơn vị thành công";
                return RedirectToAction(nameof(Index), new { selectedId = entity.DepartmentId });
            }
            else
            {
                var existing = await _db.Departments.FindAsync(input.DepartmentId);
                if (existing == null) return RedirectToAction(nameof(Index));

                string oldVal = $"Name={existing.DepartmentName}; Parent={existing.ParentDepartmentId}; Manager={existing.ManagerEmployeeId}";
                bool managerChanged = existing.ManagerEmployeeId != input.ManagerEmployeeId;

                existing.DepartmentCode = code;
                existing.DepartmentName = name;
                existing.ParentDepartmentId = input.ParentDepartmentId;
                existing.ManagerEmployeeId = input.ManagerEmployeeId;
                existing.HierarchyLevel = computedLevel;
                existing.EffectiveDate = input.EffectiveDate;

                // Thay đổi Trưởng đơn vị tự động đồng bộ lại tuyến phê duyệt đơn từ đang chờ duyệt cấp 1
                if (managerChanged && input.ManagerEmployeeId.HasValue)
                {
                    var deptEmpIds = await _db.Employees
                        .Where(e => e.DepartmentId == existing.DepartmentId)
                        .Select(e => e.EmployeeId)
                        .ToListAsync();

                    var pendingLeaves = await _db.LeaveRequests
                        .Where(l => deptEmpIds.Contains(l.EmployeeId) && l.RequestStatus == "Pending")
                        .ToListAsync();

                    foreach (var l in pendingLeaves)
                    {
                        l.ApproverEmployeeId = input.ManagerEmployeeId;
                    }
                }

                await _db.SaveChangesAsync();
                string newVal = $"Name={existing.DepartmentName}; Parent={existing.ParentDepartmentId}; Manager={existing.ManagerEmployeeId}";
                await _audit.LogAsync("DEPT_UPDATE", "Departments", existing.DepartmentCode, oldVal, newVal);

                TempData["Success"] = "Cập nhật đơn vị thành công";
                return RedirectToAction(nameof(Index), new { selectedId = existing.DepartmentId });
            }
        }

        /// <summary>
        /// Ngừng hoạt động đơn vị (giữ nguyên dữ liệu lịch sử, không xóa vật lý).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Delete")]
        public async Task<IActionResult> Deactivate(int departmentId)
        {
            var dept = await _db.Departments.FindAsync(departmentId);
            if (dept == null) return RedirectToAction(nameof(Index));

            bool hasActiveChildren = await _db.Departments.AnyAsync(d => d.ParentDepartmentId == departmentId && d.DepartmentStatus == "Active");
            bool hasActiveEmployees = await _db.Employees.AnyAsync(e => e.DepartmentId == departmentId && e.WorkStatus != "Resigned");

            if (hasActiveChildren || hasActiveEmployees)
            {
                TempData["Error"] = "Không thể xóa đơn vị vì vẫn còn nhân sự hoặc phòng ban trực thuộc. Vui lòng điều chuyển trước khi thực hiện";
                return RedirectToAction(nameof(Index), new { selectedId = departmentId });
            }

            dept.DepartmentStatus = "Inactive";
            await _db.SaveChangesAsync();

            await _audit.LogAsync("DEPT_DEACTIVATE", "Departments", dept.DepartmentCode, "Active", "Inactive");
            TempData["Success"] = "Đã ngừng hoạt động đơn vị thành công";
            return RedirectToAction(nameof(Index), new { selectedId = departmentId });
        }

        /// <summary>
        /// Thêm hoặc cập nhật Vị trí chức danh và định biên nhân sự trực thuộc đơn vị.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> SavePosition(int positionId, int departmentId, string positionCode, string positionTitle, int headcountLimit, decimal minSalary, decimal maxSalary, string educationLevel)
        {
            string code = (positionCode ?? "").Trim().ToUpper();
            string title = (positionTitle ?? "").Trim();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(title) || maxSalary < minSalary || headcountLimit < 0)
            {
                TempData["Error"] = "Thông tin chức danh/định biên hoặc dải lương không hợp lệ.";
                return RedirectToAction(nameof(Index), new { selectedId = departmentId });
            }

            if (await _db.Positions.AnyAsync(p => p.PositionId != positionId && p.PositionCode == code))
            {
                TempData["Error"] = "Mã chức danh đã tồn tại.";
                return RedirectToAction(nameof(Index), new { selectedId = departmentId });
            }

            string rangeText = $"{minSalary:N0} - {maxSalary:N0} VND";
            if (positionId == 0)
            {
                _db.Positions.Add(new Position
                {
                    DepartmentId = departmentId,
                    PositionCode = code,
                    PositionTitle = title,
                    HeadcountLimit = headcountLimit,
                    MinSalary = minSalary,
                    MaxSalary = maxSalary,
                    SalaryRange = rangeText,
                    EducationLevel = educationLevel
                });
                await _db.SaveChangesAsync();
                await _audit.LogAsync("POSITION_CREATE", "Positions", code, null, $"{title} (Định biên: {headcountLimit})");
                TempData["Success"] = "Thêm chức danh và định biên thành công.";
            }
            else
            {
                var pos = await _db.Positions.FindAsync(positionId);
                if (pos != null)
                {
                    int oldQuota = pos.HeadcountLimit;
                    pos.PositionTitle = title;
                    pos.HeadcountLimit = headcountLimit;
                    pos.MinSalary = minSalary;
                    pos.MaxSalary = maxSalary;
                    pos.SalaryRange = rangeText;
                    pos.EducationLevel = educationLevel;
                    await _db.SaveChangesAsync();
                    await _audit.LogAsync("POSITION_QUOTA_UPDATE", "Positions", pos.PositionCode, $"Quota={oldQuota}", $"Quota={headcountLimit}");
                    TempData["Success"] = "Cập nhật định biên nhân sự thành công.";
                }
            }

            return RedirectToAction(nameof(Index), new { selectedId = departmentId });
        }
    }
}
