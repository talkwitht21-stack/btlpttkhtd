using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Hồ sơ sổ Bảo hiểm xã hội (10 chữ số) và thẻ Bảo hiểm y tế gốc của nhân sự.
    /// </summary>
    [Table("InsuranceProfiles")]
    public class InsuranceProfile
    {
        [Key]
        public int InsuranceProfileId { get; set; }

        [Display(Name = "Nhân viên")]
        public int EmployeeId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mã số BHXH (10 chữ số).")]
        [StringLength(20)]
        [Display(Name = "Mã số BHXH (10 số)")]
        public string SocialInsuranceNumber { get; set; } = "";

        [StringLength(255)]
        public string? SocialInsuranceEncrypted { get; set; }

        [StringLength(30)]
        [Display(Name = "Số thẻ BHYT")]
        public string? HealthCardNumber { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mã nơi đăng ký KCB ban đầu.")]
        [StringLength(30)]
        [Display(Name = "Mã nơi KCB ban đầu")]
        public string HospitalCode { get; set; } = "";

        [StringLength(150)]
        [Display(Name = "Tên cơ sở KCB ban đầu")]
        public string? HospitalName { get; set; }

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Hạn thẻ BHYT")]
        public DateTime? CardExpiryDate { get; set; }

        public Employee? Employee { get; set; }
        public List<InsuranceAdjustment> InsuranceAdjustments { get; set; } = new();
    }
}
