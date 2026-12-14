using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Quản lý đơn từ trực tuyến (nghỉ phép, không lương, ốm đau, thai sản, tăng ca, công tác)
    /// và hồ sơ xin nghỉ việc đa cấp kèm danh mục bàn giao và tất toán tài chính.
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

        /// <summary>
        /// Loại đơn: AnnualLeave (Phép năm), PersonalPaid (Việc riêng hưởng lương), SickLeave (Nghỉ ốm BHXH),
        /// MaternityLeave (Thai sản), UnpaidLeave (Không lương), LateEarly (Đi muộn/Về sớm),
        /// BusinessTrip (Công tác), Overtime (Đăng ký tăng ca), Resignation (Đơn xin nghỉ việc).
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

        /// <summary>
        /// Dữ liệu chi tiết quy trình nghỉ việc (Offboarding): cờ nghỉ gấp, cam kết bồi thường,
        /// danh sách hạng mục bàn giao công việc/tài sản và bảng tính tất toán lương/phép/trợ cấp thôi việc.
        /// </summary>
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
