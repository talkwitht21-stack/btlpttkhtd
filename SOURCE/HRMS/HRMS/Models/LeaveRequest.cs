using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Quản lý đơn từ trực tuyến, ủy quyền phê duyệt và hồ sơ nghỉ việc đa cấp.
    /// </summary>
    [Table("LeaveRequests")]
    public class LeaveRequest
    {
        [Key]
        public int LeaveRequestId { get; set; }

        [Display(Name = "Nhân viên")]
        public int EmployeeId { get; set; }

        [Display(Name = "Người phê duyệt")]
        public int? ApproverEmployeeId { get; set; }

        [Display(Name = "Người ủy quyền gốc")]
        public int? DelegatedFromEmployeeId { get; set; }

        /// <summary>
        /// Loại đơn: AnnualLeave, PersonalPaid, SickLeave, MaternityLeave, UnpaidLeave,
        /// LateEarly, AttendanceExplanation, BusinessTrip, Overtime, Resignation.
        /// </summary>
        [Required]
        [StringLength(30)]
        [Display(Name = "Loại đơn từ")]
        public string RequestType { get; set; } = "AnnualLeave";

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Từ ngày")]
        public DateTime FromDate { get; set; } = DateTime.Today;

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Đến ngày / Ngày làm việc cuối")]
        public DateTime ToDate { get; set; } = DateTime.Today;

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Tổng số ngày / giờ")]
        public decimal TotalDays { get; set; } = 1.0m;

        [Display(Name = "Quy đổi tăng ca sang nghỉ bù")]
        public bool IsCompensatoryOt { get; set; }

        [Display(Name = "Cấp duyệt hiện tại")]
        public int ApprovalStage { get; set; } = 1;

        [Required(ErrorMessage = "Vui lòng nhập lý do.")]
        [StringLength(1000)]
        [Display(Name = "Lý do")]
        public string Reason { get; set; } = "";

        [StringLength(300)]
        [Display(Name = "Tệp đính kèm")]
        public string? AttachmentPath { get; set; }

        [StringLength(500)]
        [Display(Name = "Lý do từ chối")]
        public string? RejectReason { get; set; }

        public string? OffboardingJson { get; set; }

        [Display(Name = "Thời điểm gửi đơn")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [Required]
        [StringLength(30)]
        [Display(Name = "Trạng thái đơn")]
        public string RequestStatus { get; set; } = "Pending";

        public Employee? Employee { get; set; }
        public Employee? ApproverEmployee { get; set; }
    }
}
