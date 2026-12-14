using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Phiếu chấm điểm và xếp loại hiệu suất công việc KPI/OKR định kỳ.
    /// </summary>
    [Table("PerformanceReviews")]
    public class PerformanceReview
    {
        [Key]
        public int ReviewId { get; set; }

        [Display(Name = "Nhân viên được đánh giá")]
        public int EmployeeId { get; set; }

        [Display(Name = "Người đánh giá")]
        public int? ReviewerEmployeeId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập kỳ đánh giá.")]
        [StringLength(50)]
        [Display(Name = "Kỳ đánh giá")]
        public string ReviewPeriodName { get; set; } = "";

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Điểm tự đánh giá")]
        public decimal? SelfScore { get; set; }

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Điểm KPI chính thức")]
        public decimal KpiScore { get; set; }

        [Required]
        [StringLength(10)]
        [Display(Name = "Xếp loại")]
        public string PerformanceGrade { get; set; } = "B";

        [Column(TypeName = "decimal(4,2)")]
        [Display(Name = "Hệ số lương hiệu quả")]
        public decimal PerformanceMultiplier { get; set; } = 1.00m;

        public string? CriteriaBreakdownJson { get; set; }

        [StringLength(200)]
        [Display(Name = "Đề xuất nhân sự liên thông")]
        public string? ActionRecommendation { get; set; }

        [StringLength(500)]
        [Display(Name = "Nhận xét đánh giá")]
        public string? Comments { get; set; }

        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái phiếu")]
        public string ReviewStatus { get; set; } = "SelfReview";

        public Employee? Employee { get; set; }
        public Employee? ReviewerEmployee { get; set; }
    }
}
