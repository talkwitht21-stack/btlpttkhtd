using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Kỳ bảng lương tháng, quy trình phê duyệt tuần tự 03 cấp (KTT -> GĐNS -> BGĐ) và khóa sổ đóng băng dữ liệu.
    /// Sử dụng RowVersion để kiểm soát xung đột đồng thời (Optimistic Locking).
    /// </summary>
    [Table("PayrollPeriods")]
    public class PayrollPeriod
    {
        [Key]
        public int PayrollPeriodId { get; set; }

        [Display(Name = "Kỳ bảng công liên kết")]
        public int TimesheetPeriodId { get; set; }

        [Range(1, 12)]
        [Display(Name = "Tháng")]
        public int PeriodMonth { get; set; }

        [Range(2020, 2100)]
        [Display(Name = "Năm")]
        public int PeriodYear { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Tổng quỹ lương Gross")]
        public decimal TotalGrossAmount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Tổng thực lĩnh Net")]
        public decimal TotalNetAmount { get; set; }

        /// <summary>
        /// Cấp phê duyệt hiện tại (0..3):
        /// 0 = Bản nháp / Mới trình; 1 = Kế toán trưởng đã duyệt; 2 = Giám đốc Nhân sự đã duyệt; 3 = Ban Giám đốc duyệt & Khóa sổ.
        /// </summary>
        [Range(0, 3)]
        [Display(Name = "Cấp đã duyệt")]
        public int ApprovalLevel { get; set; }

        /// <summary>
        /// Trạng thái: Draft, PendingAccountant, PendingHrDirector, PendingBoard, Locked, UnlockRequested.
        /// </summary>
        [Required]
        [StringLength(30)]
        [Display(Name = "Trạng thái bảng lương")]
        public string PayrollStatus { get; set; } = "Draft";

        [StringLength(500)]
        [Display(Name = "Lý do từ chối duyệt")]
        public string? RejectReason { get; set; }

        [StringLength(500)]
        [Display(Name = "Lý do xin mở khóa khẩn cấp")]
        public string? UnlockReason { get; set; }

        [Display(Name = "GĐ Nhân sự đồng thuận mở khóa")]
        public bool UnlockApprovedByHr { get; set; }

        [Display(Name = "Ban Giám đốc đồng thuận mở khóa")]
        public bool UnlockApprovedByBoard { get; set; }

        [Display(Name = "Đã xuất lệnh chi ngân hàng")]
        public bool IsBankExported { get; set; }

        [Display(Name = "Thời điểm phát hành phiếu lương")]
        public DateTime? PayslipsPublishedAt { get; set; }

        [Display(Name = "Thời điểm khóa sổ")]
        public DateTime? LockedAt { get; set; }

        [Timestamp]
        public byte[]? RowVersion { get; set; }

        public TimesheetPeriod? TimesheetPeriod { get; set; }
        public List<PayrollDetail> PayrollDetails { get; set; } = new();
    }
}
