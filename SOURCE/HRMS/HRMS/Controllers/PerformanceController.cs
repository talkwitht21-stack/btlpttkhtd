using System.Text.Json;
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
    /// Quản lý bộ tiêu chí KPI theo phòng ban/chức danh, giao chỉ tiêu hàng loạt,
    /// chấm điểm theo trọng số từng tiêu chí và liên thông hệ số xếp loại sang Tiền lương &amp; Khen thưởng.
    /// </summary>
    [HasPermission(HrmsModules.Performance, "View")]
    public class PerformanceController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public PerformanceController(AppDbContext db, AppJsonStore store, ScopeService scope, AuditService audit, NotificationService notify)
        {
            _db = db;
            _store = store;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        public async Task<IActionResult> Index()
        {
            var empQuery = await _scope.ApplyEmployeeScopeAsync(
                _db.Employees.Include(e => e.Department).Include(e => e.Position).AsQueryable());
            var empIds = await empQuery.Select(e => e.EmployeeId).ToListAsync();

            var reviews = await _db.PerformanceReviews
                .Include(r => r.Employee).ThenInclude(e => e!.Department)
                .Include(r => r.ReviewerEmployee)
                .Where(r => empIds.Contains(r.EmployeeId))
                .OrderByDescending(r => r.ReviewId)
                .ToListAsync();

            var storeData = _store.Read();
            var criterias = storeData.Criterias;
            var groupTotals = criterias
                .GroupBy(c => string.IsNullOrWhiteSpace(c.TargetGroup) ? "Toàn công ty" : c.TargetGroup)
                .Select(g => new { Group = g.Key, TotalWeight = g.Sum(x => x.WeightPercent) })
                .ToList();

            ViewBag.Criterias = criterias;
            ViewBag.CriteriaGroupsSummary = groupTotals.Select(g => $"{g.Group}: {g.TotalWeight}%").ToList();
            ViewBag.CompanyWeightTotal = criterias.Where(c => !c.DepartmentId.HasValue && !c.PositionId.HasValue).Sum(c => c.WeightPercent);
            ViewBag.Employees = await empQuery.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.FullName).ToListAsync();
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").OrderBy(d => d.DepartmentName).ToListAsync();
            ViewBag.Positions = await _db.Positions.OrderBy(p => p.PositionTitle).ToListAsync();
            ViewBag.MyEmployeeId = _scope.CurrentEmployeeId;
            ViewBag.IsManager = _scope.IsDeptManager || _scope.IsHrDirector;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.CanManageKpi = _scope.HasPermission(HrmsModules.Performance, "Edit") || _scope.IsHrDirector;
            ViewBag.KpiTargetBasePay = storeData.Parameters.KpiTargetBasePay;
            return View(reviews);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Performance, "Create")]
        public async Task<IActionResult> AddCriteria(string code, string name, int weightPercent, string? description, int? departmentId = null, int? positionId = null)
        {
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name) || weightPercent < 1 || weightPercent > 100)
            {
                TempData["Error"] = "Mã, tên tiêu chí và trọng số (1–100%) không hợp lệ.";
                return RedirectToAction(nameof(Index));
            }

            string targetGroup = "Toàn công ty";
            if (positionId.HasValue)
            {
                var pos = await _db.Positions.FindAsync(positionId.Value);
                if (pos != null) targetGroup = $"Chức danh: {pos.PositionTitle}";
            }
            else if (departmentId.HasValue)
            {
                var dept = await _db.Departments.FindAsync(departmentId.Value);
                if (dept != null) targetGroup = $"Đơn vị: {dept.DepartmentName}";
            }

            _store.Update(d =>
            {
                int id = d.Criterias.Count == 0 ? 1 : d.Criterias.Max(c => c.Id) + 1;
                d.Criterias.Add(new EvaluationCriteriaItem
                {
                    Id = id,
                    Code = code.Trim().ToUpperInvariant(),
                    Name = name.Trim(),
                    TargetGroup = targetGroup,
                    DepartmentId = departmentId,
                    PositionId = positionId,
                    WeightPercent = weightPercent,
                    Description = description?.Trim() ?? ""
                });
            });

            await _audit.LogAsync("KPI_CRITERIA_ADD", "EvaluationCriterias", code.Trim().ToUpperInvariant(), null, $"{targetGroup} - {weightPercent}%");
            TempData["Success"] = $"Đã thêm tiêu chí đánh giá KPI cho nhóm [{targetGroup}].";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Giao phiếu đánh giá KPI hàng loạt cho toàn công ty hoặc theo phòng ban trong kỳ.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Performance, "Edit")]
        public async Task<IActionResult> BatchAssignPeriod(string periodName, int? departmentId)
        {
            string cleanPeriod = (periodName ?? "").Trim();
            if (string.IsNullOrWhiteSpace(cleanPeriod))
            {
                TempData["Error"] = "Vui lòng nhập tên kỳ đánh giá.";
                return RedirectToAction(nameof(Index));
            }

            var empQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.Include(e => e.Department).Where(e => e.WorkStatus != "Resigned"));
            if (departmentId.HasValue)
            {
                empQuery = empQuery.Where(e => e.DepartmentId == departmentId.Value);
            }

            var targetEmps = await empQuery.ToListAsync();
            var existingEmpIds = await _db.PerformanceReviews
                .Where(r => r.ReviewPeriodName == cleanPeriod)
                .Select(r => r.EmployeeId)
                .ToListAsync();

            var allCriteria = _store.Read().Criterias;
            int created = 0;

            foreach (var emp in targetEmps)
            {
                if (existingEmpIds.Contains(emp.EmployeeId)) continue;
                var matchedCriteria = SelectCriteriaForEmployee(allCriteria, emp.DepartmentId, emp.PositionId);
                var breakdown = matchedCriteria.Select(c => new KpiCriteriaScoreDto
                {
                    CriteriaId = c.Id,
                    Code = c.Code,
                    Name = c.Name,
                    WeightPercent = c.WeightPercent,
                    SelfScore = 0m,
                    ManagerScore = 0m
                }).ToList();

                _db.PerformanceReviews.Add(new PerformanceReview
                {
                    EmployeeId = emp.EmployeeId,
                    ReviewerEmployeeId = emp.Department?.ManagerEmployeeId,
                    ReviewPeriodName = cleanPeriod,
                    SelfScore = null,
                    KpiScore = 0m,
                    PerformanceGrade = "B",
                    PerformanceMultiplier = 1.00m,
                    CriteriaBreakdownJson = JsonSerializer.Serialize(breakdown),
                    ReviewStatus = "SelfReview"
                });
                created++;
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("KPI_BATCH_ASSIGN", "PerformanceReviews", cleanPeriod, null, $"Giao {created} phiếu đánh giá");
            TempData["Success"] = created > 0
                ? $"Đã giao phiếu đánh giá KPI kỳ {cleanPeriod} cho {created} nhân sự."
                : $"Toàn bộ nhân sự trong phạm vi đã có phiếu đánh giá cho kỳ {cleanPeriod}.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Tạo hoặc cập nhật kết quả tự đánh giá của nhân viên (hỗ trợ chấm từng tiêu chí theo trọng số).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SelfReview(string periodName, decimal selfScore, int? reviewId = null, int[]? criteriaIds = null, decimal[]? criteriaScores = null)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue || string.IsNullOrWhiteSpace(periodName))
            {
                TempData["Error"] = "Phiên đăng nhập không gắn hồ sơ nhân viên hoặc thiếu kỳ đánh giá.";
                return RedirectToAction(nameof(Index));
            }

            var emp = await _db.Employees.Include(e => e.Department).FirstAsync(e => e.EmployeeId == empId.Value);
            var matchedCriteria = SelectCriteriaForEmployee(_store.Read().Criterias, emp.DepartmentId, emp.PositionId);
            decimal computedSelf = selfScore;
            string? breakdownJson = null;

            if (criteriaIds != null && criteriaScores != null && criteriaIds.Length > 0 && criteriaIds.Length == criteriaScores.Length)
            {
                var breakdown = new List<KpiCriteriaScoreDto>();
                decimal weightedSum = 0m;
                int weightSum = 0;

                for (int i = 0; i < criteriaIds.Length; i++)
                {
                    var crit = matchedCriteria.FirstOrDefault(c => c.Id == criteriaIds[i])
                               ?? _store.Read().Criterias.FirstOrDefault(c => c.Id == criteriaIds[i]);
                    if (crit == null) continue;
                    decimal s = Math.Clamp(criteriaScores[i], 0m, 100m);
                    weightedSum += s * crit.WeightPercent;
                    weightSum += crit.WeightPercent;
                    breakdown.Add(new KpiCriteriaScoreDto
                    {
                        CriteriaId = crit.Id,
                        Code = crit.Code,
                        Name = crit.Name,
                        WeightPercent = crit.WeightPercent,
                        SelfScore = s,
                        ManagerScore = s
                    });
                }

                if (weightSum > 0)
                {
                    computedSelf = Math.Round(weightedSum / weightSum, 2);
                    breakdownJson = JsonSerializer.Serialize(breakdown);
                }
            }

            if (computedSelf < 0 || computedSelf > 100)
            {
                TempData["Error"] = "Điểm tự đánh giá phải trong khoảng 0 - 100.";
                return RedirectToAction(nameof(Index));
            }

            PerformanceReview? existing = reviewId.HasValue
                ? await _db.PerformanceReviews.FirstOrDefaultAsync(r => r.ReviewId == reviewId.Value && r.EmployeeId == emp.EmployeeId)
                : await _db.PerformanceReviews.FirstOrDefaultAsync(r => r.EmployeeId == emp.EmployeeId && r.ReviewPeriodName == periodName.Trim() && r.ReviewStatus == "SelfReview");

            string grade = GradeOf(computedSelf);
            decimal mult = MultiplierOf(grade);

            if (existing != null)
            {
                existing.SelfScore = computedSelf;
                existing.KpiScore = computedSelf;
                existing.PerformanceGrade = grade;
                existing.PerformanceMultiplier = mult;
                if (breakdownJson != null) existing.CriteriaBreakdownJson = breakdownJson;
            }
            else
            {
                if (breakdownJson == null && matchedCriteria.Count > 0)
                {
                    breakdownJson = JsonSerializer.Serialize(matchedCriteria.Select(c => new KpiCriteriaScoreDto
                    {
                        CriteriaId = c.Id,
                        Code = c.Code,
                        Name = c.Name,
                        WeightPercent = c.WeightPercent,
                        SelfScore = computedSelf,
                        ManagerScore = computedSelf
                    }));
                }

                _db.PerformanceReviews.Add(new PerformanceReview
                {
                    EmployeeId = emp.EmployeeId,
                    ReviewerEmployeeId = emp.Department?.ManagerEmployeeId,
                    ReviewPeriodName = periodName.Trim(),
                    SelfScore = computedSelf,
                    KpiScore = computedSelf,
                    PerformanceGrade = grade,
                    PerformanceMultiplier = mult,
                    CriteriaBreakdownJson = breakdownJson,
                    ReviewStatus = "SelfReview"
                });
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("KPI_SELF_REVIEW", "PerformanceReviews", emp.EmployeeCode, null, $"{periodName}: {computedSelf}");
            TempData["Success"] = $"Đã gửi phiếu tự đánh giá hiệu suất ({computedSelf} điểm — dự kiến Hạng {grade}).";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Performance, "Edit")]
        public async Task<IActionResult> ManagerScore(
            int reviewId,
            decimal kpiScore,
            string? comments,
            string? actionRecommendation = null,
            int[]? criteriaIds = null,
            decimal[]? criteriaMgrScores = null)
        {
            var r = await _db.PerformanceReviews.Include(x => x.Employee).FirstOrDefaultAsync(x => x.ReviewId == reviewId);
            if (r == null)
            {
                TempData["Error"] = "Không tìm thấy phiếu đánh giá KPI.";
                return RedirectToAction(nameof(Index));
            }

            if (r.EmployeeId == _scope.CurrentEmployeeId)
            {
                TempData["Error"] = "Không được tự chấm điểm chính thức cho bản thân.";
                return RedirectToAction(nameof(Index));
            }

            decimal computedScore = kpiScore;
            if (criteriaIds != null && criteriaMgrScores != null && criteriaIds.Length > 0 && criteriaIds.Length == criteriaMgrScores.Length)
            {
                var existingList = string.IsNullOrWhiteSpace(r.CriteriaBreakdownJson)
                    ? new List<KpiCriteriaScoreDto>()
                    : (JsonSerializer.Deserialize<List<KpiCriteriaScoreDto>>(r.CriteriaBreakdownJson) ?? new List<KpiCriteriaScoreDto>());
                var allCriterias = _store.Read().Criterias;
                decimal wSum = 0m;
                int wTotal = 0;

                for (int i = 0; i < criteriaIds.Length; i++)
                {
                    var item = existingList.FirstOrDefault(x => x.CriteriaId == criteriaIds[i]);
                    var crit = allCriterias.FirstOrDefault(c => c.Id == criteriaIds[i]);
                    int w = item?.WeightPercent ?? crit?.WeightPercent ?? 25;
                    decimal s = Math.Clamp(criteriaMgrScores[i], 0m, 100m);

                    if (item != null)
                    {
                        item.ManagerScore = s;
                    }
                    else if (crit != null)
                    {
                        existingList.Add(new KpiCriteriaScoreDto
                        {
                            CriteriaId = crit.Id,
                            Code = crit.Code,
                            Name = crit.Name,
                            WeightPercent = w,
                            SelfScore = r.SelfScore ?? s,
                            ManagerScore = s
                        });
                    }
                    wSum += s * w;
                    wTotal += w;
                }

                if (wTotal > 0)
                {
                    computedScore = Math.Round(wSum / wTotal, 2);
                    r.CriteriaBreakdownJson = JsonSerializer.Serialize(existingList);
                }
            }

            if (computedScore < 0 || computedScore > 100)
            {
                TempData["Error"] = "Điểm KPI phải trong khoảng 0 - 100.";
                return RedirectToAction(nameof(Index));
            }

            string grade = GradeOf(computedScore);
            decimal mult = MultiplierOf(grade);

            r.KpiScore = computedScore;
            r.PerformanceGrade = grade;
            r.PerformanceMultiplier = mult;
            r.Comments = comments?.Trim();
            r.ActionRecommendation = !string.IsNullOrWhiteSpace(actionRecommendation)
                ? actionRecommendation.Trim()
                : DefaultRecommendationOf(grade);
            r.ReviewerEmployeeId = _scope.CurrentEmployeeId;
            r.ReviewStatus = "ManagerReviewed";

            await _db.SaveChangesAsync();
            await _audit.LogAsync("KPI_MANAGER_SCORE", "PerformanceReviews", reviewId.ToString(), null, $"KPI={computedScore}; Grade={grade}; Mult={mult}");
            TempData["Success"] = $"Đã lưu điểm KPI ({computedScore} điểm — Hạng {grade}, Hệ số lương hiệu quả {mult:N2}x).";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Performance, "Approve")]
        public async Task<IActionResult> Finalize(int reviewId)
        {
            var r = await _db.PerformanceReviews.Include(x => x.Employee).FirstOrDefaultAsync(x => x.ReviewId == reviewId);
            if (r != null && r.ReviewStatus == "ManagerReviewed")
            {
                r.PerformanceGrade = GradeOf(r.KpiScore);
                r.PerformanceMultiplier = MultiplierOf(r.PerformanceGrade);
                if (string.IsNullOrWhiteSpace(r.ActionRecommendation))
                {
                    r.ActionRecommendation = DefaultRecommendationOf(r.PerformanceGrade);
                }
                r.ReviewStatus = "Finalized";
                await _db.SaveChangesAsync();

                var account = await _db.UserAccounts.FirstOrDefaultAsync(u => u.EmployeeId == r.EmployeeId);
                if (account != null)
                {
                    await _notify.SendAsync(
                        account.Username,
                        $"Kết quả đánh giá KPI kỳ {r.ReviewPeriodName}: Hạng {r.PerformanceGrade}",
                        $"Điểm KPI chính thức: {r.KpiScore} điểm. Hệ số lương hiệu quả áp dụng: {r.PerformanceMultiplier:N2}x.");
                }

                await _audit.LogAsync("KPI_FINALIZE", "PerformanceReviews", reviewId.ToString(), "ManagerReviewed", $"Finalized - Hạng {r.PerformanceGrade} ({r.PerformanceMultiplier:N2}x)");
                TempData["Success"] = $"Đã chốt xếp loại hiệu suất Hạng {r.PerformanceGrade} (Hệ số lương hiệu quả {r.PerformanceMultiplier:N2}x — Tự động liên thông sang Tính lương).";
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Tạo dự thảo Quyết định khen thưởng liên thông từ phiếu đánh giá KPI xếp loại A đã chốt.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Performance, "Edit")]
        public async Task<IActionResult> CreateRewardFromKpi(int reviewId)
        {
            var r = await _db.PerformanceReviews.Include(x => x.Employee).FirstOrDefaultAsync(x => x.ReviewId == reviewId);
            if (r == null || r.ReviewStatus != "Finalized")
            {
                TempData["Error"] = "Chỉ tạo đề xuất khen thưởng từ phiếu KPI đã chốt xếp loại.";
                return RedirectToAction(nameof(Index));
            }

            string decNo = $"QD-KPI-{r.ReviewId}-{DateTime.Now:MMdd}";
            if (await _db.RewardDisciplines.AnyAsync(d => d.DecisionNumber == decNo))
            {
                TempData["Warning"] = $"Đã tồn tại đề xuất khen thưởng {decNo} cho phiếu KPI này.";
                return RedirectToAction(nameof(Index));
            }

            decimal basePay = _store.Read().Parameters.KpiTargetBasePay;
            decimal rewardAmt = Math.Round(basePay * Math.Max(1.0m, r.PerformanceMultiplier), 0, MidpointRounding.AwayFromZero);

            _db.RewardDisciplines.Add(new RewardDiscipline
            {
                DecisionNumber = decNo,
                EmployeeId = r.EmployeeId,
                ProposedByEmployeeId = _scope.CurrentEmployeeId,
                DecisionType = "Reward",
                Amount = rewardAmt,
                EffectiveDate = DateTime.Today,
                IsTaxable = true,
                Reason = $"Khen thưởng thành tích xuất sắc theo kết quả KPI kỳ {r.ReviewPeriodName} ({r.KpiScore} điểm - Hạng {r.PerformanceGrade})",
                DecisionStatus = "PendingHrDirector"
            });

            await _db.SaveChangesAsync();
            await _audit.LogAsync("KPI_TO_REWARD", "RewardDisciplines", decNo, null, $"Employee={r.Employee?.EmployeeCode}; Amount={rewardAmt:N0}");
            await _notify.SendAsync("gdnhansu", $"Đề xuất khen thưởng theo KPI {decNo}", $"Đề xuất thưởng {rewardAmt:N0} VND cho {r.Employee?.FullName} (KPI Hạng {r.PerformanceGrade}).");
            TempData["Success"] = $"Đã tạo đề xuất quyết định khen thưởng {decNo} ({rewardAmt:N0} VND) chuyển Giám đốc Nhân sự duyệt tại phân hệ Quyết định nhân sự.";
            return RedirectToAction(nameof(Index));
        }

        private static List<EvaluationCriteriaItem> SelectCriteriaForEmployee(List<EvaluationCriteriaItem> all, int deptId, int posId)
        {
            var specific = all.Where(c => c.PositionId == posId || c.DepartmentId == deptId).ToList();
            var general = all.Where(c => !c.PositionId.HasValue && !c.DepartmentId.HasValue).ToList();
            return specific.Count > 0 ? general.Concat(specific).ToList() : all;
        }

        private static string GradeOf(decimal s) => s >= 90 ? "A" : s >= 80 ? "B" : s >= 65 ? "C" : "D";

        private static decimal MultiplierOf(string grade) => grade switch
        {
            "A" => 1.20m,
            "B" => 1.00m,
            "C" => 0.85m,
            _ => 0.00m
        };

        private static string DefaultRecommendationOf(string grade) => grade switch
        {
            "A" => "Đề xuất khen thưởng & xem xét nâng bậc lương",
            "B" => "Hoàn thành tốt, hưởng 100% lương hiệu quả",
            "C" => "Cần kèm cặp cải thiện năng suất (hưởng 85%)",
            _ => "Đưa vào kế hoạch đào tạo lại / xem xét bố trí vị trí"
        };
    }
}
