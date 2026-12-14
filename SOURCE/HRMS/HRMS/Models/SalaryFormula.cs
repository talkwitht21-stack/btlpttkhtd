using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Bộ công thức tính lương động kiểm soát theo phiên bản ngày hiệu lực.
    /// </summary>
    [Table("SalaryFormulas")]
    public class SalaryFormula
    {
        [Key]
        public int FormulaId { get; set; }

        [Display(Name = "Người phê duyệt")]
        public int? ApprovedByEmployeeId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mã công thức.")]
        [StringLength(30)]
        [Display(Name = "Mã công thức")]
        public string FormulaCode { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập tên công thức.")]
        [StringLength(150)]
        [Display(Name = "Tên công thức")]
        public string FormulaName { get; set; } = "";

        /// <summary>
        /// Nhóm đối tượng áp dụng: All (Toàn công ty), Probation (Thử việc), Official (Chính thức), Management (Cấp quản lý).
        /// </summary>
        [Required]
        [StringLength(30)]
        [Display(Name = "Nhóm đối tượng áp dụng")]
        public string TargetGroup { get; set; } = "All";

        [Required(ErrorMessage = "Vui lòng nhập biểu thức tính lương.")]
        [StringLength(1000)]
        [Display(Name = "Biểu thức tính tổng thu nhập")]
        public string ExpressionText { get; set; } = "";

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Hiệu lực từ ngày")]
        public DateTime EffectiveFrom { get; set; } = new DateTime(2026, 1, 1);

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Hiệu lực đến ngày")]
        public DateTime? EffectiveTo { get; set; }

        [StringLength(500)]
        [Display(Name = "Lý do từ chối")]
        public string? RejectReason { get; set; }

        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái")]
        public string FormulaStatus { get; set; } = "Draft";

        public Employee? ApprovedByEmployee { get; set; }
        public List<PayrollDetail> PayrollDetails { get; set; } = new();
    }
}
