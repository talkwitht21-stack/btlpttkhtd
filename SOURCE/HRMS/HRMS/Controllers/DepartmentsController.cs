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
    /// Quản lý cơ cấu tổ chức (phân loại đơn vị, mã trung tâm chi phí, vùng lương, tọa độ GPS, lịch sử tổ chức)
    /// và quản lý Định biên nhân sự & Ngạch bậc lương A–F kèm luồng phê duyệt tờ trình định biên.
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class DepartmentsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public DepartmentsController(AppDbContext db, AppJsonStore store, ScopeService scope, AuditService audit, NotificationService notify)
        {
            _db = db;
            _store = store;
            _scope = scope;
            _audit = audit;
            _notify = notify;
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
                    UnitType = (parent?.HierarchyLevel ?? 0) >= 2 ? "Department" : "Division",
                    RegionZone = parent?.RegionZone ?? "Vùng I",
                    EffectiveDate = DateTime.Today,
                    DepartmentStatus = "Active"
                };
                ViewBag.IsNewMode = true;
            }
            else if (selectedId == 0)
            {
                model = new Department { DepartmentId = 0, HierarchyLevel = 1, UnitType = "Company", EffectiveDate = DateTime.Today, DepartmentStatus = "Active" };
                ViewBag.IsNewMode = true;
            }
            else
            {
                model = (selectedId.HasValue
                    ? allDepts.FirstOrDefault(d => d.DepartmentId == selectedId.Value)
                    : allDepts.FirstOrDefault())
                    ?? new Department { DepartmentId = 0, HierarchyLevel = 1, EffectiveDate = DateTime.Today };
            }

            var storeData = _store.Read();
            ViewBag.AllDepartments = allDepts;
            ViewBag.OrgHistory = storeData.OrgChangeHistory.OrderByDescending(x => x.Id).Take(25).ToList();
            ViewBag.SalaryGrades = storeData.SalaryGrades;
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

            bool invalidCode = string.IsNullOrWhiteSpace(code) || !Regex.IsMatch(code, @"^[A-Z0-9_-]+$");
            bool duplicateCode = await _db.Departments.AnyAsync(d => d.DepartmentId != input.DepartmentId && d.DepartmentCode == code);
            if (invalidCode || duplicateCode || string.IsNullOrWhiteSpace(name))
            {
                TempData["Error"] = "Mã đơn vị đã tồn tại hoặc thiếu thông tin bắt buộc";
                return RedirectToAction(nameof(Index), new { selectedId = input.DepartmentId });
            }

            if (input.ManagerEmployeeId.HasValue)
            {
                bool validManager = await _db.Employees.AnyAsync(e => e.EmployeeId == input.ManagerEmployeeId.Value && e.WorkStatus == "Active");
                if (!validManager)
                {
                    TempData["Error"] = "Người được gán làm Trưởng đơn vị phải đang ở trạng thái Đang làm việc.";
                    return RedirectToAction(nameof(Index), new { selectedId = input.DepartmentId });
                }
            }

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

            string cleanCostCenter = string.IsNullOrWhiteSpace(input.CostCenterCode) ? $"CC-{code}" : input.CostCenterCode.Trim().ToUpper();
            string cleanUnitType = string.IsNullOrWhiteSpace(input.UnitType) ? "Department" : input.UnitType.Trim();
            string cleanRegion = string.IsNullOrWhiteSpace(input.RegionZone) ? "Vùng I" : input.RegionZone.Trim();

            if (input.DepartmentId == 0)
            {
                var entity = new Department
                {
                    DepartmentCode = code,
                    DepartmentName = name,
                    UnitType = cleanUnitType,
                    CostCenterCode = cleanCostCenter,
                    RegionZone = cleanRegion,
                    OfficeLatitude = input.OfficeLatitude == 0 ? 20.9756 : input.OfficeLatitude,
                    OfficeLongitude = input.OfficeLongitude == 0 ? 105.8189 : input.OfficeLongitude,
                    AllowedRadiusMeters = input.AllowedRadiusMeters <= 0 ? 350 : input.AllowedRadiusMeters,
                    AllowedWifiIpPrefix = string.IsNullOrWhiteSpace(input.AllowedWifiIpPrefix) ? "192.168." : input.AllowedWifiIpPrefix.Trim(),
                    ParentDepartmentId = input.ParentDepartmentId,
                    ManagerEmployeeId = input.ManagerEmployeeId,
                    HierarchyLevel = computedLevel,
                    EffectiveDate = input.EffectiveDate == default ? DateTime.Today : input.EffectiveDate,
                    DepartmentStatus = "Active"
                };
                _db.Departments.Add(entity);
                await _db.SaveChangesAsync();

                RecordOrgHistory(entity.DepartmentCode, entity.DepartmentName, "Thành lập mới", $"Thiết lập đơn vị cấp {computedLevel}, TTCP: {cleanCostCenter}, {cleanRegion}", entity.EffectiveDate);
                await _audit.LogAsync("DEPT_CREATE", "Departments", entity.DepartmentCode, null,
                    $"Name={entity.DepartmentName}; CostCenter={cleanCostCenter}; Level={entity.HierarchyLevel}");
                TempData["Success"] = "Thêm mới đơn vị thành công";
                return RedirectToAction(nameof(Index), new { selectedId = entity.DepartmentId });
            }
            else
            {
                var existing = await _db.Departments.FindAsync(input.DepartmentId);
                if (existing == null) return RedirectToAction(nameof(Index));

                string oldVal = $"Name={existing.DepartmentName}; Parent={existing.ParentDepartmentId}; CostCenter={existing.CostCenterCode}; Manager={existing.ManagerEmployeeId}";
                bool managerChanged = existing.ManagerEmployeeId != input.ManagerEmployeeId;

                existing.DepartmentCode = code;
                existing.DepartmentName = name;
                existing.UnitType = cleanUnitType;
                existing.CostCenterCode = cleanCostCenter;
                existing.RegionZone = cleanRegion;
                if (input.OfficeLatitude != 0) existing.OfficeLatitude = input.OfficeLatitude;
                if (input.OfficeLongitude != 0) existing.OfficeLongitude = input.OfficeLongitude;
                if (input.AllowedRadiusMeters > 0) existing.AllowedRadiusMeters = input.AllowedRadiusMeters;
                if (!string.IsNullOrWhiteSpace(input.AllowedWifiIpPrefix)) existing.AllowedWifiIpPrefix = input.AllowedWifiIpPrefix.Trim();
                existing.ParentDepartmentId = input.ParentDepartmentId;
                existing.ManagerEmployeeId = input.ManagerEmployeeId;
                existing.HierarchyLevel = computedLevel;
                existing.EffectiveDate = input.EffectiveDate == default ? existing.EffectiveDate : input.EffectiveDate;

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
                RecordOrgHistory(existing.DepartmentCode, existing.DepartmentName, "Điều chỉnh tổ chức", $"Cập nhật thông tin đơn vị (Cấp {computedLevel}, TTCP: {cleanCostCenter})", existing.EffectiveDate);
                string newVal = $"Name={existing.DepartmentName}; Parent={existing.ParentDepartmentId}; CostCenter={existing.CostCenterCode}; Manager={existing.ManagerEmployeeId}";
                await _audit.LogAsync("DEPT_UPDATE", "Departments", existing.DepartmentCode, oldVal, newVal);

                TempData["Success"] = "Cập nhật đơn vị thành công";
                return RedirectToAction(nameof(Index), new { selectedId = existing.DepartmentId });
            }
        }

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

            RecordOrgHistory(dept.DepartmentCode, dept.DepartmentName, "Ngừng hoạt động", "Giải thể / ngừng hoạt động đơn vị", DateTime.Today);
            await _audit.LogAsync("DEPT_DEACTIVATE", "Departments", dept.DepartmentCode, "Active", "Inactive");
            TempData["Success"] = "Đã ngừng hoạt động đơn vị thành công";
            return RedirectToAction(nameof(Index), new { selectedId = departmentId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> SavePosition(int positionId, int departmentId, string positionCode, string positionTitle, int headcountLimit, decimal minSalary, decimal maxSalary, string educationLevel, string? defaultSalaryGrade)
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
            string grade = string.IsNullOrWhiteSpace(defaultSalaryGrade) ? "Ngạch D" : defaultSalaryGrade.Trim();

            if (positionId == 0)
            {
                _db.Positions.Add(new Position
                {
                    DepartmentId = departmentId,
                    PositionCode = code,
                    PositionTitle = title,
                    DefaultSalaryGrade = grade,
                    HeadcountLimit = headcountLimit,
                    MinSalary = minSalary,
                    MaxSalary = maxSalary,
                    SalaryRange = rangeText,
                    EducationLevel = educationLevel
                });
                await _db.SaveChangesAsync();
                await _audit.LogAsync("POSITION_CREATE", "Positions", code, null, $"{title} (Định biên: {headcountLimit}, {grade})");
                TempData["Success"] = "Thêm chức danh và định biên thành công.";
            }
            else
            {
                var pos = await _db.Positions.FindAsync(positionId);
                if (pos != null)
                {
                    int oldQuota = pos.HeadcountLimit;
                    pos.PositionTitle = title;
                    if (!string.IsNullOrWhiteSpace(defaultSalaryGrade)) pos.DefaultSalaryGrade = grade;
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

        /// <summary>
        /// Màn hình chuyên biệt Quản lý Định biên Nhân sự toàn công ty & Hệ thống Ngạch bậc lương A–F.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> QuotaAndGrades()
        {
            var positions = await _db.Positions
                .Include(p => p.Department)
                .Include(p => p.Employees)
                .Include(p => p.RecruitmentRequests)
                .OrderBy(p => p.Department!.HierarchyLevel)
                .ThenBy(p => p.PositionCode)
                .ToListAsync();

            var storeData = _store.Read();
            ViewBag.SalaryGrades = storeData.SalaryGrades.OrderBy(g => g.GradeCode).ToList();
            ViewBag.QuotaProposals = storeData.QuotaProposals.OrderByDescending(q => q.Id).ToList();
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsBoard = _scope.IsBoard;
            ViewBag.CanEditGrades = _scope.IsHrRole || _scope.IsCbRole;

            return View(positions);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> SaveSalaryGrade(int id, string gradeCode, string gradeName, string applicableGroup, decimal step1Salary, decimal step2Salary, decimal step3Salary, decimal step4Salary, decimal step5Salary)
        {
            if (string.IsNullOrWhiteSpace(gradeCode) || step1Salary <= 0)
            {
                TempData["Error"] = "Thông tin ngạch bậc lương không hợp lệ.";
                return RedirectToAction(nameof(QuotaAndGrades));
            }

            _store.Update(d =>
            {
                var g = d.SalaryGrades.FirstOrDefault(x => x.Id == id || x.GradeCode.Equals(gradeCode.Trim(), StringComparison.OrdinalIgnoreCase));
                if (g == null)
                {
                    int nextId = d.SalaryGrades.Count == 0 ? 1 : d.SalaryGrades.Max(x => x.Id) + 1;
                    d.SalaryGrades.Add(new SalaryGradeItem
                    {
                        Id = nextId,
                        GradeCode = gradeCode.Trim(),
                        GradeName = gradeName.Trim(),
                        ApplicableGroup = applicableGroup.Trim(),
                        Step1Salary = step1Salary,
                        Step2Salary = step2Salary,
                        Step3Salary = step3Salary,
                        Step4Salary = step4Salary,
                        Step5Salary = step5Salary
                    });
                }
                else
                {
                    g.GradeName = gradeName.Trim();
                    g.ApplicableGroup = applicableGroup.Trim();
                    g.Step1Salary = step1Salary;
                    g.Step2Salary = step2Salary;
                    g.Step3Salary = step3Salary;
                    g.Step4Salary = step4Salary;
                    g.Step5Salary = step5Salary;
                }
            });

            await _audit.LogAsync("SALARY_GRADE_UPSERT", "SalaryGrades", gradeCode.Trim(), null, $"Bậc 1={step1Salary:N0} -> Bậc 5={step5Salary:N0}");
            TempData["Success"] = $"Đã cập nhật bảng lương cho {gradeCode.Trim()}.";
            return RedirectToAction(nameof(QuotaAndGrades));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitQuotaProposal(int positionId, int proposedLimit, string reason)
        {
            var pos = await _db.Positions.Include(p => p.Department).FirstOrDefaultAsync(p => p.PositionId == positionId);
            if (pos == null || proposedLimit < 0 || string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "Vui lòng chọn vị trí chức danh, hạn mức định biên đề xuất và nhập lý do tờ trình.";
                return RedirectToAction(nameof(QuotaAndGrades));
            }

            string code = "";
            _store.Update(d =>
            {
                int nextId = d.QuotaProposals.Count == 0 ? 1 : d.QuotaProposals.Max(x => x.Id) + 1;
                code = $"DB-{DateTime.Today:yyyy}-{nextId:D2}";
                d.QuotaProposals.Add(new QuotaAdjustmentProposalItem
                {
                    Id = nextId,
                    ProposalCode = code,
                    DepartmentId = pos.DepartmentId,
                    DepartmentName = pos.Department?.DepartmentName ?? "",
                    PositionId = pos.PositionId,
                    PositionTitle = pos.PositionTitle,
                    CurrentLimit = pos.HeadcountLimit,
                    ProposedLimit = proposedLimit,
                    Reason = reason.Trim(),
                    ProposedBy = _scope.CurrentUsername,
                    Status = _scope.IsHrDirector ? "PendingBoard" : "PendingHrDirector",
                    CreatedAt = DateTime.Now
                });
            });

            await _notify.SendAsync(_scope.IsHrDirector ? "giamdoc" : "gdnhansu", $"Tờ trình điều chỉnh định biên {code}", $"{pos.PositionTitle}: {pos.HeadcountLimit} -> {proposedLimit}. Lý do: {reason}");
            await _audit.LogAsync("QUOTA_PROPOSAL_CREATE", "QuotaProposals", code, pos.HeadcountLimit.ToString(), proposedLimit.ToString());
            TempData["Success"] = $"Đã lập tờ trình điều chỉnh định biên {code} thành công.";
            return RedirectToAction(nameof(QuotaAndGrades));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> ApproveQuotaProposal(int proposalId, string? comment)
        {
            QuotaAdjustmentProposalItem? approvedProposal = null;
            string nextStatus = "";

            _store.Update(d =>
            {
                var q = d.QuotaProposals.FirstOrDefault(x => x.Id == proposalId);
                if (q == null) return;

                if (q.Status == "PendingHrDirector" && !_scope.IsBoard)
                {
                    q.HrDirectorComment = string.IsNullOrWhiteSpace(comment) ? "Giám đốc Nhân sự nhất trí trình Ban Giám đốc" : comment.Trim();
                    q.Status = "PendingBoard";
                    nextStatus = "PendingBoard";
                }
                else
                {
                    q.Status = "Approved";
                    q.ApprovedAt = DateTime.Now;
                    nextStatus = "Approved";
                    approvedProposal = q;
                }
            });

            if (nextStatus == "PendingBoard")
            {
                await _notify.SendAsync("giamdoc", "Trình Ban Giám đốc phê duyệt điều chỉnh định biên", $"Tờ trình #{proposalId} đã được Giám đốc Nhân sự thẩm định.");
                TempData["Success"] = "Giám đốc Nhân sự đã thẩm định và trình Ban Giám đốc phê duyệt định biên.";
            }
            else if (approvedProposal != null)
            {
                var pos = await _db.Positions.FindAsync(approvedProposal.PositionId);
                if (pos != null)
                {
                    int oldLimit = pos.HeadcountLimit;
                    pos.HeadcountLimit = approvedProposal.ProposedLimit;
                    await _db.SaveChangesAsync();
                    await _audit.LogAsync("QUOTA_PROPOSAL_APPROVED", "Positions", pos.PositionCode, oldLimit.ToString(), pos.HeadcountLimit.ToString());
                }
                TempData["Success"] = $"Ban Giám đốc đã phê duyệt tờ trình {approvedProposal.ProposalCode} và cập nhật định biên chính thức lên {approvedProposal.ProposedLimit}.";
            }

            return RedirectToAction(nameof(QuotaAndGrades));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> RejectQuotaProposal(int proposalId, string? rejectReason)
        {
            _store.Update(d =>
            {
                var q = d.QuotaProposals.FirstOrDefault(x => x.Id == proposalId);
                if (q != null)
                {
                    q.Status = "Rejected";
                    q.RejectReason = string.IsNullOrWhiteSpace(rejectReason) ? "Chưa phù hợp kế hoạch ngân sách nhân sự" : rejectReason.Trim();
                }
            });
            await _audit.LogAsync("QUOTA_PROPOSAL_REJECT", "QuotaProposals", proposalId.ToString(), null, rejectReason);
            TempData["Warning"] = "Đã từ chối tờ trình điều chỉnh định biên.";
            return RedirectToAction(nameof(QuotaAndGrades));
        }

        private void RecordOrgHistory(string deptCode, string deptName, string changeType, string summary, DateTime effectiveDate)
        {
            _store.Update(d =>
            {
                int nextId = d.OrgChangeHistory.Count == 0 ? 1 : d.OrgChangeHistory.Max(x => x.Id) + 1;
                d.OrgChangeHistory.Add(new OrgHistoryItem
                {
                    Id = nextId,
                    DepartmentCode = deptCode,
                    DepartmentName = deptName,
                    ChangeType = changeType,
                    ChangeSummary = summary,
                    EffectiveDate = effectiveDate,
                    ActorUsername = _scope.CurrentUsername,
                    CreatedAt = DateTime.Now
                });
            });
        }
    }
}
