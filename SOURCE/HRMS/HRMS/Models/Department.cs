using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Cây cơ cấu tổ chức đa cấp tối đa 6 cấp bậc, đảm bảo cấu trúc phân cấp không tạo chu trình.
    /// </summary>
    [Table("Departments")]
    public class Department
    {
        [Key]
        public int DepartmentId { get; set; }

        [Display(Name = "Đơn vị trực thuộc (Cha)")]
        public int? ParentDepartmentId { get; set; }

        [Display(Name = "Trưởng đơn vị")]
        public int? ManagerEmployeeId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập mã đơn vị.")]
        [StringLength(30)]
        [Display(Name = "Mã đơn vị")]
        public string DepartmentCode { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập tên đơn vị.")]
        [StringLength(150)]
        [Display(Name = "Tên đơn vị")]
        public string DepartmentName { get; set; } = "";

        [Required]
        [StringLength(30)]
        [Display(Name = "Phân loại đơn vị")]
        public string UnitType { get; set; } = "Department"; // Company, Branch, Division, Department, Team

        [Required]
        [StringLength(30)]
        [Display(Name = "Mã trung tâm chi phí")]
        public string CostCenterCode { get; set; } = "CC-GEN";

        [Required]
        [StringLength(20)]
        [Display(Name = "Vùng lương tối thiểu")]
        public string RegionZone { get; set; } = "Vùng I";

        [Display(Name = "Vĩ độ GPS văn phòng")]
        public double OfficeLatitude { get; set; } = 20.9756;

        [Display(Name = "Kinh độ GPS văn phòng")]
        public double OfficeLongitude { get; set; } = 105.8189;

        [Display(Name = "Bán kính GPS cho phép (m)")]
        public int AllowedRadiusMeters { get; set; } = 350;

        [StringLength(50)]
        [Display(Name = "Dải IP Wi-Fi nội bộ")]
        public string? AllowedWifiIpPrefix { get; set; } = "192.168.";

        [Range(1, 6, ErrorMessage = "Cây cơ cấu tổ chức tối đa 6 cấp bậc.")]
        [Display(Name = "Cấp bậc tổ chức")]
        public int HierarchyLevel { get; set; } = 1;

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày hiệu lực")]
        public DateTime EffectiveDate { get; set; } = DateTime.Today;

        [Required]
        [StringLength(20)]
        [Display(Name = "Trạng thái")]
        public string DepartmentStatus { get; set; } = "Active";

        public Department? ParentDepartment { get; set; }
        public List<Department> SubDepartments { get; set; } = new();
        public Employee? ManagerEmployee { get; set; }
        public List<Position> Positions { get; set; } = new();
        public List<Employee> Employees { get; set; } = new();
    }
}
