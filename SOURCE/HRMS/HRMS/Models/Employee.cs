using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Hồ sơ nhân sự trung tâm lưu trữ thông tin hành chính, học vấn, ngạch bậc lương, hợp đồng, thuế và ngân hàng.
    /// </summary>
    [Table("Employees")]
    public class Employee
    {
        [Key]
        public int EmployeeId { get; set; }

        [Display(Name = "Phòng ban")]
        public int DepartmentId { get; set; }

        [Display(Name = "Chức danh")]
        public int PositionId { get; set; }

        [Required]
        [StringLength(25)]
        [Display(Name = "Mã nhân viên")]
        public string EmployeeCode { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
        [StringLength(120)]
        [Display(Name = "Họ và tên")]
        public string FullName { get; set; } = "";

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày sinh")]
        public DateTime DateOfBirth { get; set; } = new DateTime(1998, 1, 1);

        [Required]
        [StringLength(15)]
        [Display(Name = "Giới tính")]
        public string Gender { get; set; } = "Male";

        [Required]
        [StringLength(255)]
        [Display(Name = "Số CCCD (Mã hóa AES-256)")]
        public string NationalIdEncrypted { get; set; } = "";

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày cấp CCCD")]
        public DateTime? NationalIdIssueDate { get; set; }

        [StringLength(150)]
        [Display(Name = "Nơi cấp CCCD")]
        public string? NationalIdIssuePlace { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập số điện thoại.")]
        [StringLength(20)]
        [Display(Name = "Số điện thoại")]
        public string PhoneNumber { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập email công việc.")]
        [EmailAddress(ErrorMessage = "Email không đúng định dạng.")]
        [StringLength(120)]
        [Display(Name = "Email công việc")]
        public string WorkEmail { get; set; } = "";

        [StringLength(300)]
        [Display(Name = "Địa chỉ liên hệ")]
        public string? Address { get; set; }

        [StringLength(20)]
        [Display(Name = "Tình trạng hôn nhân")]
        public string? MaritalStatus { get; set; } = "Single";

        [StringLength(60)]
        [Display(Name = "Trình độ học vấn")]
        public string EducationDegree { get; set; } = "Đại học";

        [StringLength(120)]
        [Display(Name = "Chuyên ngành đào tạo")]
        public string? MajorName { get; set; } = "Quản trị & Công nghệ";

        [StringLength(20)]
        [Display(Name = "Ngạch lương")]
        public string SalaryGradeCode { get; set; } = "Ngạch D";

        [Range(1, 10)]
        [Display(Name = "Bậc lương")]
        public int SalaryStepNumber { get; set; } = 1;

        [StringLength(20)]
        [Display(Name = "Mã số thuế cá nhân")]
        public string? TaxCode { get; set; }

        [Display(Name = "Cá nhân không cư trú")]
        public bool IsNonResident { get; set; }

        [StringLength(255)]
        [Display(Name = "Số TK ngân hàng (Mã hóa AES-256)")]
        public string? BankAccountEncrypted { get; set; }

        [StringLength(120)]
        [Display(Name = "Tên ngân hàng")]
        public string? BankName { get; set; }

        [StringLength(300)]
        [Display(Name = "Ảnh thẻ")]
        public string? AvatarPath { get; set; }

        [StringLength(300)]
        [Display(Name = "Tệp scan hồ sơ")]
        public string? DocumentPath { get; set; }

        [Display(Name = "Đồng ý xử lý dữ liệu cá nhân (NĐ 13/2023)")]
        public bool DataProcessingConsent { get; set; } = true;

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Phép tồn năm trước chuyển sang")]
        public decimal CarryOverLeaveDays { get; set; } = 0m;

        [Column(TypeName = "decimal(5,2)")]
        [Display(Name = "Quỹ phép nghỉ bù tăng ca")]
        public decimal CompensatoryLeaveDays { get; set; } = 0m;

        public string? PendingProfileJson { get; set; }

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày vào làm")]
        public DateTime HireDate { get; set; } = DateTime.Today;

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày nghỉ việc")]
        public DateTime? ResignationDate { get; set; }

        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái làm việc")]
        public string WorkStatus { get; set; } = "Active";

        public Department? Department { get; set; }
        public Position? Position { get; set; }
        public UserAccount? UserAccount { get; set; }
        public InsuranceProfile? InsuranceProfile { get; set; }

        public List<Dependent> Dependents { get; set; } = new();
        public List<LaborContract> LaborContracts { get; set; } = new();
        public List<AttendanceRecord> AttendanceRecords { get; set; } = new();
        public List<LeaveRequest> LeaveRequests { get; set; } = new();
        public List<PerformanceReview> PerformanceReviews { get; set; } = new();
        public List<RewardDiscipline> RewardDisciplines { get; set; } = new();
        public List<PayrollDetail> PayrollDetails { get; set; } = new();
    }
}
