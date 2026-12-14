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
    /// Quản lý Bảo hiểm xã hội (Luật BHXH số 41/2024/QH15 &amp; Nghị định 161/2026/NĐ-CP):
    /// sổ BHXH &amp; thẻ BHYT, biến động bảo hiểm hàng tháng, trích nộp 32% (DN 21,5% - NLĐ 10,5%) và giải quyết chế độ.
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
            public decimal EmployerAmount { get; set; }
            public decimal EmployeeAmount { get; set; }
            public string StatusNote { get; set; } = "";
        }

        // ==================== BIẾN ĐỘNG & TRÍCH NỘP BHXH ====================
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
            bool isPeriodFinalized = storeData.FinalizedInsurancePeriods.Contains(periodKey) ||
                                     (adjustments.Count > 0 && adjustments.All(a => a.AdjustmentStatus == "Finalized"));
            bool isPayrollLocked = await _db.PayrollPeriods.AnyAsync(p => p.PeriodMonth == m && p.PeriodYear == y && p.PayrollStatus == "Locked");

            // Phát hiện nhân sự ký HĐ >= 1 tháng nhưng chưa có sổ BHXH 10 số hoặc nơi KCB để cảnh báo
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

            // Bảng tính trích nộp bảo hiểm định kỳ 32% (21,5% DN + 10,5% NLĐ)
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
                        BaseSalary = 0m,
                        EmployerAmount = 0m,
                        EmployeeAmount = 0m,
                        StatusNote = adj.ChangeType == "Suspend" ? "Tạm dừng đóng (Nghỉ >= 14 ngày)" : "Đã báo giảm"
                    });
                    continue;
                }

                var contract = emp.LaborContracts.Where(c => c.ContractType != "Probation").OrderByDescending(c => c.StartDate).FirstOrDefault();
                decimal baseSal = Math.Min(adj?.InsuranceSalaryBase ?? contract?.InsuranceSalary ?? 0m, storeData.Parameters.BhxhMaxCeiling);
                contribRows.Add(new ContributionRow
                {
                    Employee = emp,
                    BaseSalary = baseSal,
                    EmployerAmount = Math.Round(baseSal * 0.215m, 0, MidpointRounding.AwayFromZero),
                    EmployeeAmount = Math.Round(baseSal * 0.105m, 0, MidpointRounding.AwayFromZero),
                    StatusNote = adj != null ? $"Theo biến động {adj.ChangeType}" : "Đóng định kỳ chuẩn 32%"
                });
            }

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.IsFinalized = isPeriodFinalized;
            ViewBag.IsPayrollLocked = isPayrollLocked;
            ViewBag.MissingProfileEmployees = missingProfileEmployees;
            ViewBag.Contributions = contribRows;
            ViewBag.AllProfiles = await _db.InsuranceProfiles.Include(p => p.Employee).ToListAsync();
            ViewBag.CanEdit = (_scope.IsCbRole || _scope.IsHrDirector) && !isPeriodFinalized && !isPayrollLocked;
            ViewBag.CanApprove = _scope.IsHrDirector && !isPayrollLocked;

            return View(adjustments);
        }

        /// <summary>
        /// Tự động quét dữ liệu nhân sự phát sinh trong tháng và phân loại 4 nhóm biến động bảo hiểm.
        /// </summary>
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
                .Where(r => r.DecisionStatus == "Approved" && r.DecisionType == "SalaryAdjustment" &&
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

                // 1. Báo giảm: nghỉ việc trong tháng
                if (emp.WorkStatus == "Resigned" && officialContract.EndDate.HasValue &&
                    officialContract.EndDate.Value >= start && officialContract.EndDate.Value <= end)
                {
                    changeType = "Decrease";
                    note = "Báo giảm lao động chấm dứt HĐLĐ trong tháng";
                }
                // 2. Tạm dừng đóng: nghỉ không lương / ốm đau / thai sản >= 14 ngày làm việc trong tháng
                else if (leavesInMonth.Where(l => l.EmployeeId == emp.EmployeeId).Sum(l => l.TotalDays) >= 14m)
                {
                    changeType = "Suspend";
                    note = "Tạm dừng đóng BHXH do nghỉ >= 14 ngày làm việc trong tháng";
                }
                // 3. Báo tăng: HĐLĐ mới >= 1 tháng bắt đầu hiệu lực trong tháng
                else if (officialContract.StartDate >= start && officialContract.StartDate <= end)
                {
                    changeType = "Increase";
                    note = $"Báo tăng mới theo HĐLĐ {officialContract.ContractNumber}";
                }
                // 4. Điều chỉnh mức đóng: có quyết định nâng/giảm lương trong tháng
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

                // Kiểm tra sàn lương tối thiểu vùng
                if (rawBase < prm.RegionalMinWage)
                {
                    TempData["Error"] = $"Mức lương đóng BHXH của {emp.EmployeeCode} ({rawBase:N0}) thấp hơn mức lương tối thiểu vùng quy định";
                    return RedirectToAction(nameof(Adjustments), new { month, year });
                }

                // Trần đóng 20 lần mức tham chiếu = 50.600.000 VND/tháng
                decimal cappedBase = Math.Min(rawBase, 50600000m);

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
                        EmployerRate = 21.5m,
                        EmployeeRate = 10.5m,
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

        /// <summary>
        /// Thêm thủ công một trường hợp biến động bảo hiểm đặc thù (kiểm tra sàn tối thiểu vùng và trần 50,6 triệu).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Edit")]
        public async Task<IActionResult> AddManual(int month, int year, int insuranceProfileId, string changeType, decimal insuranceSalaryBase, string note)
        {
            if (await IsPeriodLockedOrFinalizedAsync(month, year))
            {
                TempData["Error"] = "Danh sách kỳ này đã chốt, không thể chỉnh sửa.";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            var profile = await _db.InsuranceProfiles.Include(p => p.Employee).FirstOrDefaultAsync(p => p.InsuranceProfileId == insuranceProfileId);
            if (profile == null) return RedirectToAction(nameof(Adjustments), new { month, year });

            decimal minWage = _store.Read().Parameters.RegionalMinWage;
            if (insuranceSalaryBase < minWage)
            {
                TempData["Error"] = $"Mức lương đóng BHXH của {profile.Employee?.EmployeeCode} ({insuranceSalaryBase:N0}) thấp hơn mức lương tối thiểu vùng quy định";
                return RedirectToAction(nameof(Adjustments), new { month, year });
            }

            decimal capped = Math.Min(insuranceSalaryBase, 50600000m);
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
                    EmployerRate = 21.5m,
                    EmployeeRate = 10.5m,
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
                existing.Note = note;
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

        /// <summary>
        /// Kiểm tra Mã số BHXH 10 chữ số và nơi đăng ký KCB ban đầu trước khi chuyển danh sách sang Chờ duyệt.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Edit")]
        public async Task<IActionResult> SubmitForApproval(int month, int year)
        {
            var items = await _db.InsuranceAdjustments
                .Include(a => a.InsuranceProfile).ThenInclude(p => p!.Employee)
                .Where(a => a.PeriodMonth == month && a.PeriodYear == year)
                .ToListAsync();

            // Kiểm tra các nhân sự Báo tăng có đầy đủ Mã số BHXH 10 chữ số và Mã nơi KCB ban đầu
            var invalidItem = items.FirstOrDefault(a =>
                a.ChangeType == "Increase" &&
                (a.InsuranceProfile == null ||
                 !Regex.IsMatch(a.InsuranceProfile.SocialInsuranceNumber ?? "", @"^\d{10}$") ||
                 string.IsNullOrWhiteSpace(a.InsuranceProfile.HospitalCode)));

            if (invalidItem != null)
            {
                var emp = invalidItem.InsuranceProfile?.Employee;
                TempData["Error"] = $"Nhân sự {emp?.EmployeeCode} - {emp?.FullName} thiếu Mã số BHXH hợp lệ hoặc nơi đăng ký KCB ban đầu";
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

        /// <summary>
        /// Giám đốc Nhân sự phê duyệt chốt danh sách biến động bảo hiểm hoặc từ chối trả về Bản nháp.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Approve")]
        public async Task<IActionResult> DecideList(int month, int year, bool approve, string? rejectReason)
        {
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
                TempData["Success"] = $"Phê duyệt và chốt danh sách biến động bảo hiểm kỳ {month:D2}/{year} thành công";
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

        // ==================== SỔ BHXH & CHẾ ĐỘ BHXH ====================
        [HttpGet]
        public async Task<IActionResult> Profiles()
        {
            var profiles = await _db.InsuranceProfiles
                .Include(p => p.Employee).ThenInclude(e => e!.Department)
                .OrderBy(p => p.EmployeeId)
                .ToListAsync();

            var usedIds = profiles.Select(p => p.EmployeeId).ToHashSet();
            ViewBag.EmployeesWithoutProfile = await _db.Employees
                .Where(e => !usedIds.Contains(e.EmployeeId) && e.WorkStatus != "Resigned")
                .ToListAsync();
            ViewBag.Claims = _store.Read().InsuranceClaims;
            ViewBag.AllActiveEmployees = await _db.Employees.Where(e => e.WorkStatus != "Resigned").ToListAsync();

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

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Insurance, "Create")]
        public async Task<IActionResult> CreateClaim(int employeeId, string regimeType, DateTime fromDate, DateTime toDate, int days, decimal allowanceAmount)
        {
            var emp = await _db.Employees.FindAsync(employeeId);
            if (emp == null) return RedirectToAction(nameof(Profiles));

            _store.Update(d =>
            {
                int nextId = d.InsuranceClaims.Count == 0 ? 1 : d.InsuranceClaims.Max(x => x.Id) + 1;
                d.InsuranceClaims.Insert(0, new InsuranceClaimItem
                {
                    Id = nextId,
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = $"{emp.EmployeeCode} - {emp.FullName}",
                    RegimeType = regimeType,
                    FromDate = fromDate,
                    ToDate = toDate,
                    Days = days,
                    AllowanceAmount = allowanceAmount,
                    Status = "Đã lập hồ sơ đề nghị thanh toán BHXH"
                });
            });

            await _audit.LogAsync("BHXH_CLAIM_CREATE", "InsuranceClaims", emp.EmployeeCode, null, $"{regimeType}: {allowanceAmount:N0} VND");
            TempData["Success"] = $"Đã lập hồ sơ giải quyết chế độ {regimeType} cho {emp.FullName}.";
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


