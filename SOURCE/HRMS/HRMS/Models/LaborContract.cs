using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Hợp đồng lao động và Phụ lục hợp đồng theo Bộ luật Lao động 2019.
    /// Ràng buộc pháp lý: Lương thử việc tối thiểu 85% lương chính thức; tối đa 02 HĐLĐ xác định thời hạn liên tiếp.
    /// </summary>
    [Table("LaborContracts")]
    public class LaborContract
    {
        [Key]
        public int ContractId { get; set; }

        [Display(Name = "Nhân viên")]
        public int EmployeeId { get; set; }

        [Display(Name = "Hợp đồng gốc (nếu là Phụ lục)")]
        public int? ParentContractId { get; set; }

        [Display(Name = "Người phê duyệt")]
        public int? ApprovedByEmployeeId { get; set; }

        [Required(ErrorMessage = "Vui lòng nhập số hợp đồng.")]
        [StringLength(40)]
        [Display(Name = "Số hợp đồng")]
        public string ContractNumber { get; set; } = "";

        /// <summary>
        /// Loại hợp đồng: Probation (Thử việc), FixedTerm (Xác định thời hạn),
        /// Indefinite (Không xác định thời hạn), Appendix (Phụ lục hợp đồng).
        /// </summary>
        [Required]
        [StringLength(30)]
        [Display(Name = "Loại hợp đồng")]
        public string ContractType { get; set; } = "FixedTerm";

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày bắt đầu hiệu lực")]
        public DateTime StartDate { get; set; } = DateTime.Today;

        [Column(TypeName = "date")]
        [DataType(DataType.Date)]
        [Display(Name = "Ngày kết thúc")]
        public DateTime? EndDate { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Mức lương chính thức")]
        public decimal OfficialSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Mức lương thử việc")]
        public decimal? ProbationSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Lương đóng BHXH")]
        public decimal InsuranceSalary { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Tổng phụ cấp cố định")]
        public decimal AllowanceAmount { get; set; }

        [StringLength(500)]
        public string? SalaryEncryptedPayload { get; set; }

        [StringLength(300)]
        [Display(Name = "Bản scan HĐLĐ")]
        public string? ScanFilePath { get; set; }

        [Display(Name = "Nhãn cảnh báo sắp hết hạn")]
        public bool IsExpiringSoon { get; set; }

        [StringLength(500)]
        [Display(Name = "Lý do từ chối")]
        public string? RejectReason { get; set; }

        /// <summary>
        /// Trạng thái: Draft (Bản nháp), PendingApproval (Chờ duyệt), Active (Đang hiệu lực),
        /// ExpiringSoon (Sắp hết hạn), Expired (Hết hiệu lực), Terminated (Đã chấm dứt), Rejected (Bị từ chối).
        /// </summary>
        [Required]
        [StringLength(25)]
        [Display(Name = "Trạng thái hợp đồng")]
        public string ContractStatus { get; set; } = "Draft";

        public Employee? Employee { get; set; }
        public LaborContract? ParentContract { get; set; }
        public List<LaborContract> Appendices { get; set; } = new();
        public Employee? ApprovedByEmployee { get; set; }
    }
}
