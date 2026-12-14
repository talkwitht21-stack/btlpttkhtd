using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Hồ sơ nhân sự trung tâm lưu trữ thông tin hành chính, hợp đồng, thuế và ngân hàng của người lao động.
    /// Số CCCD và Số tài khoản ngân hàng được mã hóa chuẩn AES-256 theo Nghị định 13/2023/NĐ-CP.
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

        /// <summary>
        /// Đề xuất tự cập nhật thông tin cá nhân của nhân viên đang chờ bộ phận Nhân sự phê duyệt.
        /// </summary>
        public string? PendingProfileJson { get; set; }

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày vào làm")]
        public DateTime HireDate { get; set; } = DateTime.Today;

        /// <summary>
        /// Trạng thái làm việc: Probation (Đang thử việc), Active (Đang làm việc), OnLeave (Tạm nghỉ),
        /// Suspended (Tạm đình chỉ), Resigned (Đã nghỉ việc).
        /// </summary>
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
