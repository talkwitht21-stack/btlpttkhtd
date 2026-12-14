using HRMS.Models;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Data
{
    /// <summary>
    /// Ngữ cảnh cơ sở dữ liệu trung tâm của hệ thống Phần mềm Quản lý Nhân sự Công ty (HRMSDb).
    /// </summary>
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        // ==================== QUẢN TRỊ HỆ THỐNG & BẢO MẬT ====================
        public DbSet<Permission> Permissions { get; set; }
        public DbSet<Role> Roles { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }
        public DbSet<UserAccount> UserAccounts { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }

        // ==================== TỔ CHỨC, HỒ SƠ & TUYỂN DỤNG ====================
        public DbSet<Department> Departments { get; set; }
        public DbSet<Position> Positions { get; set; }
        public DbSet<RecruitmentRequest> RecruitmentRequests { get; set; }
        public DbSet<Employee> Employees { get; set; }
        public DbSet<Dependent> Dependents { get; set; }
        public DbSet<LaborContract> LaborContracts { get; set; }

        // ==================== QUẢN LÝ CHẤM CÔNG & ĐƠN TỪ ====================
        public DbSet<Shift> Shifts { get; set; }
        public DbSet<TimesheetPeriod> TimesheetPeriods { get; set; }
        public DbSet<AttendanceRecord> AttendanceRecords { get; set; }
        public DbSet<LeaveRequest> LeaveRequests { get; set; }

        // ==================== HIỆU SUẤT, PHÚC LỢI & QUYẾT ĐỊNH ====================
        public DbSet<PerformanceReview> PerformanceReviews { get; set; }
        public DbSet<RewardDiscipline> RewardDisciplines { get; set; }

        // ==================== QUẢN LÝ TIỀN LƯƠNG & THUẾ TNCN ====================
        public DbSet<SalaryFormula> SalaryFormulas { get; set; }
        public DbSet<PayrollPeriod> PayrollPeriods { get; set; }
        public DbSet<PayrollDetail> PayrollDetails { get; set; }
        public DbSet<TaxCalculationDetail> TaxCalculationDetails { get; set; }

        // ==================== QUẢN LÝ BẢO HIỂM XÃ HỘI ====================
        public DbSet<InsuranceProfile> InsuranceProfiles { get; set; }
        public DbSet<InsuranceAdjustment> InsuranceAdjustments { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // 1. Quản trị & Bảo mật
            modelBuilder.Entity<Permission>()
                .HasIndex(p => new { p.ModuleCode, p.ActionType })
                .IsUnique();

            modelBuilder.Entity<Role>()
                .HasIndex(r => r.RoleName)
                .IsUnique();

            modelBuilder.Entity<RolePermission>()
                .HasKey(rp => new { rp.RoleId, rp.PermissionId });
            modelBuilder.Entity<RolePermission>()
                .HasOne(rp => rp.Role).WithMany(r => r.RolePermissions)
                .HasForeignKey(rp => rp.RoleId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<RolePermission>()
                .HasOne(rp => rp.Permission).WithMany(p => p.RolePermissions)
                .HasForeignKey(rp => rp.PermissionId).OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<UserAccount>()
                .HasIndex(u => u.Username).IsUnique();
            modelBuilder.Entity<UserAccount>()
                .HasIndex(u => u.EmployeeId).IsUnique().HasFilter("[EmployeeId] IS NOT NULL");
            modelBuilder.Entity<UserAccount>()
                .HasOne(u => u.Employee).WithOne(e => e.UserAccount)
                .HasForeignKey<UserAccount>(u => u.EmployeeId).OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<UserRole>()
                .HasKey(ur => new { ur.AccountId, ur.RoleId });
            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.UserAccount).WithMany(u => u.UserRoles)
                .HasForeignKey(ur => ur.AccountId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.Role).WithMany(r => r.UserRoles)
                .HasForeignKey(ur => ur.RoleId).OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AuditLog>()
                .HasOne(a => a.UserAccount).WithMany(u => u.AuditLogs)
                .HasForeignKey(a => a.AccountId).OnDelete(DeleteBehavior.Restrict);

            // 2. Tổ chức, Hồ sơ & Tuyển dụng
            modelBuilder.Entity<Department>(entity =>
            {
                entity.HasIndex(d => d.DepartmentCode).IsUnique();
                entity.ToTable(t => t.HasCheckConstraint("CK_Departments_HierarchyLevel", "[HierarchyLevel] BETWEEN 1 AND 6"));
                entity.HasOne(d => d.ParentDepartment).WithMany(p => p.SubDepartments)
                    .HasForeignKey(d => d.ParentDepartmentId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(d => d.ManagerEmployee).WithMany()
                    .HasForeignKey(d => d.ManagerEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Position>(entity =>
            {
                entity.HasIndex(p => p.PositionCode).IsUnique();
                entity.HasOne(p => p.Department).WithMany(d => d.Positions)
                    .HasForeignKey(p => p.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<RecruitmentRequest>(entity =>
            {
                entity.HasIndex(r => r.RequestCode).IsUnique();
                entity.HasOne(r => r.Position).WithMany(p => p.RecruitmentRequests)
                    .HasForeignKey(r => r.PositionId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.RequestedByEmployee).WithMany()
                    .HasForeignKey(r => r.RequestedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.ApprovedByEmployee).WithMany()
                    .HasForeignKey(r => r.ApprovedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Employee>(entity =>
            {
                entity.HasIndex(e => e.EmployeeCode).IsUnique();
                entity.HasIndex(e => e.NationalIdEncrypted).IsUnique();
                entity.HasIndex(e => e.WorkEmail).IsUnique();
                entity.HasOne(e => e.Department).WithMany(d => d.Employees)
                    .HasForeignKey(e => e.DepartmentId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.Position).WithMany(p => p.Employees)
                    .HasForeignKey(e => e.PositionId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<Dependent>(entity =>
            {
                entity.HasIndex(d => d.NationalIdNumber).IsUnique();
                entity.HasOne(d => d.Employee).WithMany(e => e.Dependents)
                    .HasForeignKey(d => d.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LaborContract>(entity =>
            {
                entity.HasIndex(c => c.ContractNumber).IsUnique();
                entity.ToTable(t => t.HasCheckConstraint(
                    "CK_LaborContracts_ProbationSalary",
                    "[ProbationSalary] IS NULL OR [ProbationSalary] >= [OfficialSalary] * 0.85"));
                entity.HasOne(c => c.Employee).WithMany(e => e.LaborContracts)
                    .HasForeignKey(c => c.EmployeeId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(c => c.ParentContract).WithMany(p => p.Appendices)
                    .HasForeignKey(c => c.ParentContractId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(c => c.ApprovedByEmployee).WithMany()
                    .HasForeignKey(c => c.ApprovedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            // 3. Chấm công & Đơn từ
            modelBuilder.Entity<Shift>()
                .HasIndex(s => s.ShiftCode).IsUnique();

            modelBuilder.Entity<TimesheetPeriod>(entity =>
            {
                entity.HasIndex(t => new { t.PeriodMonth, t.PeriodYear }).IsUnique();
                entity.HasOne(t => t.LockedByEmployee).WithMany()
                    .HasForeignKey(t => t.LockedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<AttendanceRecord>(entity =>
            {
                entity.HasIndex(a => new { a.EmployeeId, a.WorkDate }).IsUnique();
                entity.HasOne(a => a.TimesheetPeriod).WithMany(t => t.AttendanceRecords)
                    .HasForeignKey(a => a.TimesheetPeriodId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.Employee).WithMany(e => e.AttendanceRecords)
                    .HasForeignKey(a => a.EmployeeId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.Shift).WithMany(s => s.AttendanceRecords)
                    .HasForeignKey(a => a.ShiftId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<LeaveRequest>(entity =>
            {
                entity.HasOne(l => l.Employee).WithMany(e => e.LeaveRequests)
                    .HasForeignKey(l => l.EmployeeId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(l => l.ApproverEmployee).WithMany()
                    .HasForeignKey(l => l.ApproverEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            // 4. Hiệu suất & Quyết định
            modelBuilder.Entity<PerformanceReview>(entity =>
            {
                entity.HasOne(p => p.Employee).WithMany(e => e.PerformanceReviews)
                    .HasForeignKey(p => p.EmployeeId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(p => p.ReviewerEmployee).WithMany()
                    .HasForeignKey(p => p.ReviewerEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<RewardDiscipline>(entity =>
            {
                entity.HasIndex(r => r.DecisionNumber).IsUnique();
                entity.HasOne(r => r.Employee).WithMany(e => e.RewardDisciplines)
                    .HasForeignKey(r => r.EmployeeId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(r => r.ApproverEmployee).WithMany()
                    .HasForeignKey(r => r.ApproverEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            // 5. Tiền lương & Thuế TNCN
            modelBuilder.Entity<SalaryFormula>(entity =>
            {
                entity.HasIndex(f => f.FormulaCode).IsUnique();
                entity.HasOne(f => f.ApprovedByEmployee).WithMany()
                    .HasForeignKey(f => f.ApprovedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PayrollPeriod>(entity =>
            {
                entity.HasIndex(p => p.TimesheetPeriodId).IsUnique();
                entity.HasIndex(p => new { p.PeriodMonth, p.PeriodYear }).IsUnique();
                entity.ToTable(t => t.HasCheckConstraint("CK_PayrollPeriods_ApprovalLevel", "[ApprovalLevel] BETWEEN 0 AND 3"));
                entity.HasOne(p => p.TimesheetPeriod).WithOne(t => t.PayrollPeriod)
                    .HasForeignKey<PayrollPeriod>(p => p.TimesheetPeriodId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PayrollDetail>(entity =>
            {
                entity.HasIndex(d => new { d.PayrollPeriodId, d.EmployeeId }).IsUnique();
                entity.HasOne(d => d.PayrollPeriod).WithMany(p => p.PayrollDetails)
                    .HasForeignKey(d => d.PayrollPeriodId).OnDelete(DeleteBehavior.Cascade);
                entity.HasOne(d => d.Employee).WithMany(e => e.PayrollDetails)
                    .HasForeignKey(d => d.EmployeeId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(d => d.SalaryFormula).WithMany(f => f.PayrollDetails)
                    .HasForeignKey(d => d.SalaryFormulaId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(d => d.InsuranceAdjustment).WithMany()
                    .HasForeignKey(d => d.InsuranceAdjustmentId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<TaxCalculationDetail>(entity =>
            {
                entity.HasIndex(t => t.PayrollDetailId).IsUnique();
                entity.HasOne(t => t.PayrollDetail).WithOne(d => d.TaxCalculationDetail)
                    .HasForeignKey<TaxCalculationDetail>(t => t.PayrollDetailId).OnDelete(DeleteBehavior.Cascade);
            });

            // 6. Bảo hiểm xã hội
            modelBuilder.Entity<InsuranceProfile>(entity =>
            {
                entity.HasIndex(i => i.EmployeeId).IsUnique();
                entity.HasIndex(i => i.SocialInsuranceNumber).IsUnique();
                entity.HasOne(i => i.Employee).WithOne(e => e.InsuranceProfile)
                    .HasForeignKey<InsuranceProfile>(i => i.EmployeeId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<InsuranceAdjustment>(entity =>
            {
                entity.HasIndex(a => new { a.InsuranceProfileId, a.PeriodMonth, a.PeriodYear }).IsUnique();
                entity.ToTable(t => t.HasCheckConstraint("CK_InsuranceAdjustments_Ceiling", "[InsuranceSalaryBase] <= 50600000"));
                entity.HasOne(a => a.InsuranceProfile).WithMany(p => p.InsuranceAdjustments)
                    .HasForeignKey(a => a.InsuranceProfileId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(a => a.ApprovedByEmployee).WithMany()
                    .HasForeignKey(a => a.ApprovedByEmployeeId).OnDelete(DeleteBehavior.Restrict);
            });
        }
    }
}
