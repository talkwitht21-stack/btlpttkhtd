using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Danh mục ca làm việc: Ca hành chính, Ca gãy, Ca xoay, Ca đêm.
    /// </summary>
    [Table("Shifts")]
    public class Shift
    {
        [Key]
        public int ShiftId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mã ca.")]
        [StringLength(20)]
        [Display(Name = "Mã ca")]
        public string ShiftCode { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập tên ca làm việc.")]
        [StringLength(100)]
        [Display(Name = "Tên ca làm việc")]
        public string ShiftName { get; set; } = "";

        [Required]
        [StringLength(30)]
        [Display(Name = "Mô hình ca")]
        public string ShiftModel { get; set; } = "Administrative"; // Administrative, Split, Rotating, Night

        [Display(Name = "Giờ bắt đầu")]
        public TimeSpan StartTime { get; set; } = new TimeSpan(8, 0, 0);

        [Display(Name = "Giờ kết thúc")]
        public TimeSpan EndTime { get; set; } = new TimeSpan(17, 0, 0);

        [Display(Name = "Bắt đầu nghỉ giữa ca")]
        public TimeSpan? BreakStartTime { get; set; } = new TimeSpan(12, 0, 0);

        [Display(Name = "Kết thúc nghỉ giữa ca")]
        public TimeSpan? BreakEndTime { get; set; } = new TimeSpan(13, 0, 0);

        [Column(TypeName = "decimal(4,2)")]
        [Display(Name = "Số giờ công chuẩn")]
        public decimal StandardHours { get; set; } = 8.0m;

        [Display(Name = "Ca đêm")]
        public bool IsNightShift { get; set; }

        [Column(TypeName = "decimal(4,2)")]
        [Display(Name = "Hệ số phụ cấp ca đêm")]
        public decimal NightAllowanceMultiplier { get; set; } = 1.30m;

        [Display(Name = "Đang áp dụng")]
        public bool IsActive { get; set; } = true;

        public List<AttendanceRecord> AttendanceRecords { get; set; } = new();
    }
}
