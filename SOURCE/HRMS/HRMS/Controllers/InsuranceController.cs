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
    /// Quản lý Bảo hiểm xã hội: Sổ BHXH &amp; thẻ BHYT, biến động bảo hiểm hàng tháng,
    /// tách chi tiết trích nộp 3 quỹ (BHXH, BHYT, BHTN = 32%), đối soát Kế toán và giải quyết chế độ.
    /// </summary>
    [HasPermission(HrmsModules.Insurance, "View")]
    public class InsuranceController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public InsuranceController(
            AppDbContext db,
            AppJsonStore store,
            EncryptionService enc,
            ScopeService scope,
            AuditService audit,
            NotificationService notify)
        {
            _db = db;
            _store = store;
            _enc = enc;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        public class ContributionRow
        {
            public Employee Employee { get; set; } = null!;
            public decimal BaseSalary { get; set; }
            public decimal EmployerBhxhAmount { get; set; }
            public decimal EmployerBhytAmount { get; set; }
            public decimal EmployerBhtnAmount { get; set; }
            public decimal EmployerAmount { get; set; }
            public decimal EmployeeBhxhAmount { get; set; }
            public decimal EmployeeBhytAmount { get; set; }
            public decimal EmployeeBhtnAmount { get; set; }
            public decimal EmployeeAmount { get; set; }
            public decimal TotalAmount => EmployerAmount + EmployeeAmount;
            public string StatusNote { get; set; } = "";
        }

        // ==================== BIẾN ĐỘNG & TRÍCH NỘP 3 QUỸ BHXH ====================
        [HttpGet]
        public async Task<IActionResult> Adjustments(int? month, int? year)
        {
            int m = month ?? 12;
            int y = year ?? 2026;
            string periodKey = $"{y}-{m:D2}";

            var adjustments = await _db.InsuranceAdjustments
                .Include(a => a.InsuranceProfile).ThenInclude(p => p!.Employee)
                .Where(a => a.PeriodMonth == m && a.PeriodYear == y)
                .OrderBy(a => a.ChangeType)
                .ToListAsync();

            var storeData = _store.Read();
            var prm = storeData.Parameters;
            bool isPeriodFinalized = storeData.FinalizedInsurancePeriods.Contains(periodKey) ||
                                     (adjustments.Count > 0 && adjustments.All(a => a.AdjustmentStatus == "Finalized"));
            bool isAccountantReconciled = storeData.AccountantReconciledInsurancePeriods.Contains(periodKey);
            bool isPayrollLocked = await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == m && p.PeriodYear == y && p.PayrollStatus == "Locked");

            DateTime start = new(y, m, 1);
            DateTime end = start.AddMonths(1).AddDays(-1);
            var missingProfileEmployees = await _db.Employees
                .Include(e => e.InsuranceProfile)
                .Include(e => e.LaborContracts)
                .Where(e => e.WorkStatus == "Active" &&
                            e.LaborContracts.Any(c => c.ContractType != "Probation" && c.ContractStatus == "Active") &&
                            (e.InsuranceProfile == null ||
                             e.InsuranceProfile.SocialInsuranceNumber.Length != 10 ||
                             string.IsNullOrEmpty(e.InsuranceProfile.HospitalCode)))
                .ToListAsync();

            var activeOfficialEmps = await _db.Employees
                .Include(e => e.InsuranceProfile)
                .Include(e => e.LaborContracts)
                .Where(e => e.WorkStatus != "Resigned" && e.WorkStatus != "Probation" && e.HireDate <= end)
                .OrderBy(e => e.EmployeeCode)
                .ToListAsync();

            var contribRows = new List<ContributionRow>();
            foreach (var emp in activeOfficialEmps)
            {
                var adj = emp.InsuranceProfile != null
                    ? adjustments.FirstOrDefault(a => a.InsuranceProfileId == emp.InsuranceProfile.InsuranceProfileId)
                    : null;

                if (adj != null && (adj.ChangeType == "Suspend" || adj.ChangeType == "Decrease"))
                {
                    contribRows.Add(new ContributionRow
                    {
                        Employee = emp,
                        StatusNote = adj.ChangeType == "Suspend" ? "Tạm dừng đóng (Nghỉ >= 14 ngày)" : "Đã báo giảm"
                    });
                    continue;
                }

                var contract = emp.LaborContracts.Where(c => c.ContractType != "Probation").OrderByDescending(c => c.StartDate).FirstOrDefault();
                decimal baseSal = Math.Min(adj?.InsuranceSalaryBase ?? contract?.InsuranceSalary ?? 0m, prm.BhxhMaxCeiling);

                decimal erBhxh = Math.Round(baseSal * (prm.EmployerBhxhRate / 100m), 0, MidpointRounding.AwayFromZero);
                decimal erBhyt = Math.Round(baseSal * (prm.EmployerBhytRate / 100m), 0, MidpointRounding.AwayFromZero);
                decimal erBhtn = Math.Round(baseSal * (prm.EmployerBhtnRate / 100m), 0, MidpointRounding.AwayFromZero);

                decimal eeBhxh = Math.Round(baseSal * (prm.EmployeeBhxhRate / 100m), 0, MidpointRounding.AwayFromZero);
                decimal eeBhyt = Math.Round(baseSal * (prm.EmployeeBhytRate / 100m), 0, MidpointRounding.AwayFromZero);
                decimal eeBhtn = Math.Round(baseSal * (prm.EmployeeBhtnRate / 100m), 0, MidpointRounding.AwayFromZero);

                contribRows.Add(new ContributionRow
                {
                    Employee = emp,
                    BaseSalary = baseSal,
                    EmployerBhxhAmount = erBhxh,
                    EmployerBhytAmount = erBhyt,
                    EmployerBhtnAmount = erBhtn,
                    EmployerAmount = erBhxh + erBhyt + erBhtn,
                    EmployeeBhxhAmount = eeBhxh,
                    EmployeeBhytAmount = eeBhyt,
                    EmployeeBhtnAmount = eeBhtn,
                    EmployeeAmount = eeBhxh + eeBhyt + eeBhtn,
                    StatusNote = adj != null ? $"Theo biến động {adj.ChangeType}" : "Đóng định kỳ 3 quỹ (32%)"
                });
            }

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.Params = prm;
            ViewBag.IsFinalized = isPeriodFinalized;
            ViewBag.IsAccountantReconciled = isAccountantReconciled;
            ViewBag.IsPayrollLocked = isPayrollLocked;
            ViewBag.MissingProfileEmployees = missingProfileEmployees;
            ViewBag.Contributions = contribRows;
            ViewBag.AllProfiles = await _db.InsuranceProfiles.Include(p => p.Employee).ToListAsync();
            ViewBag.CanEdit = (_scope.IsCbRole || _scope.IsHrDirector || _scope.IsHrRole) && !isPeriodFinalized && !isPayrollLocked;
            ViewBag.CanApprove = _scope.IsHrDirector && !isPayrollLocked;
            ViewBag.CanAccountantReconcile = (_scope.IsAccountant || _scope.IsHrDirector) && isPeriodFinalized && !isAccountantReconciled;

            return View(adjustments);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Create")]
        public async Task<IActionResult> ScanFluctuations(int month, int year)
        {
            if (await IsPeriodLockedOrFinalizedAsync(month, year))
            {
                TempData["Error"] = $"Kỳ bảo hiểm {month:D2}/{year} đã chốt hoặc kỳ lương đã khóa sổ.";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            var prm = _store.Read().Parameters;
            DateTime start = new(year, month, 1);
            DateTime end = start.AddMonths(1).AddDays(-1);

            var employees = await _db.Employees
                .Include(e => e.InsuranceProfile)
                .Include(e => e.LaborContracts)
                .ToListAsync();

            var leavesInMonth = await _db.LeaveRequests
                .Where(l => l.RequestStatus == "Approved" &&
                            (l.RequestType == "UnpaidLeave" || l.RequestType == "SickLeave" || l.RequestType == "MaternityLeave") &&
                            l.FromDate <= end && l.ToDate >= start)
                .ToListAsync();

            var salaryDecisions = await _db.RewardDisciplines
                .Where(r => r.DecisionStatus == "Approved" &&
                            (r.DecisionType == "SalaryAdjustment" || r.DecisionType == "GradePromotion") &&
                            r.EffectiveDate >= start && r.EffectiveDate <= end)
                .ToListAsync();

            int detected = 0;
            foreach (var emp in employees)
            {
                if (emp.InsuranceProfile == null) continue;

                var officialContract = emp.LaborContracts
                    .Where(c => c.ContractType != "Probation" && c.ContractType != "Appendix")
                    .OrderByDescending(c => c.StartDate)
                    .FirstOrDefault();

                if (officialContract == null) continue;

                string? changeType = null;
                string? note = null;
                decimal rawBase = officialContract.InsuranceSalary > 0 ? officialContract.InsuranceSalary : officialContract.OfficialSalary;

                if (emp.WorkStatus == "Resigned" && officialContract.EndDate.HasValue &&
                    officialContract.EndDate.Value >= start && officialContract.EndDate.Value <= end)
                {
                    changeType = "Decrease";
                    note = "Báo giảm lao động chấm dứt HĐLĐ trong tháng";
                }
                else if (leavesInMonth.Where(l => l.EmployeeId == emp.EmployeeId).Sum(l => l.TotalDays) >= 14m)
                {
                    changeType = "Suspend";
                    note = "Tạm dừng đóng BHXH do nghỉ >= 14 ngày làm việc trong tháng";
                }
                else if (officialContract.StartDate >= start && officialContract.StartDate <= end)
                {
                    changeType = "Increase";
                    note = $"Báo tăng mới theo HĐLĐ {officialContract.ContractNumber}";
                }
                else
                {
                    var salDec = salaryDecisions.FirstOrDefault(s => s.EmployeeId == emp.EmployeeId);
                    if (salDec != null && salDec.NewSalary.HasValue)
                    {
                        changeType = "Adjust";
                        rawBase = salDec.NewSalary.Value;
                        note = $"Điều chỉnh mức đóng theo Quyết định {salDec.DecisionNumber}";
                    }
                }

                if (changeType == null) continue;

                if (rawBase < prm.RegionalMinWage)
                {
                    TempData["Error"] = $"Mức lương đóng BHXH của {emp.EmployeeCode} ({rawBase:N0}) thấp hơn mức lương tối thiểu vùng quy định.";
                    return RedirectToAction(nameof(Adjustments), new { month, year });
                }

                decimal cappedBase = Math.Min(rawBase, prm.BhxhMaxCeiling);

                var existing = await _db.InsuranceAdjustments.FirstOrDefaultAsync(a =>
                    a.InsuranceProfileId == emp.InsuranceProfile.InsuranceProfileId &&
                    a.PeriodMonth == month && a.PeriodYear == year);

                if (existing == null)
                {
                    _db.InsuranceAdjustments.Add(new InsuranceAdjustment
                    {
                        InsuranceProfileId = emp.InsuranceProfile.InsuranceProfileId,
                        PeriodMonth = month,
                        PeriodYear = year,
                        ChangeType = changeType,
                        InsuranceSalaryBase = cappedBase,
                        EmployerRate = prm.EmployerInsuranceRate,
                        EmployeeRate = prm.EmployeeInsuranceRate,
                        Note = note,
                        AdjustmentStatus = "Draft"
                    });
                    detected++;
                }
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("BHXH_AUTO_SCAN", "InsuranceAdjustments", $"{month:D2}/{year}", null, $"Quét tự động phát hiện {detected} biến động mới");
            TempData["Success"] = $"Đã quét tự động dữ liệu tháng {month:D2}/{year} và phân loại {detected} biến động bảo hiểm mới.";
            return RedirectToAction(nameof(Adjustments), new { month, year });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Edit")]
        public async Task<IActionResult> AddManual(int month, int year, int insuranceProfileId, string changeType, decimal insuranceSalaryBase, string? note)
        {
            if (await IsPeriodLockedOrFinalizedAsync(month, year))
            {
                TempData["Error"] = "Danh sách kỳ này đã chốt, không thể chỉnh sửa.";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            var profile = await _db.InsuranceProfiles.Include(p => p.Employee).FirstOrDefaultAsync(p => p.InsuranceProfileId == insuranceProfileId);
            if (profile == null) return RedirectToAction(nameof(Adjustments), new { month, year });

            var prm = _store.Read().Parameters;
            if (insuranceSalaryBase < prm.RegionalMinWage)
            {
                TempData["Error"] = $"Mức lương đóng BHXH của {profile.Employee?.EmployeeCode} ({insuranceSalaryBase:N0}) thấp hơn mức lương tối thiểu vùng quy định.";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            decimal capped = Math.Min(insuranceSalaryBase, prm.BhxhMaxCeiling);
            var existing = await _db.InsuranceAdjustments.FirstOrDefaultAsync(a =>
                a.InsuranceProfileId == insuranceProfileId && a.PeriodMonth == month && a.PeriodYear == year);

            if (existing == null)
            {
                _db.InsuranceAdjustments.Add(new InsuranceAdjustment
                {
                    InsuranceProfileId = insuranceProfileId,
                    PeriodMonth = month,
                    PeriodYear = year,
                    ChangeType = changeType,
                    InsuranceSalaryBase = capped,
                    EmployerRate = prm.EmployerInsuranceRate,
                    EmployeeRate = prm.EmployeeInsuranceRate,
                    IsManual = true,
                    Note = string.IsNullOrWhiteSpace(note) ? "Bổ sung thủ công" : note.Trim(),
                    AdjustmentStatus = "Draft"
                });
            }
            else
            {
                existing.ChangeType = changeType;
                existing.InsuranceSalaryBase = capped;
                existing.IsManual = true;
                existing.Note = string.IsNullOrWhiteSpace(note) ? existing.Note : note.Trim();
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("BHXH_MANUAL_ADD", "InsuranceAdjustments", $"{month:D2}/{year}", null, $"Profile={insuranceProfileId}; Type={changeType}; Base={capped:N0}");
            TempData["Success"] = "Đã cập nhật biến động bảo hiểm thủ công.";
            return RedirectToAction(nameof(Adjustments), new { month, year });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Edit")]
        public async Task<IActionResult> RemoveItem(int id, int month, int year)
        {
            var item = await _db.InsuranceAdjustments.FindAsync(id);
            if (item != null && item.AdjustmentStatus == "Draft")
            {
                _db.InsuranceAdjustments.Remove(item);
                await _db.SaveChangesAsync();
                await _audit.LogAsync("BHXH_MANUAL_REMOVE", "InsuranceAdjustments", id.ToString(), item.ChangeType, "Loại trừ khỏi kỳ kê khai");
                TempData["Success"] = "Đã loại trừ bản ghi khỏi danh sách biến động dự thảo.";
            }
            return RedirectToAction(nameof(Adjustments), new { month, year });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Edit")]
        public async Task<IActionResult> SubmitForApproval(int month, int year)
        {
            var items = await _db.InsuranceAdjustments
                .Include(a => a.InsuranceProfile).ThenInclude(p => p!.Employee)
                .Where(a => a.PeriodMonth == month && a.PeriodYear == year)
                .ToListAsync();

            var invalidItem = items.FirstOrDefault(a =>
                a.ChangeType == "Increase" &&
                (a.InsuranceProfile == null ||
                 !Regex.IsMatch(a.InsuranceProfile.SocialInsuranceNumber ?? "", @"^\d{10}$") ||
                 string.IsNullOrWhiteSpace(a.InsuranceProfile.HospitalCode)));

            if (invalidItem != null)
            {
                var emp = invalidItem.InsuranceProfile?.Employee;
                TempData["Error"] = $"Nhân sự {emp?.EmployeeCode} - {emp?.FullName} thiếu Mã số BHXH hợp lệ hoặc nơi đăng ký KCB ban đầu.";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            foreach (var item in items)
            {
                item.AdjustmentStatus = "PendingApproval";
            }
            await _db.SaveChangesAsync();

            await _audit.LogAsync("BHXH_SUBMIT_LIST", "InsuranceAdjustments", $"{month:D2}/{year}", "Draft", $"PendingApproval ({items.Count} dòng)");
            await _notify.SendAsync("gdnhansu", $"Trình duyệt danh sách biến động BHXH kỳ {month:D2}/{year}", $"Tổng số dòng biến động: {items.Count}.");

            TempData["Success"] = $"Đã trình duyệt danh sách biến động bảo hiểm kỳ {month:D2}/{year} lên Giám đốc Nhân sự.";
            return RedirectToAction(nameof(Adjustments), new { month, year });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Approve")]
        public async Task<IActionResult> DecideList(int month, int year, bool approve, string? rejectReason)
        {
            if (!_scope.IsHrDirector)
            {
                TempData["Error"] = "Chỉ Giám đốc Nhân sự có thẩm quyền chốt danh sách biến động BHXH.";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            var items = await _db.InsuranceAdjustments
                .Where(a => a.PeriodMonth == month && a.PeriodYear == year)
                .ToListAsync();

            string periodKey = $"{year}-{month:D2}";
            if (approve)
            {
                foreach (var item in items)
                {
                    item.AdjustmentStatus = "Finalized";
                    item.ApprovedByEmployeeId = _scope.CurrentEmployeeId;
                }
                await _db.SaveChangesAsync();

                _store.Update(d =>
                {
                    if (!d.FinalizedInsurancePeriods.Contains(periodKey))
                    {
                        d.FinalizedInsurancePeriods.Add(periodKey);
                    }
                });

                await _audit.LogAsync("BHXH_FINALIZE_LIST", "InsuranceAdjustments", $"{month:D2}/{year}", "PendingApproval", "Finalized (Đã chốt)");
                await _notify.SendAsync("ketoan", $"Bảng trích nộp BHXH kỳ {month:D2}/{year} đã chốt biến động", "Đề nghị Phòng Kế toán kiểm tra và xác nhận đối soát số liệu trích nộp 3 quỹ.");
                TempData["Success"] = $"Phê duyệt và chốt danh sách biến động bảo hiểm kỳ {month:D2}/{year} thành công.";
            }
            else
            {
                foreach (var item in items)
                {
                    item.AdjustmentStatus = "Draft";
                    item.RejectReason = rejectReason ?? "Hồ sơ biến động chưa khớp quyết định nhân sự";
                }
                await _db.SaveChangesAsync();

                await _audit.LogAsync("BHXH_REJECT_LIST", "InsuranceAdjustments", $"{month:D2}/{year}", "PendingApproval", $"Draft ({rejectReason})");
                TempData["Warning"] = $"Đã từ chối và trả danh sách biến động kỳ {month:D2}/{year} về trạng thái Bản nháp.";
            }

            return RedirectToAction(nameof(Adjustments), new { month, year });
        }

        /// <summary>Kế toán xác nhận đối soát số liệu trích nộp 3 quỹ (BHXH 25.5%, BHYT 4.5%, BHTN 2%) của kỳ đã chốt.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Approve")]
        public async Task<IActionResult> AccountantReconcilePeriod(int month, int year)
        {
            if (!_scope.IsAccountant && !_scope.IsHrDirector)
            {
                TempData["Error"] = "Chỉ Kế toán trưởng hoặc Giám đốc Nhân sự mới được xác nhận đối soát trích nộp bảo hiểm.";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            string periodKey = $"{year}-{month:D2}";
            if (!await IsPeriodLockedOrFinalizedAsync(month, year))
            {
                TempData["Error"] = "Kỳ bảo hiểm chưa được Giám đốc Nhân sự chốt biến động nên chưa thể đối soát.";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            _store.Update(d =>
            {
                if (!d.AccountantReconciledInsurancePeriods.Contains(periodKey))
                {
                    d.AccountantReconciledInsurancePeriods.Add(periodKey);
                }
            });

            await _audit.LogAsync("BHXH_ACCOUNTANT_RECONCILE", "InsuranceAdjustments", $"{month:D2}/{year}", "Finalized", "AccountantReconciled");
            await _notify.SendAsync("tienluong", $"Kế toán đã xác nhận đối soát bảo hiểm kỳ {month:D2}/{year}", "Số liệu trích nộp 3 quỹ đã khớp hạch toán và sẵn sàng chi trả / trích lương.");
            TempData["Success"] = $"Đã xác nhận đối soát số liệu trích nộp 3 quỹ bảo hiểm kỳ {month:D2}/{year}.";
            return RedirectToAction(nameof(Adjustments), new { month, year });
        }

        // ==================== SỔ BHXH, THẺ BHYT & GIẢI QUYẾT CHẾ ĐỘ ====================
        [HttpGet]
        public async Task<IActionResult> Profiles()
        {
            var profiles = await _db.InsuranceProfiles
                .Include(p => p.Employee).ThenInclude(e => e!.Department)
                .OrderBy(p => p.EmployeeId)
                .ToListAsync();

            var usedIds = profiles.Select(p => p.EmployeeId).ToHashSet();
            var expiringCards = profiles
                .Where(p => p.CardExpiryDate.HasValue && p.CardExpiryDate.Value <= DateTime.Today.AddDays(30))
                .OrderBy(p => p.CardExpiryDate)
                .ToList();

            ViewBag.EmployeesWithoutProfile = await _db.Employees
                .Where(e => !usedIds.Contains(e.EmployeeId) && e.WorkStatus != "Resigned")
                .ToListAsync();
            ViewBag.ExpiringCards = expiringCards;
            ViewBag.Claims = _store.Read().InsuranceClaims;
            ViewBag.Params = _store.Read().Parameters;
            ViewBag.AllActiveEmployees = await _db.Employees.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.EmployeeCode).ToListAsync();
            ViewBag.CanApproveClaim = _scope.IsHrDirector || _scope.IsAccountant;
            ViewBag.IsAccountant = _scope.IsAccountant;

            return View(profiles);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Create")]
        public async Task<IActionResult> SaveProfile(int employeeId, string socialInsuranceNumber, string? healthCardNumber, string hospitalCode, string? hospitalName, DateTime? cardExpiryDate)
        {
            string cleanNo = (socialInsuranceNumber ?? "").Trim();
            if (!Regex.IsMatch(cleanNo, @"^\d{10}$") || string.IsNullOrWhiteSpace(hospitalCode))
            {
                TempData["Error"] = "Mã số BHXH bắt buộc gồm đúng 10 chữ số và phải có Mã nơi đăng ký KCB ban đầu.";
                return RedirectToAction(nameof(Profiles));
            }

            var existing = await _db.InsuranceProfiles.FirstOrDefaultAsync(p => p.EmployeeId == employeeId);
            if (existing == null)
            {
                if (await _db.InsuranceProfiles.AnyAsync(p => p.SocialInsuranceNumber == cleanNo))
                {
                    TempData["Error"] = "Mã số sổ BHXH 10 số này đã tồn tại ở một nhân sự khác.";
                    return RedirectToAction(nameof(Profiles));
                }

                _db.InsuranceProfiles.Add(new InsuranceProfile
                {
                    EmployeeId = employeeId,
                    SocialInsuranceNumber = cleanNo,
                    SocialInsuranceEncrypted = _enc.Encrypt(cleanNo),
                    HealthCardNumber = healthCardNumber?.Trim(),
                    HospitalCode = hospitalCode.Trim(),
                    HospitalName = hospitalName?.Trim(),
                    CardExpiryDate = cardExpiryDate
                });
            }
            else
            {
                existing.SocialInsuranceNumber = cleanNo;
                existing.SocialInsuranceEncrypted = _enc.Encrypt(cleanNo);
                existing.HealthCardNumber = healthCardNumber?.Trim();
                existing.HospitalCode = hospitalCode.Trim();
                existing.HospitalName = hospitalName?.Trim();
                existing.CardExpiryDate = cardExpiryDate;
            }

            await _db.SaveChangesAsync();
            await _audit.LogAsync("BHXH_PROFILE_SAVE", "InsuranceProfiles", cleanNo, null, $"EmployeeId={employeeId}; Hospital={hospitalCode}");
            TempData["Success"] = "Đã lưu thông tin sổ BHXH và thẻ BHYT thành công.";
            return RedirectToAction(nameof(Profiles));
        }

        /// <summary>Tự động quét các đơn nghỉ ốm/thai sản đã phê duyệt và tính sẵn trợ cấp BHXH theo công thức luật định.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Create")]
        public async Task<IActionResult> AutoSuggestClaims()
        {
            var prm = _store.Read().Parameters;
            var approvedMedicalLeaves = await _db.LeaveRequests
                .Include(l => l.Employee).ThenInclude(e => e!.InsuranceProfile)
                .Include(l => l.Employee).ThenInclude(e => e!.LaborContracts)
                .Where(l => l.RequestStatus == "Approved" && (l.RequestType == "SickLeave" || l.RequestType == "MaternityLeave"))
                .OrderByDescending(l => l.FromDate)
                .ToListAsync();

            var existingClaims = _store.Read().InsuranceClaims;
            int added = 0;

            foreach (var leave in approvedMedicalLeaves)
            {
                if (leave.Employee == null) continue;
                bool dup = existingClaims.Any(c =>
                    c.EmployeeId == leave.EmployeeId &&
                    c.FromDate.Date == leave.FromDate.Date &&
                    c.ToDate.Date == leave.ToDate.Date);
                if (dup) continue;

                string regime = leave.RequestType == "MaternityLeave" ? "Thai sản" : "Ốm đau";
                int days = Math.Max(1, (int)Math.Ceiling(leave.TotalDays));
                var contract = leave.Employee.LaborContracts
                    .Where(c => c.ContractType != "Probation" && c.ContractType != "Appendix")
                    .OrderByDescending(c => c.StartDate)
                    .FirstOrDefault();
                decimal rawBase = contract?.InsuranceSalary > 0 ? contract.InsuranceSalary : (contract?.OfficialSalary ?? prm.RegionalMinWage);
                decimal baseSalary = Math.Min(rawBase, prm.BhxhMaxCeiling);

                decimal allowance = regime == "Thai sản"
                    ? Math.Round(baseSalary * (days / 26m), 0, MidpointRounding.AwayFromZero)
                    : Math.Round((baseSalary * 0.75m / 24m) * days, 0, MidpointRounding.AwayFromZero);

                _store.Update(d =>
                {
                    int nextId = d.InsuranceClaims.Count == 0 ? 1 : d.InsuranceClaims.Max(x => x.Id) + 1;
                    d.InsuranceClaims.Insert(0, new InsuranceClaimItem
                    {
                        Id = nextId,
                        EmployeeId = leave.Employee.EmployeeId,
                        EmployeeName = $"{leave.Employee.EmployeeCode} - {leave.Employee.FullName}",
                        SocialInsuranceNumber = leave.Employee.InsuranceProfile?.SocialInsuranceNumber,
                        RegimeType = regime,
                        FromDate = leave.FromDate,
                        ToDate = leave.ToDate,
                        Days = days,
                        BaseInsuranceSalary = baseSalary,
                        AllowanceAmount = allowance,
                        Status = "Chờ duyệt hồ sơ BHXH"
                    });
                });
                added++;
            }

            await _audit.LogAsync("BHXH_AUTO_CLAIM", "InsuranceClaims", added.ToString(), null, $"Gợi ý tự động {added} hồ sơ chế độ BHXH từ đơn nghỉ đã duyệt");
            TempData["Success"] = added > 0
                ? $"Đã quét và tự động lập {added} hồ sơ đề nghị thanh toán chế độ BHXH từ đơn nghỉ ốm/thai sản đã duyệt."
                : "Không phát sinh đơn nghỉ ốm/thai sản mới chưa lập hồ sơ chế độ BHXH.";
            return RedirectToAction(nameof(Profiles));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Create")]
        public async Task<IActionResult> CreateClaim(int employeeId, string regimeType, DateTime fromDate, DateTime toDate, int days, decimal allowanceAmount)
        {
            var emp = await _db.Employees
                .Include(e => e.InsuranceProfile)
                .Include(e => e.LaborContracts)
                .FirstOrDefaultAsync(e => e.EmployeeId == employeeId);
            if (emp == null) return RedirectToAction(nameof(Profiles));

            var prm = _store.Read().Parameters;
            var contract = emp.LaborContracts.Where(c => c.ContractType != "Probation").OrderByDescending(c => c.StartDate).FirstOrDefault();
            decimal baseSalary = Math.Min(contract?.InsuranceSalary > 0 ? contract.InsuranceSalary : (contract?.OfficialSalary ?? prm.RegionalMinWage), prm.BhxhMaxCeiling);
            int safeDays = Math.Max(1, days);
            DateTime safeTo = toDate >= fromDate ? toDate : fromDate.AddDays(safeDays - 1);

            decimal calculatedAmount = allowanceAmount > 0
                ? allowanceAmount
                : regimeType switch
                {
                    "Thai sản" => Math.Round(baseSalary * (safeDays / 26m), 0, MidpointRounding.AwayFromZero),
                    "Ốm đau" => Math.Round((baseSalary * 0.75m / 24m) * safeDays, 0, MidpointRounding.AwayFromZero),
                    _ => Math.Round(prm.BhxhReferenceLevel * 0.30m * safeDays, 0, MidpointRounding.AwayFromZero)
                };

            _store.Update(d =>
            {
                int nextId = d.InsuranceClaims.Count == 0 ? 1 : d.InsuranceClaims.Max(x => x.Id) + 1;
                d.InsuranceClaims.Insert(0, new InsuranceClaimItem
                {
                    Id = nextId,
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = $"{emp.EmployeeCode} - {emp.FullName}",
                    SocialInsuranceNumber = emp.InsuranceProfile?.SocialInsuranceNumber,
                    RegimeType = regimeType,
                    FromDate = fromDate,
                    ToDate = safeTo,
                    Days = safeDays,
                    BaseInsuranceSalary = baseSalary,
                    AllowanceAmount = calculatedAmount,
                    Status = "Chờ duyệt hồ sơ BHXH"
                });
            });

            await _audit.LogAsync("BHXH_CLAIM_CREATE", "InsuranceClaims", emp.EmployeeCode, null, $"{regimeType}: {calculatedAmount:N0} VND");
            TempData["Success"] = $"Đã lập hồ sơ giải quyết chế độ {regimeType} ({calculatedAmount:N0} VND) cho {emp.FullName}.";
            return RedirectToAction(nameof(Profiles));
        }

        /// <summary>Giám đốc Nhân sự phê duyệt hồ sơ chế độ BHXH và Kế toán đối soát thanh toán chi trả trợ cấp.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Approve")]
        public async Task<IActionResult> DecideClaim(int id, bool approve, string? rejectReason)
        {
            string? targetEmpName = null;
            string newStatus = "";

            _store.Update(d =>
            {
                var item = d.InsuranceClaims.FirstOrDefault(x => x.Id == id);
                if (item == null) return;
                targetEmpName = item.EmployeeName;

                if (!approve)
                {
                    item.Status = "Từ chối";
                    item.RejectReason = string.IsNullOrWhiteSpace(rejectReason) ? "Thiếu chứng từ hợp lệ (Giấy ra viện / C65-HD)" : rejectReason.Trim();
                    newStatus = item.Status;
                    return;
                }

                if (_scope.IsAccountant || item.Status == "Đã duyệt hồ sơ BHXH")
                {
                    item.ReconciledByAccountant = true;
                    item.Status = "Đã đối soát thanh toán";
                }
                else
                {
                    item.Status = "Đã duyệt hồ sơ BHXH";
                }
                newStatus = item.Status;
            });

            if (targetEmpName == null)
            {
                TempData["Error"] = "Không tìm thấy hồ sơ chế độ BHXH.";
                return RedirectToAction(nameof(Profiles));
            }

            await _audit.LogAsync("BHXH_CLAIM_DECIDE", "InsuranceClaims", id.ToString(), null, $"{targetEmpName} -> {newStatus}");
            TempData["Success"] = $"Đã cập nhật hồ sơ chế độ của {targetEmpName} sang trạng thái: {newStatus}.";
            return RedirectToAction(nameof(Profiles));
        }

        private async Task<bool> IsPeriodLockedOrFinalizedAsync(int month, int year)
        {
            string key = $"{year}-{month:D2}";
            if (_store.Read().FinalizedInsurancePeriods.Contains(key)) return true;
            if (await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == month && p.PeriodYear == year && p.PayrollStatus == "Locked")) return true;
            return await _db.InsuranceAdjustments.AnyAsync(a => a.PeriodMonth == month && a.PeriodYear == year && a.AdjustmentStatus == "Finalized");
        }
    }
}
