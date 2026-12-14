using System.Data;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRMS.Data;
using HRMS.Models;
using HRMS.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Services
{
    /// <summary>
    /// Động cơ xử lý nghiệp vụ cốt lõi Phân hệ Tiền lương &amp; Thuế TNCN:
    /// - Phân tích cú pháp &amp; kiểm thử công thức lương động trên bộ dữ liệu giả lập tùy chỉnh
    /// - Tính toán tiền lương toàn kỳ &amp; cục bộ trong 1 Transaction ACID (tách lương giữa tháng, lương hiệu quả KPI, phụ cấp ca đêm, phụ cấp/tạm ứng biến động)
    /// - Tính thuế TNCN theo biểu thuế lũy tiến 5 bậc cấu hình động / 10% / 20% theo Luật Thuế TNCN 109/2025/QH15
    /// </summary>
    public class PayrollEngineService
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly EncryptionService _enc;
        private readonly AuditService _audit;

        public static readonly string[] AllowedVariables =
        {
            "LUONG_THOI_GIAN", "LUONG_TANG_CA", "PHU_CAP_CA_DEM", "LUONG_HIEU_QUA",
            "PHU_CAP", "THUONG", "KHAU_TRU_TAM_UNG",
            "LUONG_CB", "LUONG_NGACH_BAC", "CONG_CHUAN", "CONG_THUC_TE",
            "GIO_OT_THUONG", "GIO_OT_NGHI", "GIO_OT_LE"
        };

        public PayrollEngineService(AppDbContext db, AppJsonStore store, EncryptionService enc, AuditService audit)
        {
            _db = db;
            _store = store;
            _enc = enc;
            _audit = audit;
        }

        public static decimal RoundVnd(decimal value, int unit = 1)
        {
            if (unit <= 1) return Math.Round(value, 0, MidpointRounding.AwayFromZero);
            return Math.Round(value / unit, 0, MidpointRounding.AwayFromZero) * unit;
        }

        public (bool IsValid, string? ErrorMessage, decimal SimulatedGross) ValidateAndEvaluateFormula(
            string? expression,
            string? selfCode,
            Dictionary<string, decimal>? vars = null)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                return (false, "Biểu thức công thức lương không được để trống.", 0m);
            }

            string upper = expression.ToUpperInvariant().Trim();

            if (upper.Contains("GROSS") || upper.Contains("NET") ||
                (!string.IsNullOrWhiteSpace(selfCode) && upper.Contains(selfCode.Trim().ToUpperInvariant())))
            {
                return (false, "Phát hiện lỗi tham chiếu vòng (Circular Reference) trong công thức lương.", 0m);
            }

            var tokens = Regex.Matches(upper, @"[A-Z_][A-Z0-9_]*").Select(m => m.Value).Distinct().ToList();
            var unknown = tokens.Where(t => !AllowedVariables.Contains(t)).ToList();
            if (unknown.Count > 0)
            {
                return (false, $"Lỗi cú pháp: Biến không hợp lệ [{string.Join(", ", unknown)}].", 0m);
            }

            if (Regex.IsMatch(upper, @"[^A-Z0-9_\+\-\*\/\(\)\.\s]"))
            {
                return (false, "Lỗi cú pháp: Biểu thức chứa ký tự toán học không hợp lệ.", 0m);
            }

            vars ??= new Dictionary<string, decimal>
            {
                ["LUONG_CB"] = 20000000m,
                ["LUONG_NGACH_BAC"] = 20000000m,
                ["CONG_CHUAN"] = 26m,
                ["CONG_THUC_TE"] = 26m,
                ["LUONG_THOI_GIAN"] = 20000000m,
                ["GIO_OT_THUONG"] = 4m,
                ["GIO_OT_NGHI"] = 0m,
                ["GIO_OT_LE"] = 0m,
                ["LUONG_TANG_CA"] = 576923m,
                ["PHU_CAP_CA_DEM"] = 0m,
                ["LUONG_HIEU_QUA"] = 2000000m,
                ["PHU_CAP"] = 1500000m,
                ["THUONG"] = 2000000m,
                ["KHAU_TRU_TAM_UNG"] = 0m
            };

            string numericExpr = upper;
            foreach (var kv in vars.OrderByDescending(k => k.Key.Length))
            {
                numericExpr = Regex.Replace(numericExpr, $@"\b{kv.Key}\b", kv.Value.ToString(CultureInfo.InvariantCulture));
            }

            try
            {
                var table = new DataTable();
                object? raw = table.Compute(numericExpr, null);
                decimal val = Convert.ToDecimal(raw, CultureInfo.InvariantCulture);
                if (val < 0) return (false, "Kết quả chạy thử công thức âm bất thường.", 0m);
                return (true, null, RoundVnd(val));
            }
            catch
            {
                return (false, "Lỗi cú pháp biểu thức toán học (thiếu ngoặc hoặc sai toán tử).", 0m);
            }
        }

        public async Task<(bool Ok, string Message, bool RedirectToFormula)> CalculatePayrollAsync(
            int month,
            int year,
            int? departmentId = null,
            List<int>? onlyEmployeeIds = null)
        {
            var storeData = _store.Read();
            var prm = storeData.Parameters;
            int roundUnit = storeData.RoundingConfig.MoneyRoundingUnit;

            var tsPeriod = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == month && t.PeriodYear == year);
            var existingPayroll = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails).ThenInclude(d => d.TaxCalculationDetail)
                .FirstOrDefaultAsync(p => p.PeriodMonth == month && p.PeriodYear == year);

            if (tsPeriod == null || !tsPeriod.IsLocked || (existingPayroll != null && existingPayroll.PayrollStatus == "Locked"))
            {
                return (false, $"Không thể tính lương: Bảng công kỳ {month:D2}/{year} chưa khóa sổ hoặc bảng lương đã đóng băng", false);
            }

            string periodKey = $"{year}-{month:D2}";
            bool hasUnfinalizedBhxh = await _db.InsuranceAdjustments
                .AnyAsync(a => a.PeriodMonth == month && a.PeriodYear == year && a.AdjustmentStatus != "Finalized");
            bool bhxhReady = storeData.FinalizedInsurancePeriods.Contains(periodKey) ||
                             await _db.InsuranceAdjustments.AnyAsync(a => a.PeriodMonth == month && a.PeriodYear == year && a.AdjustmentStatus == "Finalized");

            if (hasUnfinalizedBhxh || !bhxhReady)
            {
                return (false, $"Không thể tính lương: Danh sách biến động bảo hiểm kỳ {month:D2}/{year} chưa được phê duyệt chốt.", false);
            }

            DateTime periodStart = new(year, month, 1);
            DateTime periodEnd = periodStart.AddMonths(1).AddDays(-1);

            var empQuery = _db.Employees
                .Include(e => e.LaborContracts)
                .Include(e => e.Dependents)
                .Include(e => e.InsuranceProfile)
                .Include(e => e.PerformanceReviews)
                .Where(e => e.HireDate <= periodEnd && (e.WorkStatus != "Resigned"));

            if (departmentId.HasValue)
            {
                empQuery = empQuery.Where(e => e.DepartmentId == departmentId.Value);
            }
            if (onlyEmployeeIds != null && onlyEmployeeIds.Count > 0)
            {
                empQuery = empQuery.Where(e => onlyEmployeeIds.Contains(e.EmployeeId));
            }

            var employees = await empQuery.ToListAsync();
            var activeFormulas = await _db.SalaryFormulas
                .Where(f => f.FormulaStatus == "Active" && f.EffectiveFrom <= periodEnd && (!f.EffectiveTo.HasValue || f.EffectiveTo.Value >= periodStart))
                .ToListAsync();

            var missingFormulaCodes = new List<string>();
            var empFormulaMap = new Dictionary<int, SalaryFormula>();
            foreach (var emp in employees)
            {
                string group = emp.WorkStatus == "Probation" ? "Probation" : "Official";
                var formula = activeFormulas.FirstOrDefault(f => f.TargetGroup == group)
                           ?? activeFormulas.FirstOrDefault(f => f.TargetGroup == "All");

                if (formula == null)
                {
                    missingFormulaCodes.Add(emp.EmployeeCode);
                }
                else
                {
                    empFormulaMap[emp.EmployeeId] = formula;
                }
            }

            if (missingFormulaCodes.Count > 0)
            {
                return (false, $"Phát hiện {missingFormulaCodes.Count} nhân sự chưa có công thức tính lương hiệu lực", true);
            }

            var attendances = await _db.AttendanceRecords
                .Include(a => a.Shift)
                .Where(a => a.TimesheetPeriodId == tsPeriod.TimesheetPeriodId)
                .ToListAsync();

            var decisionsInMonth = await _db.RewardDisciplines
                .Where(r => r.DecisionStatus == "Approved" && r.EffectiveDate >= periodStart && r.EffectiveDate <= periodEnd)
                .ToListAsync();

            var insAdjustments = await _db.InsuranceAdjustments
                .Include(a => a.InsuranceProfile)
                .Where(a => a.PeriodMonth == month && a.PeriodYear == year && a.AdjustmentStatus == "Finalized")
                .ToListAsync();

            var unpaidOrLeaveDays = await _db.LeaveRequests
                .Where(l => l.RequestStatus == "Approved" &&
                            (l.RequestType == "UnpaidLeave" || l.RequestType == "SickLeave" || l.RequestType == "MaternityLeave") &&
                            l.FromDate <= periodEnd && l.ToDate >= periodStart)
                .ToListAsync();

            var monthlyInputs = storeData.MonthlyPayrollInputs
                .Where(m => m.PeriodMonth == month && m.PeriodYear == year)
                .ToList();

            using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                PayrollPeriod payrollPeriod;
                if (existingPayroll == null)
                {
                    payrollPeriod = new PayrollPeriod
                    {
                        TimesheetPeriodId = tsPeriod.TimesheetPeriodId,
                        PeriodMonth = month,
                        PeriodYear = year,
                        ApprovalLevel = 0,
                        PayrollStatus = "Draft"
                    };
                    _db.PayrollPeriods.Add(payrollPeriod);
                    await _db.SaveChangesAsync();
                }
                else
                {
                    payrollPeriod = existingPayroll;
                    payrollPeriod.PayrollStatus = "Draft";
                    payrollPeriod.ApprovalLevel = 0;
                }

                decimal standardDays = tsPeriod.StandardWorkDays > 0 ? tsPeriod.StandardWorkDays : prm.StandardWorkDays;

                foreach (var emp in employees)
                {
                    var contract = emp.LaborContracts
                        .Where(c => c.ContractType != "Appendix" && c.StartDate <= periodEnd)
                        .OrderByDescending(c => c.StartDate)
                        .FirstOrDefault();

                    bool isProbation = contract?.ContractType == "Probation" || emp.WorkStatus == "Probation";
                    decimal baseSalary = isProbation
                        ? (contract?.ProbationSalary ?? (contract?.OfficialSalary ?? prm.RegionalMinWage) * 0.85m)
                        : (contract?.OfficialSalary ?? prm.RegionalMinWage);

                    decimal fixedAllowance = contract?.AllowanceAmount ?? 0m;
                    var empAtts = attendances.Where(a => a.EmployeeId == emp.EmployeeId).ToList();
                    decimal actualDays = empAtts.Sum(a => a.WorkUnit);

                    // 1. Tách 2 giai đoạn công thực tế nếu có quyết định điều chỉnh lương giữa tháng
                    var midMonthAdj = decisionsInMonth
                        .Where(d => d.EmployeeId == emp.EmployeeId &&
                                    (d.DecisionType == "SalaryAdjustment" || d.DecisionType == "GradePromotion") &&
                                    d.NewSalary.HasValue && d.EffectiveDate > periodStart)
                        .OrderByDescending(d => d.EffectiveDate)
                        .FirstOrDefault();

                    decimal timeSalary;
                    string? note = null;
                    if (midMonthAdj != null && !isProbation)
                    {
                        decimal oldSal = midMonthAdj.OldSalary ?? baseSalary;
                        decimal newSal = midMonthAdj.NewSalary!.Value;
                        decimal daysStage1 = empAtts.Where(a => a.WorkDate < midMonthAdj.EffectiveDate).Sum(a => a.WorkUnit);
                        decimal daysStage2 = empAtts.Where(a => a.WorkDate >= midMonthAdj.EffectiveDate).Sum(a => a.WorkUnit);
                        timeSalary = RoundVnd((oldSal / standardDays) * daysStage1 + (newSal / standardDays) * daysStage2);
                        baseSalary = newSal;
                        note = $"Tách 2 chặng lương giữa tháng từ {midMonthAdj.EffectiveDate:dd/MM}: {daysStage1} công mức {oldSal:N0} + {daysStage2} công mức {newSal:N0}";
                    }
                    else
                    {
                        timeSalary = RoundVnd((baseSalary / standardDays) * actualDays);
                    }

                    // 2. Lương tăng ca & Phụ cấp ca đêm
                    decimal hourlyRate = (baseSalary / standardDays) / 8m;
                    decimal otNormalHrs = empAtts.Where(a => a.DayType == "Normal").Sum(a => a.OvertimeHours);
                    decimal otWeekendHrs = empAtts.Where(a => a.DayType == "Weekend").Sum(a => a.OvertimeHours);
                    decimal otHolidayHrs = empAtts.Where(a => a.DayType == "Holiday").Sum(a => a.OvertimeHours);

                    decimal otPay = RoundVnd(hourlyRate * (
                        otNormalHrs * prm.OtNormalMultiplier +
                        otWeekendHrs * prm.OtWeekendMultiplier +
                        otHolidayHrs * prm.OtHolidayMultiplier));

                    decimal nightShiftPay = 0m;
                    foreach (var na in empAtts.Where(a => a.NightHours > 0))
                    {
                        decimal extraRate = Math.Max(0.30m, (na.Shift?.NightAllowanceMultiplier ?? 1.30m) - 1.00m);
                        nightShiftPay += hourlyRate * extraRate * na.NightHours;
                    }
                    nightShiftPay = RoundVnd(nightShiftPay);

                    // 3. Lương hiệu quả liên thông từ điểm xếp loại KPI đã chốt gần nhất
                    var finalizedKpi = emp.PerformanceReviews
                        .Where(r => r.ReviewStatus == "Finalized")
                        .OrderByDescending(r => r.ReviewId)
                        .FirstOrDefault();
                    decimal kpiMultiplier = finalizedKpi?.PerformanceMultiplier ?? 0m;
                    decimal kpiPay = (!isProbation && actualDays > 0 && kpiMultiplier > 0)
                        ? RoundVnd(prm.KpiTargetBasePay * kpiMultiplier * Math.Min(1m, actualDays / standardDays))
                        : 0m;

                    // 4. Phụ cấp cố định + Phụ cấp biến động / Thưởng kỳ / Tạm ứng / Kỷ luật
                    var varInput = monthlyInputs.FirstOrDefault(m => m.EmployeeId == emp.EmployeeId);
                    decimal varAllowance = varInput?.VariableAllowance ?? 0m;
                    decimal varBonus = varInput?.PeriodBonus ?? 0m;
                    decimal advanceDeduct = varInput?.AdvanceAmount ?? 0m;
                    decimal respDeduct = varInput?.ResponsibilityDeduction ?? 0m;

                    decimal allowanceTotal = (actualDays > 0 ? RoundVnd(fixedAllowance * Math.Min(1m, actualDays / standardDays)) : 0m) + varAllowance;
                    var empDecs = decisionsInMonth.Where(d => d.EmployeeId == emp.EmployeeId).ToList();
                    decimal bonusTotal = empDecs.Where(d => d.DecisionType == "Reward" || d.DecisionType == "Welfare").Sum(d => d.Amount) + varBonus;
                    decimal nonTaxableWelfare = empDecs.Where(d => d.DecisionType == "Welfare" && !d.IsTaxable).Sum(d => d.Amount);
                    decimal disciplineDeduct = empDecs.Where(d => d.DecisionType == "Discipline").Sum(d => d.Amount) + respDeduct;

                    var formula = empFormulaMap[emp.EmployeeId];
                    var vars = new Dictionary<string, decimal>
                    {
                        ["LUONG_CB"] = baseSalary,
                        ["LUONG_NGACH_BAC"] = baseSalary,
                        ["CONG_CHUAN"] = standardDays,
                        ["CONG_THUC_TE"] = actualDays,
                        ["LUONG_THOI_GIAN"] = timeSalary,
                        ["GIO_OT_THUONG"] = otNormalHrs,
                        ["GIO_OT_NGHI"] = otWeekendHrs,
                        ["GIO_OT_LE"] = otHolidayHrs,
                        ["LUONG_TANG_CA"] = otPay,
                        ["PHU_CAP_CA_DEM"] = nightShiftPay,
                        ["LUONG_HIEU_QUA"] = kpiPay,
                        ["PHU_CAP"] = allowanceTotal,
                        ["THUONG"] = bonusTotal,
                        ["KHAU_TRU_TAM_UNG"] = advanceDeduct
                    };

                    // Nếu biểu thức công thức cũ chưa khai báo PHU_CAP_CA_DEM / LUONG_HIEU_QUA thì cộng bổ sung tự động để đảm bảo đủ quyền lợi
                    string exprUpper = formula.ExpressionText.ToUpperInvariant();
                    var eval = ValidateAndEvaluateFormula(formula.ExpressionText, null, vars);
                    decimal grossSalary = eval.IsValid
                        ? eval.SimulatedGross
                        : RoundVnd(timeSalary + otPay + nightShiftPay + kpiPay + allowanceTotal + bonusTotal);

                    if (eval.IsValid)
                    {
                        if (!exprUpper.Contains("PHU_CAP_CA_DEM")) grossSalary += nightShiftPay;
                        if (!exprUpper.Contains("LUONG_HIEU_QUA")) grossSalary += kpiPay;
                    }

                    // 5. Trích đóng BHXH-BHYT-BHTN phần NLĐ (10,5%)
                    InsuranceAdjustment? empInsAdj = emp.InsuranceProfile != null
                        ? insAdjustments.FirstOrDefault(a => a.InsuranceProfileId == emp.InsuranceProfile.InsuranceProfileId)
                        : null;

                    decimal leaveUnpaidCount = unpaidOrLeaveDays.Where(l => l.EmployeeId == emp.EmployeeId).Sum(l => l.TotalDays);
                    bool suspendedInsurance = isProbation ||
                                              emp.InsuranceProfile == null ||
                                              leaveUnpaidCount >= 14m ||
                                              (empInsAdj != null && (empInsAdj.ChangeType == "Suspend" || empInsAdj.ChangeType == "Decrease"));

                    decimal insBase = empInsAdj?.InsuranceSalaryBase ?? Math.Min(contract?.InsuranceSalary ?? baseSalary, prm.BhxhMaxCeiling);
                    insBase = Math.Min(insBase, prm.BhxhMaxCeiling);
                    decimal insuranceDeduct = suspendedInsurance ? 0m : RoundVnd(insBase * (prm.EmployeeInsuranceRate / 100m));
                    decimal unionFee = isProbation || actualDays == 0 ? 0m : RoundVnd(Math.Min(insBase * (prm.UnionFeeEmployeeRate / 100m), 234000m));

                    // 6. Thuế TNCN theo biểu thuế cấu hình động
                    decimal otExempt = RoundVnd(hourlyRate * (
                        otNormalHrs * Math.Max(0m, prm.OtNormalMultiplier - 1m) +
                        otWeekendHrs * Math.Max(0m, prm.OtWeekendMultiplier - 1m) +
                        otHolidayHrs * Math.Max(0m, prm.OtHolidayMultiplier - 1m)));

                    decimal exemptIncome = otExempt + nonTaxableWelfare + nightShiftPay;
                    decimal taxableIncome = Math.Max(0m, grossSalary - exemptIncome);

                    int approvedDepCount = emp.Dependents.Count(d =>
                        d.IsApproved && d.EffectiveFrom <= periodEnd && (!d.EffectiveTo.HasValue || d.EffectiveTo.Value >= periodStart));

                    var taxResult = CalculatePitDetail(emp, isProbation, taxableIncome, exemptIncome, insuranceDeduct, approvedDepCount, prm, storeData.TaxBrackets);
                    if (string.IsNullOrWhiteSpace(emp.TaxCode))
                    {
                        note = (note == null ? "" : note + " | ") + "Lưu ý: Nhân sự chưa cập nhật Mã số thuế cá nhân";
                    }

                    decimal netSalary = RoundVnd(grossSalary - insuranceDeduct - taxResult.TaxPayable - unionFee - disciplineDeduct - advanceDeduct, roundUnit);

                    var existingDetail = payrollPeriod.PayrollDetails.FirstOrDefault(d => d.EmployeeId == emp.EmployeeId);
                    string? preservedExplanation = existingDetail?.ExplanationNote;
                    if (existingDetail != null)
                    {
                        if (existingDetail.TaxCalculationDetail != null)
                        {
                            _db.TaxCalculationDetails.Remove(existingDetail.TaxCalculationDetail);
                        }
                        _db.PayrollDetails.Remove(existingDetail);
                        await _db.SaveChangesAsync();
                    }

                    var detail = new PayrollDetail
                    {
                        PayrollPeriodId = payrollPeriod.PayrollPeriodId,
                        EmployeeId = emp.EmployeeId,
                        SalaryFormulaId = formula.FormulaId,
                        InsuranceAdjustmentId = empInsAdj?.InsuranceAdjustmentId,
                        ActualWorkDays = actualDays,
                        TimeSalary = timeSalary,
                        OvertimePay = otPay,
                        NightShiftAllowance = nightShiftPay,
                        KpiPerformancePay = kpiPay,
                        AllowanceTotal = allowanceTotal,
                        BonusTotal = bonusTotal,
                        AdvanceDeduction = advanceDeduct,
                        OtherDeduction = disciplineDeduct,
                        GrossSalary = grossSalary,
                        InsuranceDeduction = insuranceDeduct,
                        PersonalIncomeTaxAmount = taxResult.TaxPayable,
                        UnionFee = unionFee,
                        NetSalary = netSalary,
                        EncryptedFinancialPayload = _enc.Encrypt($"Emp={emp.EmployeeCode};Gross={grossSalary};Net={netSalary};PIT={taxResult.TaxPayable}"),
                        IsNegativeFlag = netSalary <= 0,
                        ExplanationNote = note ?? preservedExplanation
                    };

                    _db.PayrollDetails.Add(detail);
                    await _db.SaveChangesAsync();

                    taxResult.PayrollDetailId = detail.PayrollDetailId;
                    _db.TaxCalculationDetails.Add(taxResult);
                    await _db.SaveChangesAsync();
                }

                var allDetails = await _db.PayrollDetails.Where(d => d.PayrollPeriodId == payrollPeriod.PayrollPeriodId).ToListAsync();
                payrollPeriod.TotalGrossAmount = allDetails.Sum(d => d.GrossSalary);
                payrollPeriod.TotalNetAmount = allDetails.Sum(d => d.NetSalary);
                await _db.SaveChangesAsync();

                await _audit.LogAsync("PAYROLL_CALCULATE", "PayrollPeriods", $"{month:D2}/{year}", null,
                    $"Tính lương {employees.Count} nhân sự; Tổng Gross={payrollPeriod.TotalGrossAmount:N0}; Tổng Net={payrollPeriod.TotalNetAmount:N0}");
                await tx.CommitAsync();

                return (true, $"Tính toán tiền lương kỳ {month:D2}/{year} hoàn tất cho {employees.Count} nhân sự", false);
            }
            catch
            {
                await tx.RollbackAsync();
                await _audit.LogAsync("PAYROLL_CALC_ERROR", "PayrollPeriods", $"{month:D2}/{year}", null, "Rollback phiên tính lương do lỗi hệ thống");
                return (false, "Tính lương thất bại do lỗi hệ thống, vui lòng thực hiện lại", false);
            }
        }

        public TaxCalculationDetail CalculatePitDetail(
            Employee emp,
            bool isShortOrProbationContract,
            decimal taxableIncome,
            decimal exemptIncome,
            decimal insuranceDeduct,
            int dependentCount,
            PayrollParametersDto prm,
            List<TaxBracketConfigItem>? dynamicBrackets = null)
        {
            if (emp.IsNonResident)
            {
                decimal tax20 = RoundVnd(taxableIncome * 0.20m);
                return new TaxCalculationDetail
                {
                    TaxableIncome = taxableIncome,
                    ExemptIncome = exemptIncome,
                    PersonalDeduction = 0m,
                    DependentCount = 0,
                    DependentDeduction = 0m,
                    InsuranceDeduction = 0m,
                    AssessableIncome = taxableIncome,
                    TaxMethod = "NonResident20",
                    TaxPayable = tax20,
                    TaxBracketBreakdownJson = JsonSerializer.Serialize(new[] { "Không cư trú: 20% trên thu nhập chịu thuế" })
                };
            }

            if (isShortOrProbationContract)
            {
                decimal tax10 = taxableIncome >= 2000000m ? RoundVnd(taxableIncome * 0.10m) : 0m;
                return new TaxCalculationDetail
                {
                    TaxableIncome = taxableIncome,
                    ExemptIncome = exemptIncome,
                    PersonalDeduction = 0m,
                    DependentCount = 0,
                    DependentDeduction = 0m,
                    InsuranceDeduction = 0m,
                    AssessableIncome = taxableIncome,
                    TaxMethod = "Flat10",
                    TaxPayable = tax10,
                    TaxBracketBreakdownJson = JsonSerializer.Serialize(new[] { taxableIncome >= 2000000m ? "Khấu trừ 10% tại nguồn (Thu nhập >= 2 triệu)" : "Chưa đến ngưỡng 2 triệu (0 VND)" })
                };
            }

            decimal personalDed = prm.PersonalTaxDeduction;
            decimal depDed = dependentCount * prm.DependentTaxDeduction;
            decimal assessable = Math.Max(0m, taxableIncome - personalDed - depDed - insuranceDeduct);

            var sortedCfg = (dynamicBrackets != null && dynamicBrackets.Count >= 5)
                ? dynamicBrackets.OrderBy(b => b.BracketNumber).ToList()
                : AppJsonStore.CreateDefaultSeed().TaxBrackets;

            decimal totalTax = 0m;
            var breakdown = new List<string>();

            foreach (var b in sortedCfg)
            {
                decimal lower = b.LowerBound;
                decimal upper = b.UpperBound ?? decimal.MaxValue;
                decimal rate = b.TaxRatePercent / 100m;
                if (assessable <= lower) break;

                decimal slice = Math.Min(assessable, upper) - lower;
                decimal sliceTax = RoundVnd(slice * rate);
                totalTax += sliceTax;
                string rangeText = b.UpperBound.HasValue
                    ? $"Bậc {b.BracketNumber} ({lower / 1000000m:0.#} - {b.UpperBound.Value / 1000000m:0.#} triệu - {b.TaxRatePercent:0.#}%)"
                    : $"Bậc {b.BracketNumber} (Trên {lower / 1000000m:0.#} triệu - {b.TaxRatePercent:0.#}%)";
                breakdown.Add($"{rangeText}: {slice:N0} × {b.TaxRatePercent:0.#}% = {sliceTax:N0} VND");
            }

            return new TaxCalculationDetail
            {
                TaxableIncome = taxableIncome,
                ExemptIncome = exemptIncome,
                PersonalDeduction = personalDed,
                DependentCount = dependentCount,
                DependentDeduction = depDed,
                InsuranceDeduction = insuranceDeduct,
                AssessableIncome = assessable,
                TaxMethod = "Progressive5",
                TaxPayable = RoundVnd(totalTax),
                TaxBracketBreakdownJson = JsonSerializer.Serialize(breakdown)
            };
        }
    }
}
