# Tài liệu Cơ sở Dữ liệu — Hệ thống Quản lý Nhân sự Công ty (HRMS)

Tài liệu mô tả kiến trúc cơ sở dữ liệu SQL Server (`HRMSDb`) của phần mềm **Quản lý Nhân sự Công ty (HRMS)** gồm **24 bảng dữ liệu nghiệp vụ**.

---

## 1. Tổng quan Kiến trúc Cơ sở dữ liệu

- **Hệ quản trị CSDL:** Microsoft SQL Server (LocalDB `(localdb)\MSSQLLocalDB` / SQL Server 2019+)
- **Tên CSDL:** `HRMSDb`
- **Số lượng bảng dữ liệu:** **24 bảng vật lý** (22 bảng thực thể nghiệp vụ và 2 bảng liên kết M:N là `RolePermissions` và `UserRoles`)
- **Cơ chế bảo mật & toàn vẹn dữ liệu tích hợp:**
  - **Mã hóa AES-256:** Trường nhạy cảm (`NationalIdEncrypted`, `BankAccountEncrypted`, `SalaryEncryptedPayload`, `SalaryRangeEncrypted`, `EncryptedFinancialPayload`, `SocialInsuranceEncrypted`) được mã hóa ứng dụng trước khi lưu CSDL.
  - **Băm mật khẩu SHA-256:** Lưu trong `UserAccounts.PasswordHash`.
  - **Nhật ký kiểm toán bất biến (Append-only):** Trigger `[dbo].[TR_AuditLogs_AppendOnly]` (`INSTEAD OF UPDATE, DELETE`) chặn mọi thao tác chỉnh sửa hoặc xóa bản ghi trên bảng `AuditLogs`.
  - **Kiểm soát đồng thời (Optimistic Locking):** Cột `RowVersion` (`timestamp`) trên bảng `PayrollPeriods` chống xung đột phê duyệt/chốt bảng lương đồng thời.
  - **Ràng buộc `CHECK` nghiệp vụ bắt buộc:**
    - `CK_Departments_HierarchyLevel`: `HierarchyLevel BETWEEN 1 AND 6` (tối đa 6 cấp bậc đơn vị).
    - `CK_LaborContracts_ProbationSalary`: `ProbationSalary IS NULL OR ProbationSalary >= OfficialSalary * 0.85` (lương thử việc tối thiểu 85%).
    - `CK_InsuranceAdjustments_Ceiling`: `InsuranceSalaryBase <= 50600000` (mức trần đóng BHXH/BHYT theo quy định 20 lần mức tham chiếu).
    - `CK_PayrollPeriods_ApprovalLevel`: `ApprovalLevel BETWEEN 0 AND 3` (quy trình phê duyệt 3 cấp Kế toán trưởng -> Giám đốc Nhân sự -> Ban Giám đốc).
- **Lưu trữ cấu hình phụ trợ ngoài 24 bảng:** Các cấu hình danh mục động và tham số vận hành (bộ tham số lương/thuế/BHXH, quy tắc làm tròn công/lương & khóa API, ngày lễ – Tết, biểu mẫu in động A4, lịch sử thay đổi cơ cấu tổ chức, bảng ngạch – bậc lương A–F, tờ trình định biên, quá trình công tác nhân sự, ủy quyền phê duyệt, biểu thuế TNCN 5 bậc, biến động lương tháng, tiêu chí KPI theo đơn vị/chức danh, đào tạo – chứng chỉ, chế độ BHXH & đối soát kế toán, kho văn bản quy chế công ty, phiếu hỗ trợ kỹ thuật, thông báo nội bộ và lịch sử sao lưu) được lưu an toàn tại `HRMS/App_Data/system_store.json` (`AppJsonStore`).

---

## 2. Sơ đồ Quan hệ Thực thể (24 Bảng Dữ liệu)

```mermaid
erDiagram
    Permissions ||--o{ RolePermissions : "gồm"
    Roles ||--o{ RolePermissions : "được gán"
    Roles ||--o{ UserRoles : "phân vai trò"
    UserAccounts ||--o{ UserRoles : "thuộc"
    UserAccounts ||--o{ AuditLogs : "thực hiện"

    Departments ||--o{ Departments : "đơn vị cha"
    Departments ||--o{ Positions : "có chức danh"
    Departments ||--o{ Employees : "trực thuộc"
    Positions ||--o{ Employees : "giữ vị trí"
    Employees ||--o| Departments : "trưởng đơn vị"

    Employees ||--o| UserAccounts : "tài khoản 0..1"
    Employees ||--o{ Dependents : "người phụ thuộc"
    Employees ||--o{ LaborContracts : "ký hợp đồng"
    LaborContracts ||--o{ LaborContracts : "phụ lục"
    Positions ||--o{ RecruitmentRequests : "theo định biên"
    Employees ||--o{ RecruitmentRequests : "lập / duyệt"

    Shifts ||--o{ AttendanceRecords : "theo ca"
    TimesheetPeriods ||--o{ AttendanceRecords : "thuộc kỳ công"
    Employees ||--o{ AttendanceRecords : "chấm công"
    Employees ||--o{ LeaveRequests : "nộp / duyệt đơn"

    Employees ||--o{ PerformanceReviews : "đánh giá KPI"
    Employees ||--o{ RewardDisciplines : "quyết định NS"

    Employees ||--o{ SalaryFormulas : "duyệt công thức"
    TimesheetPeriods ||--o| PayrollPeriods : "chuyển tính lương"
    PayrollPeriods ||--o{ PayrollDetails : "gồm dòng lương"
    Employees ||--o{ PayrollDetails : "nhận lương"
    SalaryFormulas ||--o{ PayrollDetails : "áp dụng"
    PayrollDetails ||--o| TaxCalculationDetails : "chi tiết thuế TNCN"

    Employees ||--o| InsuranceProfiles : "sổ BHXH"
    InsuranceProfiles ||--o{ InsuranceAdjustments : "biến động BHXH"
    InsuranceAdjustments o|--o{ PayrollDetails : "đối chiếu trích nộp"
```

---

## 3. Danh mục 24 Bảng theo Phân hệ

| Nhóm Phân hệ | Tên bảng vật lý | Mô tả vai trò trong hệ thống |
|---|---|---|
| **Quản trị & Bảo mật** | `Permissions` | Danh mục 72 quyền hạt nhân (`12 phân hệ × 6 hành động`) |
| | `Roles` | Nhóm vai trò phân quyền gắn phạm vi dữ liệu `DataScope` (`Company`, `Department`, `Self`) |
| | `RolePermissions` | Bảng trung gian M:N phân rã quyền cho từng vai trò |
| | `UserAccounts` | Tài khoản đăng nhập, khóa tạm thời sau 5 lần sai mật khẩu, hẹn khóa nghỉ việc |
| | `UserRoles` | Bảng trung gian M:N gán nhiều vai trò cho một tài khoản |
| | `AuditLogs` | Nhật ký truy vết kiểm toán bất biến (Append-only qua Trigger) |
| **Tổ chức & Hồ sơ** | `Departments` | Cây cơ cấu tổ chức tối đa 6 cấp kèm trưởng bộ phận |
| | `Positions` | Vị trí chức danh, hạn mức định biên (`HeadcountLimit`), dải lương, chuẩn thử việc |
| | `Employees` | Hồ sơ nhân sự gốc (`NV-YYYY-XXXX`), mã hóa CCCD/ngân hàng, phép tồn |
| | `Dependents` | Danh sách người phụ thuộc giảm trừ gia cảnh thuế TNCN |
| | `LaborContracts` | Hợp đồng lao động (Thử việc/Xác định/Không xác định) và Phụ lục HĐLĐ |
| **Tuyển dụng** | `RecruitmentRequests` | Yêu cầu tuyển dụng kiểm tra định biên + JSON ứng viên/phỏng vấn |
| **Chấm công** | `Shifts` | Danh mục ca làm việc hành chính / ca đêm và giờ chuẩn |
| | `TimesheetPeriods` | Kỳ công hàng tháng, công chuẩn và trạng thái khóa sổ |
| | `AttendanceRecords` | Nhật ký chấm công từng ngày theo nhân viên và ca |
| | `LeaveRequests` | Đơn xin nghỉ phép, đi muộn/về sớm, công tác, tăng ca và Hồ sơ xin nghỉ việc |
| **Đánh giá & Quyết định** | `PerformanceReviews` | Phiếu đánh giá hiệu suất định kỳ theo điểm tự chấm & quản lý chấm |
| | `RewardDisciplines` | Quyết định nhân sự (Khen thưởng, Kỷ luật, Điều chỉnh lương, Bổ nhiệm) |
| **Tiền lương & Thuế** | `SalaryFormulas` | Công thức tính lương động (AST Evaluator) và lịch sử phiên bản |
| | `PayrollPeriods` | Kỳ lương tổng hợp, tiến độ duyệt 3 cấp, trạng thái khóa/xuất ngân hàng |
| | `PayrollDetails` | Bảng chi tiết lương từng nhân viên (hỗ trợ tách 2 chặng tăng lương giữa tháng) |
| | `TaxCalculationDetails` | Diễn giải chi tiết tính thuế TNCN 5 bậc lũy tiến từng phần / khấu trừ 10% |
| **Bảo hiểm** | `InsuranceProfiles` | Hồ sơ sổ BHXH, thẻ BHYT, mã KCB ban đầu theo nhân viên |
| | `InsuranceAdjustments` | Biến động tăng/giảm/điều chỉnh mức đóng/tạm hoãn BHXH hàng tháng |

---

## 4. Từ điển Dữ liệu (Data Dictionary)

### 4.1. `Permissions` — Danh mục quyền hạn chức năng
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `PermissionId` | `int IDENTITY` | NOT NULL | **PK** |
| `ModuleCode` | `nvarchar(40)` | NOT NULL | **UQ** (cùng `ActionType`) — Mã phân hệ (`SYSTEM` .. `HELP`) |
| `ActionType` | `nvarchar(20)` | NOT NULL | **UQ** (cùng `ModuleCode`) — `View`, `Create`, `Edit`, `Delete`, `Approve`, `Export` |
| `Description` | `nvarchar(200)` | NOT NULL | Mô tả quyền hiển thị trên ma trận phân quyền |

### 4.2. `Roles` — Nhóm vai trò phân quyền
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `RoleId` | `int IDENTITY` | NOT NULL | **PK** |
| `RoleName` | `nvarchar(80)` | NOT NULL | **UQ** — Tên vai trò (ví dụ: `Quản trị viên Hệ thống`) |
| `DataScope` | `nvarchar(20)` | NOT NULL | Phạm vi dữ liệu: `Company`, `Department`, `Self` |
| `Description` | `nvarchar(300)` | NULL | Mô tả phạm vi và trách nhiệm vai trò |

### 4.3. `RolePermissions` — Ma trận Vai trò ↔ Quyền
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `RoleId` | `int` | NOT NULL | **PK, FK** -> `Roles(RoleId)` (`ON DELETE CASCADE`) |
| `PermissionId` | `int` | NOT NULL | **PK, FK** -> `Permissions(PermissionId)` (`ON DELETE CASCADE`) |

### 4.4. `UserAccounts` — Tài khoản người dùng hệ thống
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `AccountId` | `int IDENTITY` | NOT NULL | **PK** |
| `EmployeeId` | `int` | NULL | **FK, UQ Filtered (`WHERE EmployeeId IS NOT NULL`)** -> `Employees(EmployeeId)` |
| `Username` | `nvarchar(50)` | NOT NULL | **UQ** — Tên đăng nhập hệ thống |
| `PasswordHash` | `nvarchar(255)` | NOT NULL | Giá trị băm SHA-256 mật khẩu |
| `FailedAttempts` | `int` | NOT NULL | Số lần đăng nhập sai liên tiếp (khóa tạm thời tại ngưỡng 5) |
| `AccountStatus` | `nvarchar(20)` | NOT NULL | Trạng thái: `Active`, `Locked` |
| `LastLoginAt` | `datetime2` | NULL | Thời điểm đăng nhập thành công gần nhất |
| `ScheduledLockAt` | `datetime2` | NULL | Lịch khóa tự động sau 24:00 ngày làm việc cuối |

### 4.5. `UserRoles` — Gán vai trò cho tài khoản
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `AccountId` | `int` | NOT NULL | **PK, FK** -> `UserAccounts(AccountId)` (`ON DELETE CASCADE`) |
| `RoleId` | `int` | NOT NULL | **PK, FK** -> `Roles(RoleId)` (`ON DELETE CASCADE`) |

### 4.6. `AuditLogs` — Nhật ký kiểm toán truy vết (Append-only)
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `LogId` | `bigint IDENTITY` | NOT NULL | **PK** — Trigger `TR_AuditLogs_AppendOnly` cấm `UPDATE`/`DELETE` |
| `AccountId` | `int` | NULL | **FK** -> `UserAccounts(AccountId)` |
| `ActionName` | `nvarchar(100)` | NOT NULL | Mã sự kiện (ví dụ: `LOGIN_SUCCESS`, `PAYROLL_LOCK_AND_PUBLISH`) |
| `TargetTable` | `nvarchar(80)` | NOT NULL | Tên bảng/đối tượng bị tác động |
| `RecordKey` | `nvarchar(80)` | NOT NULL | Mã/khóa bản ghi bị tác động |
| `OldValue` | `nvarchar(max)` | NULL | Giá trị trước thay đổi |
| `NewValue` | `nvarchar(max)` | NULL | Giá trị sau thay đổi hoặc diễn giải chi tiết |
| `IpAddress` | `nvarchar(50)` | NULL | Địa chỉ IP máy trạm gửi yêu cầu |
| `CreatedAt` | `datetime2` | NOT NULL | Dấu thời gian ghi nhật ký |

### 4.7. `Departments` — Cơ cấu tổ chức phân cấp
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `DepartmentId` | `int IDENTITY` | NOT NULL | **PK** |
| `ParentDepartmentId` | `int` | NULL | **FK** -> `Departments(DepartmentId)` (tự tham chiếu đơn vị cha) |
| `ManagerEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` (Trưởng phòng/đơn vị) |
| `DepartmentCode` | `nvarchar(30)` | NOT NULL | **UQ** — Mã đơn vị (ví dụ: `CTY-TL`, `PB-KTPM`) |
| `DepartmentName` | `nvarchar(150)` | NOT NULL | Tên đầy đủ đơn vị |
| `UnitType` | `nvarchar(30)` | NOT NULL | Phân loại cấp đơn vị (`Company`, `Branch`, `Division`, `Department`, `Team`) |
| `CostCenterCode` | `nvarchar(30)` | NOT NULL | Mã trung tâm chi phí phục vụ hạch toán phân bổ quỹ lương |
| `RegionZone` | `nvarchar(20)` | NOT NULL | Vùng lương tối thiểu (`Vùng I`..`Vùng IV`) |
| `OfficeLatitude` | `float` | NOT NULL | Vĩ độ GPS văn phòng / chi nhánh phục vụ xác thực chấm công |
| `OfficeLongitude` | `float` | NOT NULL | Kinh độ GPS văn phòng / chi nhánh |
| `AllowedRadiusMeters` | `int` | NOT NULL | Bán kính cho phép chấm công GPS (mét) |
| `AllowedWifiIpPrefix` | `nvarchar(50)` | NULL | Tiền tố dải IP Wi-Fi nội bộ hợp lệ |
| `HierarchyLevel` | `int` | NOT NULL | **CHECK (`BETWEEN 1 AND 6`)** — Cấp bậc trên cây tổ chức |
| `EffectiveDate` | `date` | NOT NULL | Ngày hiệu lực |
| `DepartmentStatus` | `nvarchar(20)` | NOT NULL | `Active`, `Inactive` |

### 4.8. `Positions` — Vị trí chức danh & Định biên
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `PositionId` | `int IDENTITY` | NOT NULL | **PK** |
| `DepartmentId` | `int` | NOT NULL | **FK** -> `Departments(DepartmentId)` |
| `PositionCode` | `nvarchar(30)` | NOT NULL | **UQ** — Mã chức danh (`CD-CEO`, `CD-DEV`, ...) |
| `PositionTitle` | `nvarchar(150)` | NOT NULL | Tên vị trí công việc |
| `HeadcountLimit` | `int` | NOT NULL | Hạn mức định biên tối đa của chức danh |
| `DefaultSalaryGrade` | `nvarchar(20)` | NOT NULL | Ngạch lương chuẩn gắn với chức danh (`Ngạch A`..`Ngạch F`) |
| `MinSalary` | `decimal(18,2)` | NOT NULL | Mức lương sàn của chức danh |
| `MaxSalary` | `decimal(18,2)` | NOT NULL | Mức lương trần của chức danh |
| `SalaryRange` | `nvarchar(100)` | NOT NULL | Chuỗi mô tả dải lương |
| `EducationLevel` | `nvarchar(30)` | NOT NULL | Bậc trình độ chuẩn (`Manager`, `University`, `College`, `Other`) |

### 4.9. `Employees` — Hồ sơ nhân viên
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `EmployeeId` | `int IDENTITY` | NOT NULL | **PK** |
| `DepartmentId` | `int` | NOT NULL | **FK** -> `Departments(DepartmentId)` |
| `PositionId` | `int` | NOT NULL | **FK** -> `Positions(PositionId)` |
| `EmployeeCode` | `nvarchar(25)` | NOT NULL | **UQ** — Mã NV định dạng `NV-YYYY-XXXX` |
| `FullName` | `nvarchar(120)` | NOT NULL | Họ và tên nhân viên |
| `DateOfBirth` | `date` | NOT NULL | Ngày sinh (ràng buộc đủ 18 tuổi khi vào làm) |
| `Gender` | `nvarchar(15)` | NOT NULL | Giới tính |
| `NationalIdEncrypted` | `nvarchar(255)` | NOT NULL | **UQ** — Số CCCD 12 số đã mã hóa AES-256 |
| `NationalIdIssueDate` | `date` | NULL | Ngày cấp CCCD |
| `NationalIdIssuePlace` | `nvarchar(150)` | NULL | Nơi cấp CCCD |
| `PhoneNumber` | `nvarchar(20)` | NOT NULL | Số điện thoại liên hệ |
| `WorkEmail` | `nvarchar(120)` | NOT NULL | **UQ** — Email công việc |
| `Address` | `nvarchar(300)` | NULL | Địa chỉ liên hệ / thường trú |
| `MaritalStatus` | `nvarchar(20)` | NULL | Tình trạng hôn nhân |
| `EducationDegree` | `nvarchar(60)` | NOT NULL | Trình độ học vấn (Đại học, Thạc sĩ, Tiến sĩ...) |
| `MajorName` | `nvarchar(120)` | NULL | Chuyên ngành đào tạo |
| `SalaryGradeCode` | `nvarchar(20)` | NOT NULL | Ngạch lương hiện hưởng (`Ngạch A`..`Ngạch F`) |
| `SalaryStepNumber` | `int` | NOT NULL | Bậc lương hiện hưởng (`1..5`) |
| `TaxCode` | `nvarchar(20)` | NULL | Mã số thuế cá nhân |
| `IsNonResident` | `bit` | NOT NULL | Cờ đối tượng không cư trú (áp thuế TNCN theo quy định) |
| `BankAccountEncrypted` | `nvarchar(255)` | NULL | Số tài khoản ngân hàng mã hóa AES-256 |
| `BankName` | `nvarchar(120)` | NULL | Tên ngân hàng thụ hưởng |
| `AvatarPath` | `nvarchar(300)` | NULL | Đường dẫn ảnh đại diện |
| `DocumentPath` | `nvarchar(300)` | NULL | Đường dẫn tài liệu hồ sơ đính kèm |
| `DataProcessingConsent` | `bit` | NOT NULL | Đồng ý xử lý dữ liệu cá nhân (Nghị định 13/2023/NĐ-CP) |
| `CarryOverLeaveDays` | `decimal(5,2)` | NOT NULL | Số ngày phép tồn chuyển tiếp (hết hạn sau 31/03) |
| `CompensatoryLeaveDays` | `decimal(5,2)` | NOT NULL | Số ngày phép nghỉ bù quy đổi từ làm thêm giờ (OT) |
| `PendingProfileJson` | `nvarchar(max)` | NULL | Yêu cầu chỉnh sửa hồ sơ cá nhân kèm tệp đính kèm chờ HR duyệt |
| `HireDate` | `date` | NOT NULL | Ngày bắt đầu làm việc |
| `ResignationDate` | `date` | NULL | Ngày nghỉ việc chính thức (tất toán nghỉ việc) |
| `WorkStatus` | `nvarchar(25)` | NOT NULL | `Active`, `Probation`, `Suspended`, `Resigned` |

### 4.10. `Dependents` — Người phụ thuộc giảm trừ gia cảnh
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `DependentId` | `int IDENTITY` | NOT NULL | **PK** |
| `EmployeeId` | `int` | NOT NULL | **FK** -> `Employees(EmployeeId)` |
| `FullName` | `nvarchar(120)` | NOT NULL | Họ tên người phụ thuộc |
| `DateOfBirth` | `date` | NULL | Ngày sinh người phụ thuộc |
| `NationalIdNumber` | `nvarchar(30)` | NOT NULL | **UQ** — Số định danh / CCCD người phụ thuộc |
| `Relationship` | `nvarchar(50)` | NOT NULL | Quan hệ (`Con đẻ`, `Cha mẹ`, `Vợ/Chồng`, ...) |
| `EffectiveFrom` | `date` | NOT NULL | Thời gian bắt đầu giảm trừ |
| `EffectiveTo` | `date` | NULL | Thời gian kết thúc giảm trừ |
| `DocumentPath` | `nvarchar(300)` | NULL | Tệp giấy khai sinh / chứng từ chứng minh người phụ thuộc |
| `ApprovalStatus` | `nvarchar(25)` | NOT NULL | Trạng thái thẩm định (`Pending`, `Approved`, `Rejected`) |
| `RejectReason` | `nvarchar(500)` | NULL | Lý do từ chối hồ sơ người phụ thuộc |
| `IsApproved` | `bit` | NOT NULL | Cờ đã xác nhận hồ sơ hợp lệ để tính giảm trừ thuế TNCN |

### 4.11. `LaborContracts` — Hợp đồng lao động & Phụ lục
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `ContractId` | `int IDENTITY` | NOT NULL | **PK** |
| `EmployeeId` | `int` | NOT NULL | **FK** -> `Employees(EmployeeId)` |
| `ParentContractId` | `int` | NULL | **FK** -> `LaborContracts(ContractId)` (gắn hợp đồng gốc nếu là phụ lục) |
| `ApprovedByEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` |
| `ContractNumber` | `nvarchar(40)` | NOT NULL | **UQ** — Số hợp đồng / phụ lục |
| `ContractType` | `nvarchar(30)` | NOT NULL | `Probation`, `FixedTerm`, `Indefinite`, `Appendix` |
| `StartDate` | `date` | NOT NULL | Ngày bắt đầu hiệu lực |
| `EndDate` | `date` | NULL | Ngày hết hạn (`NULL` nếu Không xác định thời hạn) |
| `OfficialSalary` | `decimal(18,2)` | NOT NULL | Lương thỏa thuận chính thức |
| `ProbationSalary` | `decimal(18,2)` | NULL | **CHECK (`IS NULL OR >= OfficialSalary * 0.85`)** (tối thiểu 85%) |
| `InsuranceSalary` | `decimal(18,2)` | NOT NULL | Mức lương làm căn cứ đóng BHXH |
| `AllowanceAmount` | `decimal(18,2)` | NOT NULL | Tổng phụ cấp cố định theo hợp đồng |
| `SalaryEncryptedPayload` | `nvarchar(500)` | NULL | Chuỗi thông số lương mã hóa AES-256 |
| `ScanFilePath` | `nvarchar(300)` | NULL | Đường dẫn bản scan hợp đồng ký số/tươi |
| `RenewalEvaluationNote` | `nvarchar(500)` | NULL | Kết quả đánh giá trước gia hạn / tái ký HĐLĐ |
| `IsExpiringSoon` | `bit` | NOT NULL | Cờ cảnh báo sắp hết hạn trong vòng 15/30 ngày |
| `RejectReason` | `nvarchar(500)` | NULL | Lý do từ chối phê duyệt |
| `ContractStatus` | `nvarchar(25)` | NOT NULL | `Draft`, `PendingApproval`, `Active`, `ExpiringSoon`, `Expired`, `Terminated`, `Rejected` |

### 4.12. `RecruitmentRequests` — Yêu cầu tuyển dụng & Quy trình ứng viên
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `RecruitmentRequestId` | `int IDENTITY` | NOT NULL | **PK** |
| `RequestCode` | `nvarchar(30)` | NOT NULL | **UQ** — Mã yêu cầu (`YCTD-YYYY-XXX`) |
| `PositionId` | `int` | NOT NULL | **FK** -> `Positions(PositionId)` |
| `RequestedByEmployeeId` | `int` | NOT NULL | **FK** -> `Employees(EmployeeId)` |
| `ApprovedByEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` |
| `ReplacementEmployeeId` | `int` | NULL | Nhân sự nghỉ việc được tuyển thay thế (nếu `RequestType = Replacement`) |
| `RequestType` | `nvarchar(30)` | NOT NULL | `New` (tuyển mới), `Replacement` (thay thế) |
| `Quantity` | `int` | NOT NULL | Số lượng cần tuyển |
| `ExpectedStartDate` | `date` | NOT NULL | Ngày dự kiến nhận việc |
| `DeadlineDate` | `date` | NOT NULL | Hạn đóng hồ sơ |
| `SalaryMin` | `decimal(18,2)` | NOT NULL | Mức lương đề xuất tối thiểu (>= lương tối thiểu vùng) |
| `SalaryMax` | `decimal(18,2)` | NOT NULL | Mức lương đề xuất tối đa |
| `SalaryRangeEncrypted` | `nvarchar(500)` | NULL | Khung lương mã hóa AES-256 |
| `JobDescription` | `nvarchar(2000)` | NOT NULL | Mô tả công việc |
| `CandidateCriteria` | `nvarchar(2000)` | NOT NULL | Tiêu chí tuyển chọn ứng viên |
| `IsUrgentConfirmed` | `bit` | NOT NULL | Cờ xác nhận tuyển gấp (cho phép dưới 15 ngày) |
| `IsOverHeadcount` | `bit` | NOT NULL | Cờ vượt định biên chuyển Ban Giám đốc duyệt |
| `OverHeadcountReason` | `nvarchar(1000)` | NULL | Giải trình vượt định biên (tối thiểu 50 ký tự) |
| `ProposalFilePath` | `nvarchar(300)` | NULL | Đường dẫn tờ trình vượt định biên đính kèm |
| `RejectReason` | `nvarchar(500)` | NULL | Lý do từ chối |
| `CandidatesJson` | `nvarchar(max)` | NULL | Danh sách ứng viên, CV, phỏng vấn đa vòng, duyệt Offer & checklist tiếp nhận |
| `CreatedAt` | `datetime2` | NOT NULL | Ngày tạo phiếu |
| `RequestStatus` | `nvarchar(30)` | NOT NULL | `Draft`, `PendingHrDirector`, `PendingBoard`, `Approved`, `Completed`, `Rejected` |

### 4.13. `Shifts` — Ca làm việc
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `ShiftId` | `int IDENTITY` | NOT NULL | **PK** |
| `ShiftCode` | `nvarchar(20)` | NOT NULL | **UQ** — Mã ca (`CA-HC`, `CA-GAY`, `CA-XOAY`, `CA-DEM`) |
| `ShiftName` | `nvarchar(100)` | NOT NULL | Tên ca làm việc |
| `ShiftModel` | `nvarchar(30)` | NOT NULL | Mô hình ca (`Administrative`, `Split`, `Rotating`, `Night`) |
| `StartTime` | `time` | NOT NULL | Giờ bắt đầu ca |
| `EndTime` | `time` | NOT NULL | Giờ kết thúc ca |
| `BreakStartTime` | `time` | NULL | Giờ bắt đầu nghỉ giữa ca |
| `BreakEndTime` | `time` | NULL | Giờ kết thúc nghỉ giữa ca |
| `StandardHours` | `decimal(4,2)` | NOT NULL | Số giờ chuẩn của ca |
| `IsNightShift` | `bit` | NOT NULL | Cờ phân biệt ca đêm (tính phụ cấp ca đêm) |
| `NightAllowanceMultiplier` | `decimal(4,2)` | NOT NULL | Hệ số hưởng lương ca đêm (mặc định `1.30x`) |
| `IsActive` | `bit` | NOT NULL | Trạng thái đang áp dụng / ngừng áp dụng |

### 4.14. `TimesheetPeriods` — Kỳ công hàng tháng
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `TimesheetPeriodId` | `int IDENTITY` | NOT NULL | **PK** |
| `PeriodMonth` | `int` | NOT NULL | **UQ** (cùng `PeriodYear`) — Tháng chấm công |
| `PeriodYear` | `int` | NOT NULL | **UQ** (cùng `PeriodMonth`) — Năm chấm công |
| `StandardWorkDays` | `decimal(4,1)` | NOT NULL | Số ngày công chuẩn của tháng |
| `ClosingStatus` | `nvarchar(25)` | NOT NULL | Quy trình chốt công (`Open`, `Submitted`, `Locked`) |
| `SubmittedByEmployeeId` | `int` | NULL | Chuyên viên C&B trình khóa bảng công |
| `SubmittedAt` | `datetime2` | NULL | Thời điểm trình khóa bảng công |
| `IsLocked` | `bit` | NOT NULL | Trạng thái khóa kỳ công (điều kiện tiên quyết để tính lương) |
| `LockedByEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` |
| `LockedAt` | `datetime2` | NULL | Thời điểm khóa kỳ công |

### 4.15. `AttendanceRecords` — Chi tiết chấm công từng ngày
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `AttendanceRecordId` | `int IDENTITY` | NOT NULL | **PK** |
| `TimesheetPeriodId` | `int` | NOT NULL | **FK** -> `TimesheetPeriods(TimesheetPeriodId)` |
| `EmployeeId` | `int` | NOT NULL | **FK, UQ** (cùng `WorkDate`) -> `Employees(EmployeeId)` |
| `ShiftId` | `int` | NOT NULL | **FK** -> `Shifts(ShiftId)` |
| `WorkDate` | `date` | NOT NULL | **UQ** (cùng `EmployeeId`) — Ngày làm việc |
| `CheckInTime` | `datetime2` | NULL | Giờ vào thực tế |
| `CheckOutTime` | `datetime2` | NULL | Giờ ra thực tế |
| `LateMinutes` | `int` | NOT NULL | Số phút đi muộn |
| `OvertimeHours` | `decimal(5,2)` | NOT NULL | Số giờ làm thêm được ghi nhận |
| `NightHours` | `decimal(5,2)` | NOT NULL | Số giờ làm việc ca đêm được tính phụ cấp |
| `DayType` | `nvarchar(20)` | NOT NULL | `Normal`, `Weekend`, `Holiday` |
| `WorkUnit` | `decimal(4,2)` | NOT NULL | Số công quy đổi trong ngày (`1.0`, `0.5`, `0.0`) |
| `AttendanceSource` | `nvarchar(30)` | NOT NULL | Nguồn dữ liệu (`DeviceCsv`, `WebGps`, `ManualAdjust`, `ApprovedLeave`, `IntegrationApi`) |
| `GpsCoordinates` | `nvarchar(80)` | NULL | Tọa độ GPS và sai số mét khi chấm công trực tuyến |
| `PunchIpAddress` | `nvarchar(50)` | NULL | Địa chỉ IP Wi-Fi nội bộ khi chấm công |
| `AdjustReason` | `nvarchar(300)` | NULL | Lý do hiệu chỉnh công hoặc số đơn liên thông |

### 4.16. `LeaveRequests` — Đơn từ, Ủy quyền duyệt & Hồ sơ nghỉ việc
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `LeaveRequestId` | `int IDENTITY` | NOT NULL | **PK** |
| `EmployeeId` | `int` | NOT NULL | **FK** -> `Employees(EmployeeId)` |
| `ApproverEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` |
| `DelegatedFromEmployeeId` | `int` | NULL | Mã Trưởng bộ phận gốc nếu đơn được duyệt qua Ủy quyền |
| `RequestType` | `nvarchar(30)` | NOT NULL | `AnnualLeave`, `PersonalPaid`, `SickLeave`, `MaternityLeave`, `UnpaidLeave`, `LateEarly`, `AttendanceExplanation`, `BusinessTrip`, `Overtime`, `Resignation` |
| `FromDate` | `date` | NOT NULL | Từ ngày (hoặc ngày làm việc cuối với đơn `Resignation`) |
| `ToDate` | `date` | NOT NULL | Đến ngày |
| `TotalDays` | `decimal(5,2)` | NOT NULL | Tổng số ngày nghỉ / giờ tăng ca đăng ký |
| `IsCompensatoryOt` | `bit` | NOT NULL | Quy đổi giờ tăng ca sang Quỹ phép nghỉ bù |
| `ApprovalStage` | `int` | NOT NULL | Cấp phê duyệt hiện tại (`1`..`2`) |
| `Reason` | `nvarchar(1000)` | NOT NULL | Lý do gửi đơn |
| `AttachmentPath` | `nvarchar(300)` | NULL | Tệp chứng từ đính kèm |
| `RejectReason` | `nvarchar(500)` | NULL | Lý do từ chối |
| `OffboardingJson` | `nvarchar(max)` | NULL | Dữ liệu bàn giao 4 hạng mục (`HO-01..04`) và tất toán thôi việc |
| `CreatedAt` | `datetime2` | NOT NULL | Thời điểm lập đơn |
| `RequestStatus` | `nvarchar(30)` | NOT NULL | `Pending`, `PendingHrDirector`, `Handover`, `HandoverDone`, `Completed`, `Approved`, `Rejected`, `Cancelled` |

### 4.17. `PerformanceReviews` — Đánh giá hiệu suất KPI
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `ReviewId` | `int IDENTITY` | NOT NULL | **PK** |
| `EmployeeId` | `int` | NOT NULL | **FK** -> `Employees(EmployeeId)` |
| `ReviewerEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` |
| `ReviewPeriodName` | `nvarchar(50)` | NOT NULL | Kỳ đánh giá (ví dụ: `11/2026`, `Q1/2027`) |
| `SelfScore` | `decimal(5,2)` | NULL | Điểm nhân viên tự đánh giá |
| `KpiScore` | `decimal(5,2)` | NOT NULL | Điểm quản lý thẩm định chính thức |
| `PerformanceGrade` | `nvarchar(10)` | NOT NULL | Xếp loại (`A`, `B`, `C`, `D`) |
| `PerformanceMultiplier` | `decimal(4,2)` | NOT NULL | Hệ số lương hiệu quả liên thông Tính lương (`1.20`, `1.00`, `0.85`, `0.00`) |
| `CriteriaBreakdownJson` | `nvarchar(max)` | NULL | Chi tiết điểm tự chấm & quản lý chấm theo từng tiêu chí trọng số |
| `ActionRecommendation` | `nvarchar(200)` | NULL | Đề xuất nhân sự liên thông (khen thưởng, nâng bậc, đào tạo lại) |
| `Comments` | `nvarchar(500)` | NULL | Nhận xét đánh giá |
| `ReviewStatus` | `nvarchar(25)` | NOT NULL | `SelfReview`, `ManagerReviewed`, `Finalized` |

### 4.18. `RewardDisciplines` — Quyết định nhân sự (Thưởng / Kỷ luật / Nâng ngạch bậc / Điều chuyển)
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `DecisionId` | `int IDENTITY` | NOT NULL | **PK** |
| `DecisionNumber` | `nvarchar(40)` | NOT NULL | **UQ** — Số quyết định (`QD-YYYY-XXX`) |
| `EmployeeId` | `int` | NOT NULL | **FK** -> `Employees(EmployeeId)` |
| `ProposedByEmployeeId` | `int` | NULL | Trưởng bộ phận / Nhân sự lập đề xuất ban hành quyết định |
| `ApproverEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` |
| `DecisionType` | `nvarchar(30)` | NOT NULL | `Reward`, `Discipline`, `Suspension`, `Reinstatement`, `Welfare`, `Appointment`, `Transfer`, `GradePromotion`, `SalaryAdjustment`, `Termination` |
| `Amount` | `decimal(18,2)` | NOT NULL | Giá trị tiền thưởng / khấu trừ / trợ cấp |
| `NewDepartmentId` | `int` | NULL | Mã phòng ban mới (khi điều chuyển) |
| `NewPositionId` | `int` | NULL | Mã chức danh mới (khi bổ nhiệm/điều chuyển) |
| `NewSalaryGrade` | `nvarchar(20)` | NULL | Ngạch lương mới (khi nâng ngạch/bậc) |
| `NewSalaryStep` | `int` | NULL | Bậc lương mới |
| `OldSalary` | `decimal(18,2)` | NULL | Mức lương cũ trước điều chỉnh |
| `NewSalary` | `decimal(18,2)` | NULL | Mức lương mới (kích hoạt tách kỳ nếu hiệu lực giữa tháng) |
| `EffectiveDate` | `date` | NOT NULL | Ngày quyết định bắt đầu có hiệu lực |
| `IsTaxable` | `bit` | NOT NULL | Cờ xác định khoản thu nhập có chịu thuế TNCN hay miễn thuế |
| `IsAppliedToProfile` | `bit` | NOT NULL | Cờ đánh dấu đã đồng bộ thay đổi hiệu lực lên Hồ sơ NV |
| `EvidenceFilePath` | `nvarchar(300)` | NULL | Tệp biên bản / minh chứng quyết định |
| `Reason` | `nvarchar(1000)` | NOT NULL | Nội dung / lý do ban hành quyết định |
| `RejectReason` | `nvarchar(500)` | NULL | Lý do từ chối phê duyệt |
| `DecisionStatus` | `nvarchar(25)` | NOT NULL | `Draft`, `PendingHrDirector`, `PendingBoard`, `Approved`, `Rejected` |

### 4.19. `SalaryFormulas` — Công thức tính lương động
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `FormulaId` | `int IDENTITY` | NOT NULL | **PK** |
| `ApprovedByEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` |
| `FormulaCode` | `nvarchar(30)` | NOT NULL | **UQ** — Mã công thức (`CT-CHUAN-2026`, ...) |
| `FormulaName` | `nvarchar(150)` | NOT NULL | Tên công thức |
| `TargetGroup` | `nvarchar(30)` | NOT NULL | Nhóm áp dụng (`All`, `Office`, `Probation`, ...) |
| `ExpressionText` | `nvarchar(1000)` | NOT NULL | Biểu thức toán học kiểm tra AST và chặn tham chiếu vòng |
| `EffectiveFrom` | `date` | NOT NULL | Ngày bắt đầu áp dụng |
| `EffectiveTo` | `date` | NULL | Ngày kết thúc hiệu lực |
| `RejectReason` | `nvarchar(500)` | NULL | Lý do từ chối |
| `FormulaStatus` | `nvarchar(25)` | NOT NULL | `Draft`, `PendingApproval`, `Active`, `Inactive`, `Rejected` |

### 4.20. `PayrollPeriods` — Kỳ tính và khóa sổ bảng lương
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `PayrollPeriodId` | `int IDENTITY` | NOT NULL | **PK** |
| `TimesheetPeriodId` | `int` | NOT NULL | **FK, UQ** -> `TimesheetPeriods(TimesheetPeriodId)` |
| `PeriodMonth` | `int` | NOT NULL | **UQ** (cùng `PeriodYear`) — Tháng tính lương |
| `PeriodYear` | `int` | NOT NULL | **UQ** (cùng `PeriodMonth`) — Năm tính lương |
| `TotalGrossAmount` | `decimal(18,2)` | NOT NULL | Tổng quỹ thu nhập Gross cả kỳ |
| `TotalNetAmount` | `decimal(18,2)` | NOT NULL | Tổng quỹ thực lĩnh Net chi trả |
| `ApprovalLevel` | `int` | NOT NULL | **CHECK (`BETWEEN 0 AND 3`)** — Cấp đã duyệt (`0..3`) |
| `PayrollStatus` | `nvarchar(30)` | NOT NULL | `Draft`, `PendingAccountant`, `PendingHrDirector`, `PendingBoard`, `Locked`, `Rejected` |
| `RejectReason` | `nvarchar(500)` | NULL | Lý do trả lại kỳ lương |
| `UnlockReason` | `nvarchar(500)` | NULL | Lý do xin mở khóa sổ khẩn cấp |
| `UnlockApprovedByHr` | `bit` | NOT NULL | Cờ GĐ Nhân sự đồng thuận mở khóa |
| `UnlockApprovedByBoard` | `bit` | NOT NULL | Cờ Ban Giám đốc đồng thuận mở khóa |
| `IsBankExported` | `bit` | NOT NULL | Đã xuất file lệnh chi ngân hàng (khóa vĩnh viễn thao tác mở khóa) |
| `PayslipsPublishedAt` | `datetime2` | NULL | Thời điểm phát hành phiếu lương ESS |
| `LockedAt` | `datetime2` | NULL | Thời điểm chốt khóa sổ bảng lương chính thức |
| `RowVersion` | `rowversion` | NULL | Token kiểm soát xung đột đồng thời (Optimistic Locking) |

### 4.21. `PayrollDetails` — Chi tiết phiếu lương nhân viên
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `PayrollDetailId` | `int IDENTITY` | NOT NULL | **PK** |
| `PayrollPeriodId` | `int` | NOT NULL | **FK, UQ** (cùng `EmployeeId`) -> `PayrollPeriods(PayrollPeriodId)` (`ON DELETE CASCADE`) |
| `EmployeeId` | `int` | NOT NULL | **FK, UQ** (cùng `PayrollPeriodId`) -> `Employees(EmployeeId)` |
| `SalaryFormulaId` | `int` | NOT NULL | **FK** -> `SalaryFormulas(FormulaId)` |
| `InsuranceAdjustmentId` | `int` | NULL | **FK** -> `InsuranceAdjustments(InsuranceAdjustmentId)` |
| `ActualWorkDays` | `decimal(5,2)` | NOT NULL | Số ngày công hưởng lương thực tế |
| `TimeSalary` | `decimal(18,2)` | NOT NULL | Lương thời gian (đã xử lý tách 2 chặng nếu tăng lương giữa tháng) |
| `OvertimePay` | `decimal(18,2)` | NOT NULL | Tiền làm thêm giờ (hệ số 150%, 200%, 300%) |
| `NightShiftAllowance` | `decimal(18,2)` | NOT NULL | Phụ cấp làm việc ca đêm |
| `KpiPerformancePay` | `decimal(18,2)` | NOT NULL | Lương hiệu quả liên thông từ hệ số xếp loại KPI |
| `AllowanceTotal` | `decimal(18,2)` | NOT NULL | Tổng phụ cấp cố định &amp; biến động |
| `BonusTotal` | `decimal(18,2)` | NOT NULL | Tổng khen thưởng, phúc lợi &amp; thưởng kỳ |
| `AdvanceDeduction` | `decimal(18,2)` | NOT NULL | Khấu trừ khoản tạm ứng lương trong tháng |
| `OtherDeduction` | `decimal(18,2)` | NOT NULL | Tổng các khoản khấu trừ trách nhiệm / kỷ luật / truy thu |
| `GrossSalary` | `decimal(18,2)` | NOT NULL | Tổng thu nhập trước khấu trừ |
| `InsuranceDeduction` | `decimal(18,2)` | NOT NULL | Phần BHXH/BHYT/BHTN NLĐ đóng (`10.5%`, miễn thử việc & nghỉ >=14 ngày) |
| `PersonalIncomeTaxAmount` | `decimal(18,2)` | NOT NULL | Thuế TNCN phải nộp |
| `UnionFee` | `decimal(18,2)` | NOT NULL | Kinh phí / đoàn phí công đoàn |
| `NetSalary` | `decimal(18,2)` | NOT NULL | Lương thực lĩnh chuyển khoản |
| `EncryptedFinancialPayload` | `nvarchar(600)` | NULL | Payload lương Net/Gross mã hóa AES-256 |
| `IsNegativeFlag` | `bit` | NOT NULL | Cờ cảnh báo thực lĩnh âm (`Net < 0`) cần rà soát |
| `ExplanationNote` | `nvarchar(500)` | NULL | Diễn giải công thức và tách chặng lương |

### 4.22. `TaxCalculationDetails` — Chi tiết tính thuế TNCN
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `TaxCalculationId` | `int IDENTITY` | NOT NULL | **PK** |
| `PayrollDetailId` | `int` | NOT NULL | **FK, UQ** -> `PayrollDetails(PayrollDetailId)` (`ON DELETE CASCADE`) |
| `TaxableIncome` | `decimal(18,2)` | NOT NULL | Tổng thu nhập chịu thuế |
| `ExemptIncome` | `decimal(18,2)` | NOT NULL | Thu nhập được miễn thuế (ăn ca, phần chênh OT vượt 100%, ...) |
| `PersonalDeduction` | `decimal(18,2)` | NOT NULL | Giảm trừ gia cảnh bản thân (15.500.000 VND) |
| `DependentCount` | `int` | NOT NULL | Số người phụ thuộc hợp lệ đang áp dụng |
| `DependentDeduction` | `decimal(18,2)` | NOT NULL | Tổng giảm trừ người phụ thuộc (`6.200.000 × DependentCount`) |
| `InsuranceDeduction` | `decimal(18,2)` | NOT NULL | Bảo hiểm bắt buộc được trừ trước tính thuế |
| `AssessableIncome` | `decimal(18,2)` | NOT NULL | Thu nhập tính thuế (`Max(0, Taxable - Deductions)`) |
| `TaxMethod` | `nvarchar(25)` | NOT NULL | `Progressive5Tier`, `Flat10Percent`, `Flat20NonResident` |
| `TaxPayable` | `decimal(18,2)` | NOT NULL | Tổng số thuế TNCN phải khấu trừ |
| `TaxBracketBreakdownJson` | `nvarchar(max)` | NULL | Chi tiết lũy tiến từng bậc thuế (Bậc 1..5) dạng JSON |

### 4.23. `InsuranceProfiles` — Hồ sơ sổ BHXH & Thẻ BHYT
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `InsuranceProfileId` | `int IDENTITY` | NOT NULL | **PK** |
| `EmployeeId` | `int` | NOT NULL | **FK, UQ** -> `Employees(EmployeeId)` |
| `SocialInsuranceNumber` | `nvarchar(20)` | NOT NULL | **UQ** — Mã số BHXH 10 chữ số |
| `SocialInsuranceEncrypted` | `nvarchar(255)` | NULL | Mã số sổ BHXH mã hóa AES-256 |
| `HealthCardNumber` | `nvarchar(30)` | NULL | Số thẻ BHYT |
| `HospitalCode` | `nvarchar(30)` | NOT NULL | Mã cơ sở khám chữa bệnh ban đầu |
| `HospitalName` | `nvarchar(150)` | NULL | Tên bệnh viện / phòng khám ĐK BHYT ban đầu |
| `CardExpiryDate` | `date` | NULL | Ngày hết hạn thẻ BHYT |

### 4.24. `InsuranceAdjustments` — Biến động & Đóng BHXH hàng tháng
| Cột | Kiểu dữ liệu | Bắt buộc | Ràng buộc & Ý nghĩa |
|---|---|---|---|
| `InsuranceAdjustmentId` | `int IDENTITY` | NOT NULL | **PK** |
| `InsuranceProfileId` | `int` | NOT NULL | **FK, UQ** (cùng `PeriodMonth, PeriodYear`) -> `InsuranceProfiles(InsuranceProfileId)` |
| `ApprovedByEmployeeId` | `int` | NULL | **FK** -> `Employees(EmployeeId)` |
| `PeriodMonth` | `int` | NOT NULL | **UQ** (cùng `InsuranceProfileId, PeriodYear`) — Tháng báo tăng/giảm |
| `PeriodYear` | `int` | NOT NULL | **UQ** (cùng `InsuranceProfileId, PeriodMonth`) — Năm báo tăng/giảm |
| `ChangeType` | `nvarchar(25)` | NOT NULL | `Unchanged`, `Increase`, `Decrease`, `SalaryAdjust`, `Suspend` |
| `InsuranceSalaryBase` | `decimal(18,2)` | NOT NULL | **CHECK (`<= 50600000`)** — Mức lương làm căn cứ đóng BHXH tháng này |
| `EmployerRate` | `decimal(5,2)` | NOT NULL | Tỷ lệ doanh nghiệp đóng (`21.5%`) |
| `EmployeeRate` | `decimal(5,2)` | NOT NULL | Tỷ lệ người lao động đóng (`10.5%`) |
| `IsManual` | `bit` | NOT NULL | Cờ điều chỉnh thủ công bởi chuyên viên C&B |
| `Note` | `nvarchar(500)` | NULL | Ghi chú biến động (nghỉ thai sản/không lương >= 14 ngày, tăng lương, nghỉ việc...) |
| `RejectReason` | `nvarchar(500)` | NULL | Lý do Giám đốc NS từ chối duyệt danh sách |
| `AdjustmentStatus` | `nvarchar(25)` | NOT NULL | `Draft`, `PendingApproval`, `Finalized`, `Rejected` |
