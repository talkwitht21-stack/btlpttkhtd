using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Tài khoản đăng nhập hệ thống, trạng thái khóa bảo mật và lịch khóa tự động khi nghỉ việc.
    /// </summary>
    [Table("UserAccounts")]
    public class UserAccount
    {
        [Key]
        public int AccountId { get; set; }

        [Display(Name = "Hồ sơ nhân viên")]
        public int? EmployeeId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập tên đăng nhập.")]
        [StringLength(50)]
        [Display(Name = "Tên đăng nhập")]
        public string Username { get; set; } = "";

        [Required]
        [StringLength(255)]
        [Display(Name = "Mật khẩu băm")]
        public string PasswordHash { get; set; } = "";

        [Display(Name = "Số lần đăng nhập sai")]
        public int FailedAttempts { get; set; } = 0;

        [Required]
        [StringLength(20)]
        [Display(Name = "Trạng thái tài khoản")]
        public string AccountStatus { get; set; } = "Active";

        [Display(Name = "Đăng nhập lần cuối")]
        public DateTime? LastLoginAt { get; set; }

        [Display(Name = "Thời điểm hẹn khóa tự động")]
        public DateTime? ScheduledLockAt { get; set; }

        public Employee? Employee { get; set; }
        public List<UserRole> UserRoles { get; set; } = new();
        public List<AuditLog> AuditLogs { get; set; } = new();
    }
}
