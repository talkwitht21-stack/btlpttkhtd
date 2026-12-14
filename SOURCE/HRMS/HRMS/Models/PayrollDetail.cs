using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Kết quả tính toán tiền lương chi tiết của từng nhân sự trong kỳ thanh toán.
    /// </summary>
    [Table("PayrollDetails")]
    public class PayrollDetail
    {
        [Key]
        public int PayrollDetailId { get; set; }

        public int PayrollPeriodId { get; set; }
        public int EmployeeId { get; set; }
        public int SalaryFormulaId { get; set; }
        public int? InsuranceAdjustmentId { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Ngày công thực tế")]
        public decimal ActualWorkDays { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương thời gian")]
        public decimal TimeSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương tăng ca")]
        public decimal OvertimePay { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Phụ cấp ca đêm")]
        public decimal NightShiftAllowance { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương hiệu quả KPI")]
        public decimal KpiPerformancePay { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Tổng phụ cấp")]
        public decimal AllowanceTotal { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Tổng thưởng / phúc lợi")]
        public decimal BonusTotal { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Khấu trừ tạm ứng")]
        public decimal AdvanceDeduction { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Khấu trừ khác / Kỷ luật")]
        public decimal OtherDeduction { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Tổng thu nhập (Gross)")]
        public decimal GrossSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Trích BHXH-YT-TN (NLĐ 10,5%)")]
        public decimal InsuranceDeduction { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Thuế TNCN khấu trừ")]
        public decimal PersonalIncomeTaxAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Kinh phí công đoàn")]
        public decimal UnionFee { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương thực lĩnh (Net)")]
        public decimal NetSalary { get; set; }

        [StringLength(600)]
        public string? EncryptedFinancialPayload { get; set; }

        [Display(Name = "Cảnh báo thực lĩnh <= 0")]
        public bool IsNegativeFlag { get; set; }

        [StringLength(500)]
        [Display(Name = "Giải trình / Ghi chú tách kỳ")]
        public string? ExplanationNote { get; set; }

        public PayrollPeriod? PayrollPeriod { get; set; }
        public Employee? Employee { get; set; }
        public SalaryFormula? SalaryFormula { get; set; }
        public InsuranceAdjustment? InsuranceAdjustment { get; set; }
        public TaxCalculationDetail? TaxCalculationDetail { get; set; }
    }
}
