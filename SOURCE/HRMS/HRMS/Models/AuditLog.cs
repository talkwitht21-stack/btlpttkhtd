using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Nhật ký kiểm toán toàn hệ thống ở chế độ chỉ ghi thêm (Append-only).
    /// Được bảo vệ bởi Trigger SQL chặn tuyệt đối lệnh UPDATE và DELETE.
    /// </summary>
    [Table("AuditLogs")]
    public class AuditLog
    {
        [Key]
        public long LogId { get; set; }

        public int? AccountId { get; set; }

        [Required]
        [StringLength(100)]
        [Display(Name = "Hành động")]
        public string ActionName { get; set; } = "";

        [Required]
        [StringLength(80)]
        [Display(Name = "Bảng tác động")]
        public string TargetTable { get; set; } = "";

        [Required]
        [StringLength(80)]
        [Display(Name = "Khóa bản ghi")]
        public string RecordKey { get; set; } = "";

        [Display(Name = "Giá trị cũ")]
        public string? OldValue { get; set; }

        [Display(Name = "Giá trị mới")]
        public string? NewValue { get; set; }

        [StringLength(50)]
        [Display(Name = "Địa chỉ IP")]
        public string? IpAddress { get; set; }

        [Display(Name = "Thời điểm thực hiện")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public UserAccount? UserAccount { get; set; }
    }
}
