using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Hồ sơ người phụ thuộc giảm trừ gia cảnh thuế TNCN (6.200.000 VND/tháng).
    /// </summary>
    [Table("Dependents")]
    public class Dependent
    {
        [Key]
        public int DependentId { get; set; }

        [Display(Name = "Nhân viên")]
        public int EmployeeId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập họ tên người phụ thuộc.")]
        [StringLength(120)]
        [Display(Name = "Họ tên người phụ thuộc")]
        public string FullName { get; set; } = "";

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày sinh")]
        public DateTime? DateOfBirth { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập số CCCD/Mã định danh.")]
        [StringLength(30)]
        [Display(Name = "Số CCCD / Mã định danh")]
        public string NationalIdNumber { get; set; } = "";

        [Required]
        [StringLength(50)]
        [Display(Name = "Mối quan hệ")]
        public string Relationship { get; set; } = "Con";

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Giảm trừ từ ngày")]
        public DateTime EffectiveFrom { get; set; } = DateTime.Today;

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Giảm trừ đến ngày")]
        public DateTime? EffectiveTo { get; set; }

        [StringLength(300)]
        [Display(Name = "Tệp chứng từ minh chứng")]
        public string? DocumentPath { get; set; }

        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái thẩm định")]
        public string ApprovalStatus { get; set; } = "Approved"; // Pending, Approved, Rejected

        [StringLength(500)]
        [Display(Name = "Lý do từ chối")]
        public string? RejectReason { get; set; }

        [Display(Name = "Đã duyệt giảm trừ")]
        public bool IsApproved { get; set; }

        public Employee? Employee { get; set; }
    }
}
