using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Phiếu yêu cầu tuyển dụng đối chiếu định biên và quản lý danh sách ứng viên dự tuyển.
    /// </summary>
    [Table("RecruitmentRequests")]
    public class RecruitmentRequest
    {
        [Key]
        public int RecruitmentRequestId { get; set; }

        [Required]
        [StringLength(30)]
        [Display(Name = "Mã phiếu yêu cầu")]
        public string RequestCode { get; set; } = "";

        [Display(Name = "Vị trí chức danh")]
        public int PositionId { get; set; }

        [Display(Name = "Người lập yêu cầu")]
        public int RequestedByEmployeeId { get; set; }

        [Display(Name = "Người phê duyệt")]
        public int? ApprovedByEmployeeId { get; set; }

        [Required]
        [StringLength(30)]
        [Display(Name = "Loại tuyển dụng")]
        public string RequestType { get; set; } = "NewInQuota";

        [Range(1, 500, ErrorMessage = "Số lượng cần tuyển phải từ 1 trở lên.")]
        [Display(Name = "Số lượng cần tuyển")]
        public int Quantity { get; set; } = 1;

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày dự kiến nhận việc")]
        public DateTime ExpectedStartDate { get; set; } = DateTime.Today.AddDays(20);

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Hạn hoàn thành tuyển")]
        public DateTime DeadlineDate { get; set; } = DateTime.Today.AddDays(30);

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương đề xuất từ")]
        public decimal SalaryMin { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương đề xuất đến")]
        public decimal SalaryMax { get; set; }

        [StringLength(500)]
        public string? SalaryRangeEncrypted { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mô tả công việc (JD).")]
        [StringLength(2000)]
        [Display(Name = "Mô tả công việc (JD)")]
        public string JobDescription { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập tiêu chuẩn ứng viên.")]
        [StringLength(2000)]
        [Display(Name = "Tiêu chuẩn ứng viên")]
        public string CandidateCriteria { get; set; } = "";

        [Display(Name = "Tuyển khẩn cấp (có xác nhận NS)")]
        public bool IsUrgentConfirmed { get; set; }

        [Display(Name = "Vượt định biên phòng ban")]
        public bool IsOverHeadcount { get; set; }

        [StringLength(1000)]
        [Display(Name = "Giải trình lý do vượt định biên")]
        public string? OverHeadcountReason { get; set; }

        [StringLength(300)]
        [Display(Name = "Tờ trình đính kèm")]
        public string? ProposalFilePath { get; set; }

        [StringLength(500)]
        [Display(Name = "Lý do từ chối")]
        public string? RejectReason { get; set; }

        /// <summary>
        /// Danh sách hồ sơ ứng viên, lịch phỏng vấn, điểm đánh giá và thư mời nhận việc gắn với phiếu YCTD (JSON).
        /// </summary>
        public string? CandidatesJson { get; set; }

        [Display(Name = "Ngày lập")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [Required]
        [StringLength(30)]
        [Display(Name = "Trạng thái phiếu")]
        public string RequestStatus { get; set; } = "Draft";

        public Position? Position { get; set; }
        public Employee? RequestedByEmployee { get; set; }
        public Employee? ApprovedByEmployee { get; set; }
    }
}
