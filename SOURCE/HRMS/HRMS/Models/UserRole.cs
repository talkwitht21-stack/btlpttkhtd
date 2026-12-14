using System.ComponentModel.DataAnnotations.Schema;

namespace HRMS.Models
{
    /// <summary>
    /// Bảng liên kết gán một hoặc nhiều vai trò cho tài khoản người dùng.
    /// </summary>
    [Table("UserRoles")]
    public class UserRole
    {
        public int AccountId { get; set; }
        public int RoleId { get; set; }

        public UserAccount? UserAccount { get; set; }
        public Role? Role { get; set; }
    }
}
