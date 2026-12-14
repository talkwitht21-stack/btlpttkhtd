using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Định nghĩa nhóm vai trò người dùng và phạm vi truy cập dữ liệu (Data Scope).
    /// DataScope nhận một trong 3 giá trị: Company (Toàn công ty), Department (Theo phòng ban), Self (Cá nhân).
    /// </summary>
    [Table("Roles")]
    public class Role
    {
        [Key]
        public int RoleId { get; set; }

        [Required(ErrorMessage = "Tên vai trò không được để trống.")]
        [StringLength(80)]
        [Display(Name = "Tên vai trò")]
        public string RoleName { get; set; } = "";

        [Required]
        [StringLength(20)]
        [Display(Name = "Phạm vi dữ liệu")]
        public string DataScope { get; set; } = "Self";

        [StringLength(300)]
        [Display(Name = "Mô tả vai trò")]
        public string? Description { get; set; }

        public List<RolePermission> RolePermissions { get; set; } = new();
        public List<UserRole> UserRoles { get; set; } = new();
    }
}
