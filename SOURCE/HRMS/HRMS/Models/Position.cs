using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Danh mục vị trí chức danh công việc, khung lương và hạn mức định biên nhân sự.
    /// </summary>
    [Table("Positions")]
    public class Position
    {
        [Key]
        public int PositionId { get; set; }

        [Display(Name = "Đơn vị quản lý")]
        public int DepartmentId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mã chức danh.")]
        [StringLength(30)]
        [Display(Name = "Mã chức danh")]
        public string PositionCode { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập tên chức danh.")]
        [StringLength(150)]
        [Display(Name = "Tên chức danh")]
        public string PositionTitle { get; set; } = "";

        [Range(0, 10000)]
        [Display(Name = "Định biên tối đa")]
        public int HeadcountLimit { get; set; } = 5;

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương tối thiểu chức danh")]
        public decimal MinSalary { get; set; } = 5310000m;

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương tối đa chức danh")]
        public decimal MaxSalary { get; set; } = 30000000m;

        [Required]
        [StringLength(100)]
        [Display(Name = "Dải lương chức danh")]
        public string SalaryRange { get; set; } = "";

        /// <summary>
        /// Nhóm trình độ để kiểm tra thời gian thử việc tối đa theo Điều 25 Bộ luật Lao động 2019:
        /// Manager (180 ngày), CollegeOrAbove (60 ngày), Intermediate (30 ngày), Other (6 ngày).
        /// </summary>
        [Required]
        [StringLength(30)]
        [Display(Name = "Nhóm trình độ chuẩn")]
        public string EducationLevel { get; set; } = "CollegeOrAbove";

        public Department? Department { get; set; }
        public List<Employee> Employees { get; set; } = new();
        public List<RecruitmentRequest> RecruitmentRequests { get; set; } = new();
    }
}
