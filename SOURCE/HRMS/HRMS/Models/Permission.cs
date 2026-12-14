using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Danh mục quyền thao tác chi tiết trên từng phân hệ chức năng.
    /// Tổ hợp (ModuleCode, ActionType) là duy nhất.
    /// </summary>
    [Table("Permissions")]
    public class Permission
    {
        [Key]
        public int PermissionId { get; set; }

        [Required]
        [StringLength(40)]
        [Display(Name = "Mã phân hệ")]
        public string ModuleCode { get; set; } = "";

        [Required]
        [StringLength(20)]
        [Display(Name = "Loại thao tác")]
        public string ActionType { get; set; } = "";

        [Required]
        [StringLength(200)]
        [Display(Name = "Mô tả quyền")]
        public string Description { get; set; } = "";

        public List<RolePermission> RolePermissions { get; set; } = new();
    }
}
