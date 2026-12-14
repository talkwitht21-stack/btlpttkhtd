using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Danh sách biến động BHXH, BHYT, BHTN hằng tháng theo Luật BHXH 2024 và Nghị định 161/2026/NĐ-CP.
    /// Trần lương đóng BHXH: 20 x 2.530.000 = 50.600.000 VND/tháng; tỷ lệ chuẩn DN 21,5% - NLĐ 10,5%.
    /// </summary>
    [Table("InsuranceAdjustments")]
    public class InsuranceAdjustment
    {
        [Key]
        public int InsuranceAdjustmentId { get; set; }

        [Display(Name = "Hồ sơ sổ BHXH")]
        public int InsuranceProfileId { get; set; }

        [Display(Name = "Người phê duyệt chốt")]
        public int? ApprovedByEmployeeId { get; set; }

        [Range(1, 12)]
        [Display(Name = "Tháng kê khai")]
        public int PeriodMonth { get; set; }

        [Range(2020, 2100)]
        [Display(Name = "Năm kê khai")]
        public int PeriodYear { get; set; }

        /// <summary>
        /// Nhóm biến động: Increase (Báo tăng), Decrease (Báo giảm), Suspend (Tạm dừng đóng >= 14 ngày), Adjust (Điều chỉnh mức đóng).
        /// </summary>
        [Required]
        [StringLength(25)]
        [Display(Name = "Loại biến động")]
        public string ChangeType { get; set; } = "Increase";

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Mức lương làm căn cứ đóng BHXH")]
        public decimal InsuranceSalaryBase { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Tỷ lệ DN đóng (%)")]
        public decimal EmployerRate { get; set; } = 21.50m;

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Tỷ lệ NLĐ đóng (%)")]
        public decimal EmployeeRate { get; set; } = 10.50m;

        [Display(Name = "Điều chỉnh thủ công")]
        public bool IsManual { get; set; }

        [StringLength(500)]
        [Display(Name = "Ghi chú phương án kê khai")]
        public string? Note { get; set; }

        [StringLength(500)]
        [Display(Name = "Lý do từ chối duyệt")]
        public string? RejectReason { get; set; }

        /// <summary>Trạng thái: Draft (Bản nháp), PendingApproval (Chờ duyệt), Finalized (Đã chốt), Rejected (Bị từ chối).</summary>
        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái danh sách")]
        public string AdjustmentStatus { get; set; } = "Draft";

        public InsuranceProfile? InsuranceProfile { get; set; }
        public Employee? ApprovedByEmployee { get; set; }
    }
}
