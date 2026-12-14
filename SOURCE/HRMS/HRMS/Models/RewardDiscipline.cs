using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Quyết định nhân sự, khen thưởng, kỷ luật, phúc lợi, bổ nhiệm, điều chuyển, nâng ngạch bậc và điều chỉnh lương.
    /// </summary>
    [Table("RewardDisciplines")]
    public class RewardDiscipline
    {
        [Key]
        public int DecisionId { get; set; }

        [Required]
        [StringLength(40)]
        [Display(Name = "Số quyết định")]
        public string DecisionNumber { get; set; } = "";

        [Display(Name = "Nhân viên áp dụng")]
        public int EmployeeId { get; set; }

        [Display(Name = "Người lập đề xuất")]
        public int? ProposedByEmployeeId { get; set; }

        [Display(Name = "Người ký ban hành")]
        public int? ApproverEmployeeId { get; set; }

        /// <summary>
        /// Loại quyết định: Reward, Discipline, Suspension, Reinstatement,
        /// Welfare, Appointment, Transfer, GradePromotion, SalaryAdjustment, Termination.
        /// </summary>
        [Required]
        [StringLength(30)]
        [Display(Name = "Loại quyết định")]
        public string DecisionType { get; set; } = "Reward";

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Số tiền thưởng / phạt / phúc lợi")]
        public decimal Amount { get; set; }

        [Display(Name = "Phòng ban mới")]
        public int? NewDepartmentId { get; set; }

        [Display(Name = "Chức danh mới")]
        public int? NewPositionId { get; set; }

        [StringLength(20)]
        [Display(Name = "Ngạch lương mới")]
        public string? NewSalaryGrade { get; set; }

        [Display(Name = "Bậc lương mới")]
        public int? NewSalaryStep { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Mức lương cũ")]
        public decimal? OldSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Mức lương mới")]
        public decimal? NewSalary { get; set; }

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày hiệu lực")]
        public DateTime EffectiveDate { get; set; } = DateTime.Today;

        [Display(Name = "Tính thuế TNCN")]
        public bool IsTaxable { get; set; } = true;

        [Display(Name = "Đã đồng bộ hiệu lực vào Hồ sơ NV")]
        public bool IsAppliedToProfile { get; set; }

        [StringLength(300)]
        [Display(Name = "Tệp minh chứng đính kèm")]
        public string? EvidenceFilePath { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập nội dung / lý do quyết định.")]
        [StringLength(1000)]
        [Display(Name = "Nội dung / Lý do")]
        public string Reason { get; set; } = "";

        [StringLength(500)]
        [Display(Name = "Lý do từ chối")]
        public string? RejectReason { get; set; }

        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái quyết định")]
        public string DecisionStatus { get; set; } = "Draft";

        public Employee? Employee { get; set; }
        public Employee? ApproverEmployee { get; set; }
    }
}
