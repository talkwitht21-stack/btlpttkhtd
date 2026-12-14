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
    /// Quản lý tiêu chí đánh giá KPI và quy trình chấm điểm xếp loại hiệu suất
    /// (Nhân viên tự đánh giá -> Trưởng bộ phận chấm điểm -> Giám đốc Nhân sự chốt xếp loại).
    /// </summary>
    [HasPermission(HrmsModules.Performance, "View")]
    public class PerformanceController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;

        public PerformanceController(AppDbContext db, AppJsonStore store, ScopeService scope, AuditService audit)
        {
            _db = db;
            _store = store;
            _scope = scope;
            _audit = audit;
        }

        public async Task<IActionResult> Index()
        {
            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.AsQueryable());
            var empIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();

            var reviews = await _db.PerformanceReviews
                .Include(r => r.Employee).Include(r => r.ReviewerEmployee)
                .Where(r => empIds.Contains(r.EmployeeId))
                .OrderByDescending(r => r.ReviewId)
                .ToListAsync();

            ViewBag.Criterias = _store.Read().Criterias;
            ViewBag.Employees = await empQuery.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.FullName).ToListAsync();
            ViewBag.MyEmployeeId = _scope.CurrentEmployeeId;
            ViewBag.IsManager = _scope.IsDeptManager || _scope.IsHrDirector;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            return View(reviews);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Performance, "Create")]
        public IActionResult AddCriteria(string code, string name, int weightPercent, string description)
        {
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name) || weightPercent < 1 || weightPercent > 100)
            {
                TempData["Error"] = "Mã, tên tiêu chí và trọng số (1-100%) không hợp lệ.";
                return RedirectToAction(nameof(Index));
            }

            _store.Update(d =>
            {
                int id = d.Criterias.Count == 0 ? 1 : d.Criterias.Max(c => c.Id) + 1;
                d.Criterias.Add(new EvaluationCriteriaItem { Id = id, Code = code.Trim().ToUpper(), Name = name.Trim(), WeightPercent = weightPercent, Description = description ?? "" });
            });
            TempData["Success"] = "Đã thêm tiêu chí đánh giá KPI.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Tạo phiếu đánh giá kỳ mới và ghi nhận kết quả tự đánh giá của nhân viên.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SelfReview(string periodName, decimal selfScore)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue || selfScore < 0 || selfScore > 100 || string.IsNullOrWhiteSpace(periodName))
            {
                TempData["Error"] = "Điểm tự đánh giá phải trong khoảng 0 - 100 và phải có kỳ đánh giá.";
                return RedirectToAction(nameof(Index));
            }

            var emp = await _db.Employees.Include(e => e.Department).FirstAsync(e => e.EmployeeId == empId.Value);
            _db.PerformanceReviews.Add(new PerformanceReview
            {
                EmployeeId = emp.EmployeeId,
                ReviewerEmployeeId = emp.Department?.ManagerEmployeeId,
                ReviewPeriodName = periodName.Trim(),
                SelfScore = selfScore,
                KpiScore = selfScore,
                PerformanceGrade = GradeOf(selfScore),
                ReviewStatus = "SelfReview"
            });
            await _db.SaveChangesAsync();
            await _audit.LogAsync("KPI_SELF_REVIEW", "PerformanceReviews", emp.EmployeeCode, null, $"{periodName}: {selfScore}");
            TempData["Success"] = "Đã gửi phiếu tự đánh giá hiệu suất.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Performance, "Edit")]
        public async Task<IActionResult> ManagerScore(int reviewId, decimal kpiScore, string? comments)
        {
            var r = await _db.PerformanceReviews.FindAsync(reviewId);
            if (r == null || kpiScore < 0 || kpiScore > 100) { TempData["Error"] = "Điểm KPI phải trong khoảng 0 - 100."; return RedirectToAction(nameof(Index)); }
            if (r.EmployeeId == _scope.CurrentEmployeeId) { TempData["Error"] = "Không được tự chấm điểm chính thức cho bản thân."; return RedirectToAction(nameof(Index)); }

            r.KpiScore = kpiScore;
            r.PerformanceGrade = GradeOf(kpiScore);
            r.Comments = comments;
            r.ReviewerEmployeeId = _scope.CurrentEmployeeId;
            r.ReviewStatus = "ManagerReviewed";
            await _db.SaveChangesAsync();
            await _audit.LogAsync("KPI_MANAGER_SCORE", "PerformanceReviews", reviewId.ToString(), null, $"KPI={kpiScore}");
            TempData["Success"] = "Đã lưu điểm KPI của quản lý.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Performance, "Approve")]
        public async Task<IActionResult> Finalize(int reviewId)
        {
            var r = await _db.PerformanceReviews.FindAsync(reviewId);
            if (r != null && r.ReviewStatus == "ManagerReviewed")
            {
                r.ReviewStatus = "Finalized";
                await _db.SaveChangesAsync();
                await _audit.LogAsync("KPI_FINALIZE", "PerformanceReviews", reviewId.ToString(), "ManagerReviewed", $"Finalized - Hạng {r.PerformanceGrade}");
                TempData["Success"] = $"Đã chốt xếp loại hiệu suất hạng {r.PerformanceGrade}.";
            }
            return RedirectToAction(nameof(Index));
        }

        private static string GradeOf(decimal s) => s >= 90 ? "A" : s >= 80 ? "B" : s >= 65 ? "C" : "D";
    }
}
