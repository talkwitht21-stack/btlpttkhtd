using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Quyết định nhân sự, khen thưởng, kỷ luật, phúc lợi, bổ nhiệm, điều chuyển và điều chỉnh lương.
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

        [Display(Name = "Người ký ban hành")]
        public int? ApproverEmployeeId { get; set; }

        /// <summary>
        /// Loại quyết định: Reward (Khen thưởng), Discipline (Kỷ luật trừ lương), Suspension (Tạm đình chỉ công tác),
        /// Welfare (Phúc lợi), Appointment (Bổ nhiệm), Transfer (Điều chuyển), SalaryAdjustment (Điều chỉnh lương), Termination (Chấm dứt HĐLĐ).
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

        [Required(ErrorMessage = "Vui lòng nhập nội dung / lý do quyết định.")]
        [StringLength(1000)]
        [Display(Name = "Nội dung / Lý do")]
        public string Reason { get; set; } = "";

        [StringLength(500)]
        [Display(Name = "Lý do từ chối")]
        public string? RejectReason { get; set; }

        /// <summary>
        /// Trạng thái: Draft (Bản nháp), PendingHrDirector (Chờ GĐ NS duyệt),
        /// PendingBoard (Chờ Ban GĐ ký), Approved (Đã ban hành), Rejected (Bị từ chối).
        /// </summary>
        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái quyết định")]
        public string DecisionStatus { get; set; } = "Draft";

        public Employee? Employee { get; set; }
        public Employee? ApproverEmployee { get; set; }
    }
}
