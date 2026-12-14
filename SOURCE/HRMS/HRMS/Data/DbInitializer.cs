using System.Text.Json;
using HRMS.Models;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Data
{
    /// <summary>
    /// Khởi tạo tự động CSDL HRMSDb, Trigger bảo vệ AuditLog Append-only
    /// và nạp dữ liệu mẫu tiếng Việt cho các vai trò và phân hệ nghiệp vụ.
    /// </summary>
    public static class DbInitializer
    {
        public static async Task InitializeAsync(IServiceProvider services)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var enc = scope.ServiceProvider.GetRequiredService<EncryptionService>();

            await db.Database.EnsureCreatedAsync();

            // Tạo Trigger SQL chặn tuyệt đối UPDATE và DELETE trên bảng AuditLogs
            const string triggerSql = @"
IF OBJECT_ID(N'dbo.TR_AuditLogs_AppendOnly', N'TR') IS NULL
BEGIN
    EXEC(N'
        CREATE TRIGGER dbo.TR_AuditLogs_AppendOnly
        ON dbo.AuditLogs
        INSTEAD OF UPDATE, DELETE
        AS
        BEGIN
            SET NOCOUNT ON;
            RAISERROR(N''Vi phạm chính sách kiểm toán: Bảng AuditLogs chỉ cho phép ghi thêm (Append-only), không thể sửa hoặc xóa nhật ký!'', 16, 1);
            ROLLBACK TRANSACTION;
        END
    ');
END";
            await db.Database.ExecuteSqlRawAsync(triggerSql);

            if (await db.Roles.AnyAsync())
            {
                return;
            }

            // 1. Seed 72 Permissions (12 phân hệ x 6 hành động)
            var permissions = new List<Permission>();
            foreach (var mod in HrmsModules.All)
            {
                foreach (var act in HrmsModules.Actions)
                {
                    permissions.Add(new Permission
                    {
                        ModuleCode = mod.Code,
                        ActionType = act.Code,
                        Description = $"{act.Name} - {mod.Name}"
                    });
                }
            }
            db.Permissions.AddRange(permissions);
            await db.SaveChangesAsync();

            // 2. Seed 8 nhóm vai trò chuẩn trong doanh nghiệp
            var roleEmp = new Role { RoleName = "Nhân viên", DataScope = "Self", Description = "Vai trò cơ sở tự phục vụ cá nhân (ESS), chấm công, gửi đơn từ và tra cứu phiếu lương." };
            var roleMgr = new Role { RoleName = "Quản lý cấp trung & Trưởng bộ phận", DataScope = "Department", Description = "Đề xuất tuyển dụng, phân ca, duyệt đơn cấp 1 và đánh giá hiệu suất bộ phận." };
            var roleHr = new Role { RoleName = "Chuyên viên Nhân sự & Tuyển dụng", DataScope = "Company", Description = "Quản trị cơ cấu tổ chức, hồ sơ, hợp đồng, tuyển dụng, tiếp nhận và đào tạo." };
            var roleCb = new Role { RoleName = "Chuyên viên Tiền lương & Phúc lợi", DataScope = "Company", Description = "Quản lý chấm công, công thức lương, tính lương, thuế TNCN và biến động BHXH." };
            var roleHrDir = new Role { RoleName = "Giám đốc Nhân sự", DataScope = "Company", Description = "Điều hành toàn diện nhân sự, phê duyệt phân quyền, hợp đồng, quyết định, bảng công và bảng lương." };
            var roleAcc = new Role { RoleName = "Kế toán Tiền lương & Kế toán Trưởng", DataScope = "Company", Description = "Đối soát bảng lương, duyệt lương cấp 1, kiểm tra thuế/BHXH và kết xuất lệnh chi ngân hàng." };
            var roleBoard = new Role { RoleName = "Ban Giám đốc & Lãnh đạo cấp cao", DataScope = "Company", Description = "Phê duyệt vượt định biên, quyết định cấp cao, phê duyệt khóa sổ lương cấp 3 và xem thống kê." };
            var roleAdmin = new Role { RoleName = "Quản trị viên Hệ thống", DataScope = "Company", Description = "Quản trị tài khoản, phân quyền hệ thống, nhật ký truy vết, sao lưu và hỗ trợ kỹ thuật." };

            db.Roles.AddRange(roleEmp, roleMgr, roleHr, roleCb, roleHrDir, roleAcc, roleBoard, roleAdmin);
            await db.SaveChangesAsync();

            void Grant(Role role, string module, params string[] actions)
            {
                foreach (string act in actions)
                {
                    var p = permissions.FirstOrDefault(x => x.ModuleCode == module && x.ActionType == act);
                    if (p != null)
                    {
                        db.RolePermissions.Add(new RolePermission { RoleId = role.RoleId, PermissionId = p.PermissionId });
                    }
                }
            }
            string[] allActs = { "View", "Create", "Edit", "Delete", "Approve", "Export" };

            // Nhân viên cơ sở
            Grant(roleEmp, HrmsModules.Ess, "View", "Create", "Edit", "Export");
            Grant(roleEmp, HrmsModules.Attendance, "View", "Create");
            Grant(roleEmp, HrmsModules.Profile, "View", "Create");
            Grant(roleEmp, HrmsModules.Performance, "View", "Create");
            Grant(roleEmp, HrmsModules.Help, "View", "Create");

            // Trưởng bộ phận
            Grant(roleMgr, HrmsModules.Profile, "View", "Approve");
            Grant(roleMgr, HrmsModules.Recruitment, "View", "Create", "Edit");
            Grant(roleMgr, HrmsModules.Attendance, "View", "Create", "Edit", "Approve");
            Grant(roleMgr, HrmsModules.Performance, "View", "Create", "Edit", "Approve");
            Grant(roleMgr, HrmsModules.Statistics, "View");

            // Chuyên viên NS & Tuyển dụng (không xem lương chi tiết)
            Grant(roleHr, HrmsModules.Profile, "View", "Create", "Edit", "Delete");
            Grant(roleHr, HrmsModules.Recruitment, allActs);
            Grant(roleHr, HrmsModules.Insurance, "View", "Create", "Edit");
            Grant(roleHr, HrmsModules.Training, allActs);
            Grant(roleHr, HrmsModules.Statistics, "View");
            Grant(roleHr, HrmsModules.Reports, "View", "Export");

            // Chuyên viên Tiền lương & Phúc lợi
            Grant(roleCb, HrmsModules.Profile, "View", "Edit");
            Grant(roleCb, HrmsModules.Attendance, allActs);
            Grant(roleCb, HrmsModules.Payroll, "View", "Create", "Edit", "Export");
            Grant(roleCb, HrmsModules.Insurance, "View", "Create", "Edit", "Export");
            Grant(roleCb, HrmsModules.Reports, "View", "Export");

            // Giám đốc Nhân sự
            Grant(roleHrDir, HrmsModules.System, "View", "Create", "Edit", "Approve");
            foreach (string mod in new[] { HrmsModules.Profile, HrmsModules.Recruitment, HrmsModules.Attendance, HrmsModules.Payroll, HrmsModules.Insurance, HrmsModules.Performance, HrmsModules.Training, HrmsModules.Statistics, HrmsModules.Reports })
            {
                Grant(roleHrDir, mod, allActs);
            }

            // Kế toán trưởng
            Grant(roleAcc, HrmsModules.Payroll, "View", "Approve", "Export");
            Grant(roleAcc, HrmsModules.Insurance, "View", "Export");
            Grant(roleAcc, HrmsModules.Reports, "View", "Export");

            // Ban Giám đốc
            Grant(roleBoard, HrmsModules.Profile, "View", "Approve");
            Grant(roleBoard, HrmsModules.Recruitment, "View", "Approve");
            Grant(roleBoard, HrmsModules.Payroll, "View", "Approve", "Export");
            Grant(roleBoard, HrmsModules.Statistics, "View");
            Grant(roleBoard, HrmsModules.Reports, "View", "Export");

            // Quản trị viên Hệ thống (Độc lập, không có quyền xem dữ liệu lương)
            Grant(roleAdmin, HrmsModules.System, allActs);
            Grant(roleAdmin, HrmsModules.Help, allActs);

            await db.SaveChangesAsync();

            // 3. Seed Cây cơ cấu tổ chức 3 cấp (6 đơn vị)
            var dRoot = new Department { DepartmentCode = "CTY-TL", DepartmentName = "Công ty Cổ phần Công nghệ Thăng Long", HierarchyLevel = 1, EffectiveDate = new DateTime(2020, 1, 1), DepartmentStatus = "Active" };
            db.Departments.Add(dRoot);
            await db.SaveChangesAsync();

            var dBlockTech = new Department { ParentDepartmentId = dRoot.DepartmentId, DepartmentCode = "KHOI-CN", DepartmentName = "Khối Công nghệ & Sản phẩm", HierarchyLevel = 2, EffectiveDate = new DateTime(2020, 1, 1), DepartmentStatus = "Active" };
            var dBlockOps = new Department { ParentDepartmentId = dRoot.DepartmentId, DepartmentCode = "KHOI-VH", DepartmentName = "Khối Vận hành & Tài chính", HierarchyLevel = 2, EffectiveDate = new DateTime(2020, 1, 1), DepartmentStatus = "Active" };
            db.Departments.AddRange(dBlockTech, dBlockOps);
            await db.SaveChangesAsync();

            var dSoft = new Department { ParentDepartmentId = dBlockTech.DepartmentId, DepartmentCode = "PB-KTPM", DepartmentName = "Phòng Kỹ thuật Phần mềm", HierarchyLevel = 3, EffectiveDate = new DateTime(2021, 1, 1), DepartmentStatus = "Active" };
            var dHr = new Department { ParentDepartmentId = dBlockOps.DepartmentId, DepartmentCode = "PB-HCNS", DepartmentName = "Phòng Hành chính - Nhân sự", HierarchyLevel = 3, EffectiveDate = new DateTime(2021, 1, 1), DepartmentStatus = "Active" };
            var dAcc = new Department { ParentDepartmentId = dBlockOps.DepartmentId, DepartmentCode = "PB-TCKT", DepartmentName = "Phòng Tài chính - Kế toán", HierarchyLevel = 3, EffectiveDate = new DateTime(2021, 1, 1), DepartmentStatus = "Active" };
            db.Departments.AddRange(dSoft, dHr, dAcc);
            await db.SaveChangesAsync();

            // 4. Seed 8 Vị trí chức danh & định biên
            var pCeo = new Position { DepartmentId = dRoot.DepartmentId, PositionCode = "CD-CEO", PositionTitle = "Tổng Giám đốc", HeadcountLimit = 1, MinSalary = 45000000m, MaxSalary = 80000000m, SalaryRange = "45.000.000 - 80.000.000 VND", EducationLevel = "Manager" };
            var pHrDir = new Position { DepartmentId = dHr.DepartmentId, PositionCode = "CD-GDNS", PositionTitle = "Giám đốc Nhân sự", HeadcountLimit = 1, MinSalary = 30000000m, MaxSalary = 50000000m, SalaryRange = "30.000.000 - 50.000.000 VND", EducationLevel = "Manager" };
            var pChiefAcc = new Position { DepartmentId = dAcc.DepartmentId, PositionCode = "CD-KTT", PositionTitle = "Kế toán trưởng", HeadcountLimit = 1, MinSalary = 28000000m, MaxSalary = 45000000m, SalaryRange = "28.000.000 - 45.000.000 VND", EducationLevel = "Manager" };
            var pHrSpec = new Position { DepartmentId = dHr.DepartmentId, PositionCode = "CD-CVNS", PositionTitle = "Chuyên viên NS & Tuyển dụng", HeadcountLimit = 3, MinSalary = 12000000m, MaxSalary = 22000000m, SalaryRange = "12.000.000 - 22.000.000 VND", EducationLevel = "CollegeOrAbove" };
            var pCbSpec = new Position { DepartmentId = dHr.DepartmentId, PositionCode = "CD-CVCB", PositionTitle = "Chuyên viên Tiền lương & Phúc lợi", HeadcountLimit = 2, MinSalary = 14000000m, MaxSalary = 25000000m, SalaryRange = "14.000.000 - 25.000.000 VND", EducationLevel = "CollegeOrAbove" };
            var pTechMgr = new Position { DepartmentId = dSoft.DepartmentId, PositionCode = "CD-TPKT", PositionTitle = "Trưởng phòng Kỹ thuật Phần mềm", HeadcountLimit = 1, MinSalary = 32000000m, MaxSalary = 55000000m, SalaryRange = "32.000.000 - 55.000.000 VND", EducationLevel = "Manager" };
            var pDev = new Position { DepartmentId = dSoft.DepartmentId, PositionCode = "CD-DEV", PositionTitle = "Kỹ sư Phát triển Phần mềm", HeadcountLimit = 4, MinSalary = 15000000m, MaxSalary = 35000000m, SalaryRange = "15.000.000 - 35.000.000 VND", EducationLevel = "CollegeOrAbove" };
            var pQa = new Position { DepartmentId = dSoft.DepartmentId, PositionCode = "CD-QA", PositionTitle = "Chuyên viên Kiểm thử Phần mềm (QA)", HeadcountLimit = 2, MinSalary = 12000000m, MaxSalary = 24000000m, SalaryRange = "12.000.000 - 24.000.000 VND", EducationLevel = "CollegeOrAbove" };

            db.Positions.AddRange(pCeo, pHrDir, pChiefAcc, pHrSpec, pCbSpec, pTechMgr, pDev, pQa);
            await db.SaveChangesAsync();

            // 5. Seed 10 Hồ sơ nhân viên (mã hóa AES-256 CCCD & STK ngân hàng)
            var employees = new List<Employee>
            {
                new() { DepartmentId = dRoot.DepartmentId, PositionId = pCeo.PositionId, EmployeeCode = "NV-2021-0001", FullName = "Nguyễn Quốc Hùng", DateOfBirth = new DateTime(1982, 4, 15), Gender = "Male", NationalIdEncrypted = enc.Encrypt("001082014501"), NationalIdIssueDate = new DateTime(2021, 5, 10), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100001", WorkEmail = "hung.nq@thanglongtech.vn", Address = "KĐT Ciputra, Tây Hồ, Hà Nội", MaritalStatus = "Married", TaxCode = "8123456701", BankAccountEncrypted = enc.Encrypt("190368880001"), BankName = "Techcombank", HireDate = new DateTime(2021, 1, 10), WorkStatus = "Active" },
                new() { DepartmentId = dHr.DepartmentId, PositionId = pHrDir.PositionId, EmployeeCode = "NV-2021-0002", FullName = "Phạm Thị Mai Hương", DateOfBirth = new DateTime(1987, 8, 22), Gender = "Female", NationalIdEncrypted = enc.Encrypt("001187023402"), NationalIdIssueDate = new DateTime(2021, 6, 12), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100002", WorkEmail = "huong.ptm@thanglongtech.vn", Address = "Cầu Giấy, Hà Nội", MaritalStatus = "Married", TaxCode = "8123456702", BankAccountEncrypted = enc.Encrypt("190368880002"), BankName = "Vietcombank", HireDate = new DateTime(2021, 3, 1), WorkStatus = "Active" },
                new() { DepartmentId = dAcc.DepartmentId, PositionId = pChiefAcc.PositionId, EmployeeCode = "NV-2022-0003", FullName = "Vũ Minh Tuấn", DateOfBirth = new DateTime(1986, 11, 5), Gender = "Male", NationalIdEncrypted = enc.Encrypt("001086034503"), NationalIdIssueDate = new DateTime(2022, 1, 18), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100003", WorkEmail = "tuan.vm@thanglongtech.vn", Address = "Thanh Xuân, Hà Nội", MaritalStatus = "Married", TaxCode = "8123456703", BankAccountEncrypted = enc.Encrypt("190368880003"), BankName = "BIDV", HireDate = new DateTime(2022, 2, 15), WorkStatus = "Active" },
                new() { DepartmentId = dHr.DepartmentId, PositionId = pHrSpec.PositionId, EmployeeCode = "NV-2023-0004", FullName = "Hoàng Lan Anh", DateOfBirth = new DateTime(1996, 3, 14), Gender = "Female", NationalIdEncrypted = enc.Encrypt("001196045604"), NationalIdIssueDate = new DateTime(2022, 4, 20), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100004", WorkEmail = "anh.hl@thanglongtech.vn", Address = "Đống Đa, Hà Nội", MaritalStatus = "Single", TaxCode = "8123456704", BankAccountEncrypted = enc.Encrypt("190368880004"), BankName = "Vietcombank", HireDate = new DateTime(2023, 4, 1), WorkStatus = "Active" },
                new() { DepartmentId = dHr.DepartmentId, PositionId = pCbSpec.PositionId, EmployeeCode = "NV-2023-0005", FullName = "Ngô Bích Ngọc", DateOfBirth = new DateTime(1995, 7, 19), Gender = "Female", NationalIdEncrypted = enc.Encrypt("001195056705"), NationalIdIssueDate = new DateTime(2022, 8, 15), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100005", WorkEmail = "ngoc.nb@thanglongtech.vn", Address = "Hai Bà Trưng, Hà Nội", MaritalStatus = "Married", TaxCode = "8123456705", BankAccountEncrypted = enc.Encrypt("190368880005"), BankName = "MB Bank", HireDate = new DateTime(2023, 5, 2), WorkStatus = "Active" },
                new() { DepartmentId = dSoft.DepartmentId, PositionId = pTechMgr.PositionId, EmployeeCode = "NV-2022-0006", FullName = "Trần Quốc Bảo", DateOfBirth = new DateTime(1990, 9, 10), Gender = "Male", NationalIdEncrypted = enc.Encrypt("001090067806"), NationalIdIssueDate = new DateTime(2021, 11, 2), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100006", WorkEmail = "bao.tq@thanglongtech.vn", Address = "Nam Từ Liêm, Hà Nội", MaritalStatus = "Married", TaxCode = "8123456706", BankAccountEncrypted = enc.Encrypt("190368880006"), BankName = "Techcombank", HireDate = new DateTime(2022, 6, 1), WorkStatus = "Active" },
                new() { DepartmentId = dSoft.DepartmentId, PositionId = pDev.PositionId, EmployeeCode = "NV-2023-0007", FullName = "Lê Hoàng Nam", DateOfBirth = new DateTime(1997, 2, 25), Gender = "Male", NationalIdEncrypted = enc.Encrypt("001097078907"), NationalIdIssueDate = new DateTime(2022, 3, 5), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100007", WorkEmail = "nam.lh@thanglongtech.vn", Address = "Hoàng Mai, Hà Nội", MaritalStatus = "Married", TaxCode = "8123456707", BankAccountEncrypted = enc.Encrypt("190368880007"), BankName = "TPBank", CarryOverLeaveDays = 2.0m, HireDate = new DateTime(2023, 1, 2), WorkStatus = "Active" },
                new() { DepartmentId = dSoft.DepartmentId, PositionId = pQa.PositionId, EmployeeCode = "NV-2025-0008", FullName = "Bùi Quang Huy", DateOfBirth = new DateTime(1999, 12, 3), Gender = "Male", NationalIdEncrypted = enc.Encrypt("001099089008"), NationalIdIssueDate = new DateTime(2023, 1, 10), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100008", WorkEmail = "huy.bq@thanglongtech.vn", Address = "Hà Đông, Hà Nội", MaritalStatus = "Single", TaxCode = "8123456708", BankAccountEncrypted = enc.Encrypt("190368880008"), BankName = "VPBank", HireDate = new DateTime(2025, 1, 5), WorkStatus = "Active" },
                new() { DepartmentId = dSoft.DepartmentId, PositionId = pDev.PositionId, EmployeeCode = "NV-2024-0009", FullName = "Đặng Thu Thảo", DateOfBirth = new DateTime(1996, 6, 18), Gender = "Female", NationalIdEncrypted = enc.Encrypt("001196090109"), NationalIdIssueDate = new DateTime(2022, 9, 9), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100009", WorkEmail = "thao.dt@thanglongtech.vn", Address = "Long Biên, Hà Nội", MaritalStatus = "Married", TaxCode = "8123456709", BankAccountEncrypted = enc.Encrypt("190368880009"), BankName = "VietinBank", HireDate = new DateTime(2024, 3, 1), WorkStatus = "OnLeave" },
                new() { DepartmentId = dSoft.DepartmentId, PositionId = pDev.PositionId, EmployeeCode = "NV-2026-0010", FullName = "Phan Gia Khánh", DateOfBirth = new DateTime(2001, 5, 20), Gender = "Male", NationalIdEncrypted = enc.Encrypt("001201011210"), NationalIdIssueDate = new DateTime(2024, 2, 14), NationalIdIssuePlace = "Cục CS QLHC về TTXH", PhoneNumber = "0901100010", WorkEmail = "khanh.pg@thanglongtech.vn", Address = "Bắc Từ Liêm, Hà Nội", MaritalStatus = "Single", TaxCode = "8123456710", BankAccountEncrypted = enc.Encrypt("190368880010"), BankName = "ACB", HireDate = new DateTime(2026, 11, 1), WorkStatus = "Probation" }
            };
            db.Employees.AddRange(employees);
            await db.SaveChangesAsync();

            // Gán Trưởng đơn vị cho các phòng ban
            dRoot.ManagerEmployeeId = employees[0].EmployeeId;
            dBlockTech.ManagerEmployeeId = employees[5].EmployeeId;
            dBlockOps.ManagerEmployeeId = employees[1].EmployeeId;
            dSoft.ManagerEmployeeId = employees[5].EmployeeId;
            dHr.ManagerEmployeeId = employees[1].EmployeeId;
            dAcc.ManagerEmployeeId = employees[2].EmployeeId;
            await db.SaveChangesAsync();

            // 6. Seed 9 Tài khoản đăng nhập (mật khẩu chung: 123456)
            string pwdHash = EncryptionService.HashPasswordSha256("123456");
            var accAdmin = new UserAccount { EmployeeId = null, Username = "admin", PasswordHash = pwdHash, AccountStatus = "Active" };
            var accBoard = new UserAccount { EmployeeId = employees[0].EmployeeId, Username = "giamdoc", PasswordHash = pwdHash, AccountStatus = "Active" };
            var accHrDir = new UserAccount { EmployeeId = employees[1].EmployeeId, Username = "gdnhansu", PasswordHash = pwdHash, AccountStatus = "Active" };
            var accAcc = new UserAccount { EmployeeId = employees[2].EmployeeId, Username = "ketoan", PasswordHash = pwdHash, AccountStatus = "Active" };
            var accHr = new UserAccount { EmployeeId = employees[3].EmployeeId, Username = "nhansu", PasswordHash = pwdHash, AccountStatus = "Active" };
            var accCb = new UserAccount { EmployeeId = employees[4].EmployeeId, Username = "tienluong", PasswordHash = pwdHash, AccountStatus = "Active" };
            var accMgr = new UserAccount { EmployeeId = employees[5].EmployeeId, Username = "truongphong", PasswordHash = pwdHash, AccountStatus = "Active" };
            var accEmp1 = new UserAccount { EmployeeId = employees[6].EmployeeId, Username = "nhanvien1", PasswordHash = pwdHash, AccountStatus = "Active" };
            var accEmp2 = new UserAccount { EmployeeId = employees[7].EmployeeId, Username = "nhanvien2", PasswordHash = pwdHash, AccountStatus = "Active" };

            db.UserAccounts.AddRange(accAdmin, accBoard, accHrDir, accAcc, accHr, accCb, accMgr, accEmp1, accEmp2);
            await db.SaveChangesAsync();

            // Các nhóm quản lý và chuyên môn đều kế thừa quyền tự phục vụ nhân viên
            db.UserRoles.AddRange(
                new UserRole { AccountId = accAdmin.AccountId, RoleId = roleAdmin.RoleId },
                new UserRole { AccountId = accBoard.AccountId, RoleId = roleBoard.RoleId },
                new UserRole { AccountId = accBoard.AccountId, RoleId = roleEmp.RoleId },
                new UserRole { AccountId = accHrDir.AccountId, RoleId = roleHrDir.RoleId },
                new UserRole { AccountId = accHrDir.AccountId, RoleId = roleEmp.RoleId },
                new UserRole { AccountId = accAcc.AccountId, RoleId = roleAcc.RoleId },
                new UserRole { AccountId = accAcc.AccountId, RoleId = roleEmp.RoleId },
                new UserRole { AccountId = accHr.AccountId, RoleId = roleHr.RoleId },
                new UserRole { AccountId = accHr.AccountId, RoleId = roleEmp.RoleId },
                new UserRole { AccountId = accCb.AccountId, RoleId = roleCb.RoleId },
                new UserRole { AccountId = accCb.AccountId, RoleId = roleEmp.RoleId },
                new UserRole { AccountId = accMgr.AccountId, RoleId = roleMgr.RoleId },
                new UserRole { AccountId = accMgr.AccountId, RoleId = roleEmp.RoleId },
                new UserRole { AccountId = accEmp1.AccountId, RoleId = roleEmp.RoleId },
                new UserRole { AccountId = accEmp2.AccountId, RoleId = roleEmp.RoleId }
            );
            await db.SaveChangesAsync();

            // 7. Seed Người phụ thuộc
            db.Dependents.AddRange(
                new Dependent { EmployeeId = employees[0].EmployeeId, FullName = "Nguyễn Gia Minh", DateOfBirth = new DateTime(2014, 5, 12), NationalIdNumber = "001214001122", Relationship = "Con", EffectiveFrom = new DateTime(2022, 1, 1), IsApproved = true },
                new Dependent { EmployeeId = employees[5].EmployeeId, FullName = "Trần Bảo Châu", DateOfBirth = new DateTime(2018, 9, 20), NationalIdNumber = "001318002233", Relationship = "Con", EffectiveFrom = new DateTime(2023, 1, 1), IsApproved = true },
                new Dependent { EmployeeId = employees[6].EmployeeId, FullName = "Lê Minh Khang", DateOfBirth = new DateTime(2021, 3, 8), NationalIdNumber = "001221003344", Relationship = "Con", EffectiveFrom = new DateTime(2024, 1, 1), IsApproved = true },
                new Dependent { EmployeeId = employees[6].EmployeeId, FullName = "Nguyễn Thị Lụa", DateOfBirth = new DateTime(1960, 10, 2), NationalIdNumber = "001160004455", Relationship = "Mẹ đẻ", EffectiveFrom = new DateTime(2025, 1, 1), IsApproved = true }
            );

            // 8. Seed Hợp đồng lao động: gồm lịch sử HĐ XĐTH và HĐ sắp hết hạn
            int hrDirEmpId = employees[1].EmployeeId;
            db.LaborContracts.AddRange(
                new LaborContract { EmployeeId = employees[0].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2021-001", ContractType = "Indefinite", StartDate = new DateTime(2021, 1, 10), OfficialSalary = 60000000m, InsuranceSalary = 50600000m, AllowanceAmount = 5000000m, ContractStatus = "Active" },
                new LaborContract { EmployeeId = employees[1].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2021-002", ContractType = "Indefinite", StartDate = new DateTime(2021, 3, 1), OfficialSalary = 38000000m, InsuranceSalary = 38000000m, AllowanceAmount = 3000000m, ContractStatus = "Active" },
                new LaborContract { EmployeeId = employees[2].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2022-003", ContractType = "Indefinite", StartDate = new DateTime(2022, 2, 15), OfficialSalary = 34000000m, InsuranceSalary = 34000000m, AllowanceAmount = 2500000m, ContractStatus = "Active" },
                new LaborContract { EmployeeId = employees[3].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2023-004", ContractType = "FixedTerm", StartDate = new DateTime(2023, 6, 1), EndDate = new DateTime(2027, 5, 31), OfficialSalary = 16000000m, InsuranceSalary = 16000000m, AllowanceAmount = 1500000m, ContractStatus = "Active" },
                new LaborContract { EmployeeId = employees[4].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2023-005", ContractType = "FixedTerm", StartDate = new DateTime(2023, 7, 1), EndDate = new DateTime(2027, 6, 30), OfficialSalary = 18000000m, InsuranceSalary = 18000000m, AllowanceAmount = 1500000m, ContractStatus = "Active" },
                new LaborContract { EmployeeId = employees[5].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2022-006", ContractType = "Indefinite", StartDate = new DateTime(2022, 8, 1), OfficialSalary = 40000000m, InsuranceSalary = 40000000m, AllowanceAmount = 3500000m, ContractStatus = "Active" },
                // Nhân viên Lê Hoàng Nam đã ký đủ 02 HĐ xác định thời hạn liên tiếp -> lần 3 chuyển sang Không xác định thời hạn
                new LaborContract { EmployeeId = employees[6].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2023-007A", ContractType = "FixedTerm", StartDate = new DateTime(2023, 1, 2), EndDate = new DateTime(2025, 1, 1), OfficialSalary = 22000000m, InsuranceSalary = 22000000m, AllowanceAmount = 1500000m, ContractStatus = "Expired" },
                new LaborContract { EmployeeId = employees[6].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2025-007B", ContractType = "FixedTerm", StartDate = new DateTime(2025, 1, 2), EndDate = new DateTime(2027, 1, 1), OfficialSalary = 26000000m, InsuranceSalary = 26000000m, AllowanceAmount = 2000000m, ContractStatus = "Active" },
                // Nhân viên Bùi Quang Huy: HĐ sắp hết hạn trong < 30 ngày
                new LaborContract { EmployeeId = employees[7].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2025-008", ContractType = "FixedTerm", StartDate = new DateTime(2025, 1, 5), EndDate = new DateTime(2027, 1, 4), OfficialSalary = 15500000m, InsuranceSalary = 15500000m, AllowanceAmount = 1200000m, IsExpiringSoon = true, ContractStatus = "Active" },
                new LaborContract { EmployeeId = employees[8].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HD-2024-009", ContractType = "FixedTerm", StartDate = new DateTime(2024, 5, 1), EndDate = new DateTime(2027, 4, 30), OfficialSalary = 20000000m, InsuranceSalary = 20000000m, AllowanceAmount = 1500000m, ContractStatus = "Active" },
                // Nhân viên Phan Gia Khánh: HĐ thử việc hưởng >= 85% lương chính thức
                new LaborContract { EmployeeId = employees[9].EmployeeId, ApprovedByEmployeeId = hrDirEmpId, ContractNumber = "HDTV-2026-010", ContractType = "Probation", StartDate = new DateTime(2026, 11, 1), EndDate = new DateTime(2026, 12, 30), OfficialSalary = 16000000m, ProbationSalary = 14000000m, InsuranceSalary = 0m, AllowanceAmount = 1000000m, IsExpiringSoon = true, ContractStatus = "Active" }
            );
            await db.SaveChangesAsync();

            // 9. Seed Hồ sơ sổ BHXH cho 9 nhân sự chính thức (nhân sự thử việc chưa tham gia)
            var insProfiles = new List<InsuranceProfile>();
            for (int i = 0; i < 9; i++)
            {
                insProfiles.Add(new InsuranceProfile
                {
                    EmployeeId = employees[i].EmployeeId,
                    SocialInsuranceNumber = $"012345670{i + 1}",
                    SocialInsuranceEncrypted = enc.Encrypt($"012345670{i + 1}"),
                    HealthCardNumber = $"DN401012345670{i + 1}",
                    HospitalCode = "01-015",
                    HospitalName = "Bệnh viện Đa khoa Xanh Pôn - Hà Nội",
                    CardExpiryDate = new DateTime(2027, 12, 31)
                });
            }
            db.InsuranceProfiles.AddRange(insProfiles);
            await db.SaveChangesAsync();

            // Seed Biến động BHXH kỳ 11/2026 ở trạng thái Finalized (Đã chốt) để sẵn sàng tính lương kỳ 11/2026 ngay
            db.InsuranceAdjustments.Add(new InsuranceAdjustment
            {
                InsuranceProfileId = insProfiles[6].InsuranceProfileId,
                ApprovedByEmployeeId = hrDirEmpId,
                PeriodMonth = 11,
                PeriodYear = 2026,
                ChangeType = "Adjust",
                InsuranceSalaryBase = 26000000m,
                EmployerRate = 21.5m,
                EmployeeRate = 10.5m,
                Note = "Điều chỉnh mức đóng theo quyết định nâng lương tháng 11/2026",
                AdjustmentStatus = "Finalized"
            });

            // 10. Seed Ca làm việc & Bảng công tháng 11/2026 (Đã khóa sổ) + tháng 12/2026 (Đang mở)
            var shiftHc = new Shift { ShiftCode = "CA-HC", ShiftName = "Ca Hành chính (08:00 - 17:00)", StartTime = new TimeSpan(8, 0, 0), EndTime = new TimeSpan(17, 0, 0), StandardHours = 8.0m, IsNightShift = false };
            var shiftMorning = new Shift { ShiftCode = "CA-SANG", ShiftName = "Ca Sáng (07:30 - 15:30)", StartTime = new TimeSpan(7, 30, 0), EndTime = new TimeSpan(15, 30, 0), StandardHours = 8.0m, IsNightShift = false };
            var shiftNight = new Shift { ShiftCode = "CA-DEM", ShiftName = "Ca Đêm Kỹ thuật (22:00 - 06:00)", StartTime = new TimeSpan(22, 0, 0), EndTime = new TimeSpan(6, 0, 0), StandardHours = 8.0m, IsNightShift = true };
            db.Shifts.AddRange(shiftHc, shiftMorning, shiftNight);
            await db.SaveChangesAsync();

            var tsNov = new TimesheetPeriod { PeriodMonth = 11, PeriodYear = 2026, StandardWorkDays = 26.0m, IsLocked = true, LockedByEmployeeId = employees[4].EmployeeId, LockedAt = new DateTime(2026, 12, 1, 9, 0, 0) };
            var tsDec = new TimesheetPeriod { PeriodMonth = 12, PeriodYear = 2026, StandardWorkDays = 26.0m, IsLocked = false };
            db.TimesheetPeriods.AddRange(tsNov, tsDec);
            await db.SaveChangesAsync();

            // Tạo dữ liệu chấm công tháng 11/2026 (26 ngày công cho các NV đang làm việc, có tăng ca để demo bảng lương đa thành phần)
            var novAttendances = new List<AttendanceRecord>();
            for (int day = 1; day <= 30; day++)
            {
                var date = new DateTime(2026, 11, day);
                if (date.DayOfWeek == DayOfWeek.Sunday) continue; // 26 ngày làm việc (Thứ 2 - Thứ 7)

                for (int idx = 0; idx < employees.Count; idx++)
                {
                    if (idx == 8 && day > 15) continue; // Đặng Thu Thảo bắt đầu nghỉ thai sản từ 16/11
                    decimal ot = (idx == 6 && day % 6 == 0) ? 2.0m : 0m;
                    novAttendances.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = tsNov.TimesheetPeriodId,
                        EmployeeId = employees[idx].EmployeeId,
                        ShiftId = shiftHc.ShiftId,
                        WorkDate = date,
                        CheckInTime = date.AddHours(8),
                        CheckOutTime = date.AddHours(17 + (double)ot),
                        LateMinutes = 0,
                        OvertimeHours = ot,
                        DayType = date.DayOfWeek == DayOfWeek.Saturday && ot > 0 ? "Weekend" : "Normal",
                        WorkUnit = 1.0m
                    });
                }
            }
            // Thêm một số bản ghi chấm công đầu tháng 12/2026
            for (int day = 1; day <= 12; day++)
            {
                var date = new DateTime(2026, 12, day);
                if (date.DayOfWeek == DayOfWeek.Sunday) continue;
                for (int idx = 0; idx < employees.Count; idx++)
                {
                    if (idx == 8) continue; // Đặng Thu Thảo nghỉ thai sản cả tháng 12 (>= 14 ngày -> tạm dừng đóng BHXH)
                    novAttendances.Add(new AttendanceRecord
                    {
                        TimesheetPeriodId = tsDec.TimesheetPeriodId,
                        EmployeeId = employees[idx].EmployeeId,
                        ShiftId = shiftHc.ShiftId,
                        WorkDate = date,
                        CheckInTime = date.AddHours(8),
                        CheckOutTime = date.AddHours(17),
                        LateMinutes = (idx == 7 && day == 5) ? 15 : 0,
                        OvertimeHours = 0m,
                        DayType = "Normal",
                        WorkUnit = 1.0m
                    });
                }
            }
            db.AttendanceRecords.AddRange(novAttendances);

            // 11. Seed Đơn nghỉ thai sản >= 14 ngày trong tháng 12/2026 cho Đặng Thu Thảo
            db.LeaveRequests.AddRange(
                new LeaveRequest
                {
                    EmployeeId = employees[8].EmployeeId,
                    ApproverEmployeeId = hrDirEmpId,
                    RequestType = "MaternityLeave",
                    FromDate = new DateTime(2026, 11, 16),
                    ToDate = new DateTime(2027, 5, 15),
                    TotalDays = 26m,
                    Reason = "Nghỉ chế độ thai sản theo quy định Luật BHXH 2024",
                    CreatedAt = new DateTime(2026, 11, 10),
                    RequestStatus = "Approved"
                },
                new LeaveRequest
                {
                    EmployeeId = employees[7].EmployeeId,
                    ApproverEmployeeId = employees[5].EmployeeId,
                    RequestType = "AnnualLeave",
                    FromDate = new DateTime(2026, 12, 20),
                    ToDate = new DateTime(2026, 12, 21),
                    TotalDays = 2m,
                    Reason = "Nghỉ phép năm giải quyết việc gia đình",
                    CreatedAt = DateTime.Now.AddDays(-1),
                    RequestStatus = "Pending"
                }
            );

            // 12. Seed Quyết định nhân sự: gồm quyết định điều chỉnh lương giữa tháng 16/11/2026 cho Lê Hoàng Nam
            db.RewardDisciplines.AddRange(
                new RewardDiscipline
                {
                    DecisionNumber = "QD-2026-011",
                    EmployeeId = employees[6].EmployeeId,
                    ApproverEmployeeId = employees[0].EmployeeId,
                    DecisionType = "SalaryAdjustment",
                    OldSalary = 24000000m,
                    NewSalary = 26000000m,
                    Amount = 2000000m,
                    EffectiveDate = new DateTime(2026, 11, 16),
                    IsTaxable = true,
                    Reason = "Điều chỉnh nâng bậc lương giữa kỳ từ ngày 16/11/2026 do đạt KPI xuất sắc",
                    DecisionStatus = "Approved"
                },
                new RewardDiscipline
                {
                    DecisionNumber = "QD-2026-012",
                    EmployeeId = employees[5].EmployeeId,
                    ApproverEmployeeId = hrDirEmpId,
                    DecisionType = "Reward",
                    Amount = 3000000m,
                    EffectiveDate = new DateTime(2026, 11, 25),
                    IsTaxable = true,
                    Reason = "Thưởng hoàn thành nghiệm thu dự án chuyển đổi số giai đoạn 1",
                    DecisionStatus = "Approved"
                }
            );

            // 13. Seed Bộ công thức tính lương chuẩn
            db.SalaryFormulas.Add(new SalaryFormula
            {
                FormulaCode = "CT-CHUAN-2026",
                FormulaName = "Công thức tính lương chuẩn toàn công ty năm 2026",
                TargetGroup = "All",
                ExpressionText = "LUONG_THOI_GIAN + LUONG_TANG_CA + PHU_CAP + THUONG",
                EffectiveFrom = new DateTime(2026, 1, 1),
                FormulaStatus = "Active",
                ApprovedByEmployeeId = hrDirEmpId
            });

            // 14. Seed Phiếu yêu cầu tuyển dụng & Ứng viên Chờ tiếp nhận
            var sampleCandidates = new List<CandidateItem>
            {
                new()
                {
                    CandidateId = "UV202601",
                    FullName = "Đỗ Minh Khôi",
                    DateOfBirth = new DateTime(1999, 10, 12),
                    Gender = "Male",
                    Email = "khoi.dm.candidate@gmail.com",
                    Phone = "0988776655",
                    Education = "Đại học Công nghệ thông tin",
                    CvNote = "3 năm kinh nghiệm ASP.NET Core & SQL Server",
                    Status = "WaitingOnboard",
                    OfferOfficialSalary = 18000000m,
                    OfferProbationSalary = 15500000m,
                    ProbationDays = 60,
                    ExpectedOnboardDate = DateTime.Today,
                    OriginalOfferOnboardDate = DateTime.Today,
                    Interviews = new List<InterviewItem>
                    {
                        new()
                        {
                            RoundNumber = 1,
                            RoundName = "Phỏng vấn chuyên môn",
                            InterviewerEmployeeId = employees[5].EmployeeId,
                            InterviewerName = employees[5].FullName,
                            StartTime = DateTime.Today.AddDays(-7).AddHours(9),
                            EndTime = DateTime.Today.AddDays(-7).AddHours(10),
                            Score = 88,
                            EvaluationNote = "Nắm vững OOP, Entity Framework Core và tối ưu truy vấn SQL Server",
                            Result = "Passed"
                        }
                    }
                },
                new()
                {
                    CandidateId = "UV202602",
                    FullName = "Nguyễn Thảo Vy",
                    DateOfBirth = new DateTime(2001, 4, 8),
                    Gender = "Female",
                    Email = "vy.nt.candidate@gmail.com",
                    Phone = "0977665544",
                    Education = "Đại học Kinh tế",
                    CvNote = "Ứng tuyển vị trí Kỹ sư Phần mềm Frontend",
                    Status = "Applied"
                }
            };

            db.RecruitmentRequests.Add(new RecruitmentRequest
            {
                RequestCode = "YCTD-2026-001",
                PositionId = pDev.PositionId,
                RequestedByEmployeeId = employees[5].EmployeeId,
                ApprovedByEmployeeId = hrDirEmpId,
                RequestType = "NewInQuota",
                Quantity = 1,
                ExpectedStartDate = DateTime.Today.AddDays(5),
                DeadlineDate = DateTime.Today.AddDays(15),
                SalaryMin = 15000000m,
                SalaryMax = 25000000m,
                SalaryRangeEncrypted = enc.Encrypt("15000000-25000000"),
                JobDescription = "Phát triển phân hệ Web quản trị doanh nghiệp trên nền tảng ASP.NET Core MVC và SQL Server.",
                CandidateCriteria = "Tốt nghiệp Đại học chuyên ngành CNTT/HTTT, nắm vững OOP, kiến trúc Web và SQL Server.",
                CandidatesJson = JsonSerializer.Serialize(sampleCandidates),
                RequestStatus = "Approved"
            });

            // 15. Seed Đánh giá hiệu suất mẫu
            db.PerformanceReviews.AddRange(
                new PerformanceReview { EmployeeId = employees[6].EmployeeId, ReviewerEmployeeId = employees[5].EmployeeId, ReviewPeriodName = "Q4/2026", SelfScore = 90m, KpiScore = 92m, PerformanceGrade = "A", Comments = "Hoàn thành vượt tiến độ toàn bộ các module cốt lõi", ReviewStatus = "Finalized" },
                new PerformanceReview { EmployeeId = employees[7].EmployeeId, ReviewerEmployeeId = employees[5].EmployeeId, ReviewPeriodName = "Q4/2026", SelfScore = 84m, KpiScore = 85m, PerformanceGrade = "B", Comments = "Đảm bảo chất lượng kiểm thử hồi quy tốt", ReviewStatus = "ManagerReviewed" }
            );

            // Ghi dòng nhật ký khởi tạo đầu tiên
            db.AuditLogs.Add(new AuditLog
            {
                AccountId = accAdmin.AccountId,
                ActionName = "SYSTEM_INIT",
                TargetTable = "HRMSDb",
                RecordKey = "SEED-2026",
                NewValue = "Khởi tạo thành công dữ liệu nền tảng hệ thống quản trị nhân sự doanh nghiệp",
                IpAddress = "127.0.0.1",
                CreatedAt = DateTime.Now
            });

            await db.SaveChangesAsync();
        }
    }
}
