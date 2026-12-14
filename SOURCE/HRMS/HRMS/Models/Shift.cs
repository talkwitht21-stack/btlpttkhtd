using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Danh mục ca làm việc hành chính, ca xoay, ca đêm.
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

        [Display(Name = "Giờ bắt đầu")]
        public TimeSpan StartTime { get; set; } = new TimeSpan(8, 0, 0);

        [Display(Name = "Giờ kết thúc")]
        public TimeSpan EndTime { get; set; } = new TimeSpan(17, 0, 0);

        [Column(TypeName = "decimal(4,2)")]
        [Display(Name = "Số giờ công chuẩn")]
        public decimal StandardHours { get; set; } = 8.0m;

        [Display(Name = "Ca đêm")]
        public bool IsNightShift { get; set; }

        public List<AttendanceRecord> AttendanceRecords { get; set; } = new();
    }
}
