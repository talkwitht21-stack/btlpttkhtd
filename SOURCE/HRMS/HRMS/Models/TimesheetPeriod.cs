using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Kỳ bảng công tháng và quy trình trình duyệt - khóa sổ công 2 bước.
    /// </summary>
    [Table("TimesheetPeriods")]
    public class TimesheetPeriod
    {
        [Key]
        public int TimesheetPeriodId { get; set; }

        [Range(1, 12)]
        [Display(Name = "Tháng")]
        public int PeriodMonth { get; set; }

        [Range(2020, 2100)]
        [Display(Name = "Năm")]
        public int PeriodYear { get; set; }

        [Column(TypeName = "decimal(4,1)")]
        [Display(Name = "Ngày công chuẩn tháng")]
        public decimal StandardWorkDays { get; set; } = 26.0m;

        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái chốt công")]
        public string ClosingStatus { get; set; } = "Open"; // Open, SubmittedByCb, Locked

        [Display(Name = "Chuyên viên tổng hợp trình khóa")]
        public int? SubmittedByEmployeeId { get; set; }

        [Display(Name = "Thời điểm trình khóa")]
        public DateTime? SubmittedAt { get; set; }

        [Display(Name = "Đã khóa sổ bảng công")]
        public bool IsLocked { get; set; }

        [Display(Name = "Người khóa sổ")]
        public int? LockedByEmployeeId { get; set; }

        [Display(Name = "Thời điểm khóa sổ")]
        public DateTime? LockedAt { get; set; }

        public Employee? LockedByEmployee { get; set; }
        public List<AttendanceRecord> AttendanceRecords { get; set; } = new();
        public PayrollPeriod? PayrollPeriod { get; set; }
    }
}
