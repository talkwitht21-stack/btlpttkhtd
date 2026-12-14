using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Bản ghi phân ca và chấm công vào/ra hằng ngày của nhân sự.
    /// Tổ hợp (EmployeeId, WorkDate) là duy nhất để tự động lọc quẹt trùng từ máy chấm công.
    /// </summary>
    [Table("AttendanceRecords")]
    public class AttendanceRecord
    {
        [Key]
        public int AttendanceRecordId { get; set; }

        [Display(Name = "Kỳ bảng công")]
        public int TimesheetPeriodId { get; set; }

        [Display(Name = "Nhân viên")]
        public int EmployeeId { get; set; }

        [Display(Name = "Ca làm việc")]
        public int ShiftId { get; set; }

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày làm việc")]
        public DateTime WorkDate { get; set; }

        [Display(Name = "Giờ vào")]
        public DateTime? CheckInTime { get; set; }

        [Display(Name = "Giờ ra")]
        public DateTime? CheckOutTime { get; set; }

        [Display(Name = "Đi muộn (phút)")]
        public int LateMinutes { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Giờ tăng ca (OT)")]
        public decimal OvertimeHours { get; set; }

        /// <summary>
        /// Loại ngày áp dụng hệ số tăng ca BLLĐ 2019: Normal (150%), Weekend (200%), Holiday (300%).
        /// </summary>
        [Required]
        [StringLength(20)]
        [Display(Name = "Loại ngày")]
        public string DayType { get; set; } = "Normal";

        [Column(TypeName = "decimal(4,2)")]
        [Display(Name = "Công quy đổi")]
        public decimal WorkUnit { get; set; } = 1.0m;

        [StringLength(300)]
        [Display(Name = "Ghi chú / Lý do điều chỉnh")]
        public string? AdjustReason { get; set; }

        public TimesheetPeriod? TimesheetPeriod { get; set; }
        public Employee? Employee { get; set; }
        public Shift? Shift { get; set; }
    }
}
