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
    /// Ban hành quyết định nhân sự (Trưởng bộ phận đề xuất / Chuyên viên NS lập dự thảo -> GĐ NS thẩm định -> Ban GĐ ký nếu cần ->
    /// Sinh bản in theo mẫu động & Tự động áp dụng hiệu lực vào Hồ sơ nhân viên khi đến Ngày hiệu lực).
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class DecisionsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public DecisionsController(
            AppDbContext db,
            AppJsonStore store,
            ScopeService scope,
            AuditService audit,
            NotificationService notify,
            IWebHostEnvironment env)
        {
            _db = db;
            _store = store;
            _scope = scope;
            _audit = audit;
            _notify = notify;
            _env = env;
        }

        public async Task<IActionResult> Index()
        {
            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.Where(e => e.WorkStatus != "Resigned"));
            var allowedEmpIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();

            var query = _db.RewardDisciplines
                .Include(r => r.Employee)
                .Include(r => r.ApproverEmployee)
                .AsQueryable();

            if (_scope.CurrentDataScope != "Company")
            {
                query = query.Where(r => allowedEmpIds.Contains(r.EmployeeId));
            }

            var list = await query.OrderByDescending(r => r.DecisionId).ToListAsync();

            ViewBag.Employees = await empQuery.OrderBy(e => e.FullName).ToListAsync();
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").ToListAsync();
            ViewBag.Positions = await _db.Positions.ToListAsync();
            ViewBag.SalaryGrades = _store.Read().SalaryGrades;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsBoard = _scope.IsBoard;
            ViewBag.IsManager = _scope.IsDeptManager;

            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> Create(RewardDiscipline input, IFormFile? evidenceFile, string submitAction = "Submit")
        {
            string code = (input.DecisionNumber ?? "").Trim().ToUpper();
            if (string.IsNullOrWhiteSpace(code) || await _db.RewardDisciplines.AnyAsync(r => r.DecisionNumber == code))
            {
                TempData["Error"] = "Số quyết định đã tồn tại hoặc bỏ trống.";
                return RedirectToAction(nameof(Index));
            }

            if (string.IsNullOrWhiteSpace(input.Reason))
            {
                TempData["Error"] = "Vui lòng nhập nội dung / lý do quyết định.";
                return RedirectToAction(nameof(Index));
            }

            if (evidenceFile != null && evidenceFile.Length > 0)
            {
                string ext = Path.GetExtension(evidenceFile.FileName).ToLowerInvariant();
                string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png" };
                if (evidenceFile.Length <= 5 * 1024 * 1024 && allowed.Contains(ext))
                {
                    string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "decisions");
                    Directory.CreateDirectory(dir);
                    string fname = $"{Guid.NewGuid():N}{ext}";
                    using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                    await evidenceFile.CopyToAsync(stream);
                    input.EvidenceFilePath = $"/uploads/decisions/{fname}";
                }
            }

            var activeContract = await _db.LaborContracts
                .FirstOrDefaultAsync(c => c.EmployeeId == input.EmployeeId && c.ContractType != "Appendix" && c.ContractStatus == "Active");

            input.DecisionNumber = code;
            input.ProposedByEmployeeId = _scope.CurrentEmployeeId;
            input.OldSalary = activeContract?.OfficialSalary;
            input.DecisionStatus = submitAction == "Draft" ? "Draft" : "PendingHrDirector";

            _db.RewardDisciplines.Add(input);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("DECISION_CREATE", "RewardDisciplines", code, null, $"{input.DecisionType} - Status={input.DecisionStatus}");
            if (input.DecisionStatus == "PendingHrDirector")
            {
                await _notify.SendAsync("gdnhansu", $"Thẩm định Quyết định / Đề xuất nhân sự {code}", input.Reason);
            }

            TempData["Success"] = submitAction == "Draft"
                ? "Đã lưu bản nháp quyết định."
                : "Đã gửi quyết định/đề xuất chờ Giám đốc Nhân sự thẩm định.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> SubmitDraft(int id)
        {
            var dec = await _db.RewardDisciplines.FindAsync(id);
            if (dec != null && dec.DecisionStatus == "Draft")
            {
                dec.DecisionStatus = "PendingHrDirector";
                await _db.SaveChangesAsync();
                await _notify.SendAsync("gdnhansu", $"Thẩm định Quyết định nhân sự {dec.DecisionNumber}", dec.Reason);
                TempData["Success"] = $"Đã gửi trình duyệt quyết định {dec.DecisionNumber}.";
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> Approve(int id)
        {
            var dec = await _db.RewardDisciplines
                .Include(r => r.Employee).ThenInclude(e => e!.Department)
                .Include(r => r.Employee).ThenInclude(e => e!.Position)
                .FirstOrDefaultAsync(r => r.DecisionId == id);
            if (dec == null) return RedirectToAction(nameof(Index));

            bool requiresBoard = dec.DecisionType == "Appointment" ||
                                 ((dec.DecisionType == "SalaryAdjustment" || dec.DecisionType == "GradePromotion") && (dec.NewSalary ?? 0) >= 30000000m);

            if (dec.DecisionStatus == "PendingHrDirector" && requiresBoard && !_scope.IsBoard)
            {
                dec.DecisionStatus = "PendingBoard";
                await _db.SaveChangesAsync();
                await _notify.SendAsync("giamdoc", $"Trình ký Quyết định cấp cao {dec.DecisionNumber}", dec.Reason);
                await _audit.LogAsync("DECISION_FORWARD_BOARD", "RewardDisciplines", dec.DecisionNumber, "PendingHrDirector", "PendingBoard");
                TempData["Success"] = "Giám đốc Nhân sự đã thẩm định và trình Ban Giám đốc ký ban hành.";
                return RedirectToAction(nameof(Index));
            }

            dec.DecisionStatus = "Approved";
            dec.ApproverEmployeeId = _scope.CurrentEmployeeId;

            if (dec.EffectiveDate.Date <= DateTime.Today)
            {
                await ApplyDecisionToProfileAsync(_db, _store, dec);
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("DECISION_ISSUE", "RewardDisciplines", dec.DecisionNumber, null,
                dec.IsAppliedToProfile ? "Đã ký ban hành và cập nhật hồ sơ ngay" : $"Đã ký ban hành, hẹn tự động áp dụng ngày {dec.EffectiveDate:dd/MM/yyyy}");
            TempData["Success"] = dec.IsAppliedToProfile
                ? $"Đã ký ban hành quyết định {dec.DecisionNumber} và đồng bộ hiệu lực vào Hồ sơ nhân sự."
                : $"Đã ký ban hành quyết định {dec.DecisionNumber}. Hệ thống sẽ tự động cập nhật hồ sơ vào ngày hiệu lực {dec.EffectiveDate:dd/MM/yyyy}.";
            return RedirectToAction(nameof(Index));
        }

        public static async Task ApplyDecisionToProfileAsync(AppDbContext db, AppJsonStore store, RewardDiscipline dec)
        {
            var emp = dec.Employee ?? await db.Employees.FindAsync(dec.EmployeeId);
            if (emp == null) return;

            if ((dec.DecisionType == "Transfer" || dec.DecisionType == "Appointment") && dec.NewDepartmentId.HasValue)
            {
                emp.DepartmentId = dec.NewDepartmentId.Value;
            }
            if ((dec.DecisionType == "Transfer" || dec.DecisionType == "Appointment") && dec.NewPositionId.HasValue)
            {
                emp.PositionId = dec.NewPositionId.Value;
            }
            if (!string.IsNullOrWhiteSpace(dec.NewSalaryGrade))
            {
                emp.SalaryGradeCode = dec.NewSalaryGrade;
            }
            if (dec.NewSalaryStep.HasValue && dec.NewSalaryStep.Value > 0)
            {
                emp.SalaryStepNumber = dec.NewSalaryStep.Value;
            }
            if (dec.DecisionType == "Suspension")
            {
                emp.WorkStatus = "Suspended";
            }
            if (dec.DecisionType == "Reinstatement" && emp.WorkStatus == "Suspended")
            {
                emp.WorkStatus = "Active";
            }
            if ((dec.DecisionType == "SalaryAdjustment" || dec.DecisionType == "GradePromotion") && dec.NewSalary.HasValue)
            {
                var contract = await db.LaborContracts
                    .FirstOrDefaultAsync(c => c.EmployeeId == dec.EmployeeId && c.ContractType != "Appendix" && c.ContractStatus == "Active");
                if (contract != null)
                {
                    contract.OfficialSalary = dec.NewSalary.Value;
                    contract.InsuranceSalary = Math.Min(dec.NewSalary.Value, 50600000m);
                }
            }

            dec.IsAppliedToProfile = true;
            var dept = await db.Departments.FindAsync(emp.DepartmentId);
            var pos = await db.Positions.FindAsync(emp.PositionId);

            store.Update(d =>
            {
                int nextId = d.EmployeeWorkHistory.Count == 0 ? 1 : d.EmployeeWorkHistory.Max(x => x.Id) + 1;
                d.EmployeeWorkHistory.Add(new EmployeeWorkHistoryItem
                {
                    Id = nextId,
                    EmployeeId = emp.EmployeeId,
                    EffectiveDate = dec.EffectiveDate,
                    EventType = $"Quyết định {dec.DecisionType}",
                    DepartmentName = dept?.DepartmentName ?? "",
                    PositionTitle = pos?.PositionTitle ?? "",
                    SalaryGradeStep = $"{emp.SalaryGradeCode} - Bậc {emp.SalaryStepNumber}",
                    OfficialSalary = dec.NewSalary ?? dec.OldSalary ?? 0m,
                    ReferenceCode = dec.DecisionNumber,
                    Note = dec.Reason
                });
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> Reject(int id, string? rejectReason)
        {
            var dec = await _db.RewardDisciplines.FindAsync(id);
            if (dec != null)
            {
                dec.DecisionStatus = "Rejected";
                dec.RejectReason = string.IsNullOrWhiteSpace(rejectReason) ? "Không đạt yêu cầu thẩm định" : rejectReason.Trim();
                await _db.SaveChangesAsync();
                await _audit.LogAsync("DECISION_REJECT", "RewardDisciplines", dec.DecisionNumber, null, dec.RejectReason);
                TempData["Warning"] = $"Đã từ chối quyết định {dec.DecisionNumber}.";
            }
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Print(int id)
        {
            var dec = await _db.RewardDisciplines
                .Include(r => r.Employee).ThenInclude(e => e!.Department)
                .Include(r => r.ApproverEmployee)
                .FirstOrDefaultAsync(r => r.DecisionId == id);
            if (dec == null) return RedirectToAction(nameof(Index));

            ViewBag.Template = _store.Read().PrintTemplates.FirstOrDefault(t => t.TemplateCode == "DECISION") ?? new PrintTemplateItem();
            return View(dec);
        }
    }
}
