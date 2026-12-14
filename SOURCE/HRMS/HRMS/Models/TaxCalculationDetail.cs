using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Bảng diễn giải chi tiết tính thuế TNCN theo Luật Thuế TNCN số 109/2025/QH15.
    /// Giảm trừ bản thân: 15.500.000 VND/tháng; Người phụ thuộc: 6.200.000 VND/người/tháng.
    /// </summary>
    [Table("TaxCalculationDetails")]
    public class TaxCalculationDetail
    {
        [Key]
        public int TaxCalculationId { get; set; }

        public int PayrollDetailId { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Thu nhập chịu thuế")]
        public decimal TaxableIncome { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Thu nhập miễn thuế")]
        public decimal ExemptIncome { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Giảm trừ bản thân")]
        public decimal PersonalDeduction { get; set; } = 15500000m;

        [Display(Name = "Số người phụ thuộc")]
        public int DependentCount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Giảm trừ người phụ thuộc")]
        public decimal DependentDeduction { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Giảm trừ bảo hiểm bắt buộc")]
        public decimal InsuranceDeduction { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Thu nhập tính thuế")]
        public decimal AssessableIncome { get; set; }

        /// <summary>
        /// Phương pháp tính: Progressive5 (Lũy tiến 5 bậc), Flat10 (Khấu trừ 10% HĐ < 3 tháng / thử việc), NonResident20 (Không cư trú 20%).
        /// </summary>
        [Required]
        [StringLength(25)]
        [Display(Name = "Phương pháp tính thuế")]
        public string TaxMethod { get; set; } = "Progressive5";

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Thuế TNCN phải nộp")]
        public decimal TaxPayable { get; set; }

        public string? TaxBracketBreakdownJson { get; set; }

        public PayrollDetail? PayrollDetail { get; set; }
    }
}
