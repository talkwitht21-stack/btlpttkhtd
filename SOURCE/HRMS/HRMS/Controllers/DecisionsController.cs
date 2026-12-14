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
    /// Ban hành quyết định nhân sự (Lưu nháp / Trình duyệt -> GĐ NS thẩm định -> Ban GĐ ký nếu cần -> Sinh bản in & Cập nhật hồ sơ),
    /// kết hợp quản lý Phúc lợi, Khen thưởng & Kỷ luật.
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class DecisionsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public DecisionsController(AppDbContext db, ScopeService scope, AuditService audit, NotificationService notify)
        {
            _db = db;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        public async Task<IActionResult> Index()
        {
            var list = await _db.RewardDisciplines
                .Include(r => r.Employee)
                .Include(r => r.ApproverEmployee)
                .OrderByDescending(r => r.DecisionId)
                .ToListAsync();

            ViewBag.Employees = await _db.Employees.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.FullName).ToListAsync();
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").ToListAsync();
            ViewBag.Positions = await _db.Positions.ToListAsync();
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsBoard = _scope.IsBoard;

            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> Create(RewardDiscipline input, string submitAction = "Submit")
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

            var activeContract = await _db.LaborContracts
                .FirstOrDefaultAsync(c => c.EmployeeId == input.EmployeeId && c.ContractType != "Appendix" && c.ContractStatus == "Active");

            input.DecisionNumber = code;
            input.OldSalary = activeContract?.OfficialSalary;
            input.DecisionStatus = submitAction == "Draft" ? "Draft" : "PendingHrDirector";

            _db.RewardDisciplines.Add(input);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("DECISION_CREATE", "RewardDisciplines", code, null, $"{input.DecisionType} - Status={input.DecisionStatus}");
            if (input.DecisionStatus == "PendingHrDirector")
            {
                await _notify.SendAsync("gdnhansu", $"Thẩm định Quyết định nhân sự {code}", input.Reason);
            }

            TempData["Success"] = submitAction == "Draft" ? "Đã lưu bản nháp quyết định." : "Đã gửi quyết định chờ Giám đốc Nhân sự thẩm định.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Approve")]
        public async Task<IActionResult> Approve(int id)
        {
            var dec = await _db.RewardDisciplines.Include(r => r.Employee).FirstOrDefaultAsync(r => r.DecisionId == id);
            if (dec == null) return RedirectToAction(nameof(Index));

            // Quyết định Bổ nhiệm hoặc Điều chỉnh lương >= 30 triệu cần chuyển tiếp Ban Giám đốc ký ban hành
            bool requiresBoard = dec.DecisionType == "Appointment" || (dec.DecisionType == "SalaryAdjustment" && (dec.NewSalary ?? 0) >= 30000000m);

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

            // Áp dụng hiệu lực vào Hồ sơ nhân viên / Hợp đồng
            if (dec.Employee != null)
            {
                if ((dec.DecisionType == "Transfer" || dec.DecisionType == "Appointment") && dec.NewDepartmentId.HasValue)
                {
                    dec.Employee.DepartmentId = dec.NewDepartmentId.Value;
                }
                if ((dec.DecisionType == "Transfer" || dec.DecisionType == "Appointment") && dec.NewPositionId.HasValue)
                {
                    dec.Employee.PositionId = dec.NewPositionId.Value;
                }
                if (dec.DecisionType == "Suspension")
                {
                    dec.Employee.WorkStatus = "Suspended";
                }
                if (dec.DecisionType == "SalaryAdjustment" && dec.NewSalary.HasValue)
                {
                    var contract = await _db.LaborContracts
                        .FirstOrDefaultAsync(c => c.EmployeeId == dec.EmployeeId && c.ContractType != "Appendix" && c.ContractStatus == "Active");
                    if (contract != null && dec.EffectiveDate <= DateTime.Today)
                    {
                        contract.OfficialSalary = dec.NewSalary.Value;
                        contract.InsuranceSalary = Math.Min(dec.NewSalary.Value, 50600000m);
                    }
                }
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("DECISION_ISSUE", "RewardDisciplines", dec.DecisionNumber, null, "Đã ký ban hành quyết định");
            TempData["Success"] = $"Đã ký ban hành quyết định {dec.DecisionNumber} thành công.";
            return RedirectToAction(nameof(Index));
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
                dec.RejectReason = rejectReason ?? "Không đạt yêu cầu thẩm định";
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
            return View(dec);
        }
    }
}
