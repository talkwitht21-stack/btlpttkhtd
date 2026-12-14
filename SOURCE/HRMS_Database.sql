-- ============================================================================
-- HỆ THỐNG QUẢN LÝ NHÂN SỰ CÔNG TY (HRMS) - PHẦN MỀM QUẢN LÝ NHÂN SỰ
-- Kịch bản khởi tạo Cơ sở dữ liệu SQL Server (24 bảng dữ liệu nghiệp vụ)
-- Mật khẩu tài khoản mẫu: 123456 (SHA-256) | Dữ liệu nhạy cảm mã hóa AES-256
-- ============================================================================

IF DB_ID(N'HRMSDb') IS NULL
BEGIN
    CREATE DATABASE [HRMSDb];
END
GO

USE [HRMSDb];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- Hủy bỏ các ràng buộc khóa ngoại / trigger / bảng cũ nếu tái tạo từ đầu
IF OBJECT_ID(N'dbo.TR_AuditLogs_AppendOnly', N'TR') IS NOT NULL
    DROP TRIGGER [dbo].[TR_AuditLogs_AppendOnly];
GO

IF OBJECT_ID(N'dbo.Departments', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.FK_Departments_Employees_ManagerEmployeeId', N'F') IS NOT NULL
    ALTER TABLE [dbo].[Departments] DROP CONSTRAINT [FK_Departments_Employees_ManagerEmployeeId];
IF OBJECT_ID(N'dbo.AuditLogs', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.FK_AuditLogs_UserAccounts_AccountId', N'F') IS NOT NULL
    ALTER TABLE [dbo].[AuditLogs] DROP CONSTRAINT [FK_AuditLogs_UserAccounts_AccountId];
IF OBJECT_ID(N'dbo.AttendanceRecords', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.FK_AttendanceRecords_Employees_EmployeeId', N'F') IS NOT NULL
    ALTER TABLE [dbo].[AttendanceRecords] DROP CONSTRAINT [FK_AttendanceRecords_Employees_EmployeeId];
IF OBJECT_ID(N'dbo.AttendanceRecords', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.FK_AttendanceRecords_TimesheetPeriods_TimesheetPeriodId', N'F') IS NOT NULL
    ALTER TABLE [dbo].[AttendanceRecords] DROP CONSTRAINT [FK_AttendanceRecords_TimesheetPeriods_TimesheetPeriodId];
GO

DROP TABLE IF EXISTS [dbo].[TaxCalculationDetails];
DROP TABLE IF EXISTS [dbo].[PayrollDetails];
DROP TABLE IF EXISTS [dbo].[PayrollPeriods];
DROP TABLE IF EXISTS [dbo].[InsuranceAdjustments];
DROP TABLE IF EXISTS [dbo].[InsuranceProfiles];
DROP TABLE IF EXISTS [dbo].[AttendanceRecords];
DROP TABLE IF EXISTS [dbo].[TimesheetPeriods];
DROP TABLE IF EXISTS [dbo].[Shifts];
DROP TABLE IF EXISTS [dbo].[LeaveRequests];
DROP TABLE IF EXISTS [dbo].[PerformanceReviews];
DROP TABLE IF EXISTS [dbo].[RewardDisciplines];
DROP TABLE IF EXISTS [dbo].[SalaryFormulas];
DROP TABLE IF EXISTS [dbo].[RecruitmentRequests];
DROP TABLE IF EXISTS [dbo].[LaborContracts];
DROP TABLE IF EXISTS [dbo].[Dependents];
DROP TABLE IF EXISTS [dbo].[UserRoles];
DROP TABLE IF EXISTS [dbo].[AuditLogs];
DROP TABLE IF EXISTS [dbo].[UserAccounts];
DROP TABLE IF EXISTS [dbo].[Employees];
DROP TABLE IF EXISTS [dbo].[Positions];
DROP TABLE IF EXISTS [dbo].[Departments];
DROP TABLE IF EXISTS [dbo].[RolePermissions];
DROP TABLE IF EXISTS [dbo].[Roles];
DROP TABLE IF EXISTS [dbo].[Permissions];
GO

-- ============================================================================
-- PHẦN 1: ĐỊNH NGHĨA CẤU TRÚC 24 BẢNG DỮ LIỆU, CHỈ MỤC VÀ RÀNG BUỘC
-- ============================================================================

CREATE TABLE [Permissions] (
    [PermissionId] int NOT NULL IDENTITY,
    [ModuleCode] nvarchar(40) NOT NULL,
    [ActionType] nvarchar(20) NOT NULL,
    [Description] nvarchar(200) NOT NULL,
    CONSTRAINT [PK_Permissions] PRIMARY KEY ([PermissionId])
);
GO


CREATE TABLE [Roles] (
    [RoleId] int NOT NULL IDENTITY,
    [RoleName] nvarchar(80) NOT NULL,
    [DataScope] nvarchar(20) NOT NULL,
    [Description] nvarchar(300) NULL,
    CONSTRAINT [PK_Roles] PRIMARY KEY ([RoleId])
);
GO


CREATE TABLE [Shifts] (
    [ShiftId] int NOT NULL IDENTITY,
    [ShiftCode] nvarchar(20) NOT NULL,
    [ShiftName] nvarchar(100) NOT NULL,
    [ShiftModel] nvarchar(30) NOT NULL,
    [StartTime] time NOT NULL,
    [EndTime] time NOT NULL,
    [BreakStartTime] time NULL,
    [BreakEndTime] time NULL,
    [StandardHours] decimal(4,2) NOT NULL,
    [IsNightShift] bit NOT NULL,
    [NightAllowanceMultiplier] decimal(4,2) NOT NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_Shifts] PRIMARY KEY ([ShiftId])
);
GO


CREATE TABLE [RolePermissions] (
    [RoleId] int NOT NULL,
    [PermissionId] int NOT NULL,
    CONSTRAINT [PK_RolePermissions] PRIMARY KEY ([RoleId], [PermissionId]),
    CONSTRAINT [FK_RolePermissions_Permissions_PermissionId] FOREIGN KEY ([PermissionId]) REFERENCES [Permissions] ([PermissionId]) ON DELETE CASCADE,
    CONSTRAINT [FK_RolePermissions_Roles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [Roles] ([RoleId]) ON DELETE CASCADE
);
GO


CREATE TABLE [AttendanceRecords] (
    [AttendanceRecordId] int NOT NULL IDENTITY,
    [TimesheetPeriodId] int NOT NULL,
    [EmployeeId] int NOT NULL,
    [ShiftId] int NOT NULL,
    [WorkDate] date NOT NULL,
    [CheckInTime] datetime2 NULL,
    [CheckOutTime] datetime2 NULL,
    [LateMinutes] int NOT NULL,
    [OvertimeHours] decimal(5,2) NOT NULL,
    [NightHours] decimal(5,2) NOT NULL,
    [DayType] nvarchar(20) NOT NULL,
    [WorkUnit] decimal(4,2) NOT NULL,
    [AttendanceSource] nvarchar(30) NOT NULL,
    [GpsCoordinates] nvarchar(80) NULL,
    [PunchIpAddress] nvarchar(50) NULL,
    [AdjustReason] nvarchar(300) NULL,
    CONSTRAINT [PK_AttendanceRecords] PRIMARY KEY ([AttendanceRecordId]),
    CONSTRAINT [FK_AttendanceRecords_Shifts_ShiftId] FOREIGN KEY ([ShiftId]) REFERENCES [Shifts] ([ShiftId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [AuditLogs] (
    [LogId] bigint NOT NULL IDENTITY,
    [AccountId] int NULL,
    [ActionName] nvarchar(100) NOT NULL,
    [TargetTable] nvarchar(80) NOT NULL,
    [RecordKey] nvarchar(80) NOT NULL,
    [OldValue] nvarchar(max) NULL,
    [NewValue] nvarchar(max) NULL,
    [IpAddress] nvarchar(50) NULL,
    [CreatedAt] datetime2 NOT NULL,
    CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([LogId])
);
GO


CREATE TABLE [Departments] (
    [DepartmentId] int NOT NULL IDENTITY,
    [ParentDepartmentId] int NULL,
    [ManagerEmployeeId] int NULL,
    [DepartmentCode] nvarchar(30) NOT NULL,
    [DepartmentName] nvarchar(150) NOT NULL,
    [UnitType] nvarchar(30) NOT NULL,
    [CostCenterCode] nvarchar(30) NOT NULL,
    [RegionZone] nvarchar(20) NOT NULL,
    [OfficeLatitude] float NOT NULL,
    [OfficeLongitude] float NOT NULL,
    [AllowedRadiusMeters] int NOT NULL,
    [AllowedWifiIpPrefix] nvarchar(50) NULL,
    [HierarchyLevel] int NOT NULL,
    [EffectiveDate] date NOT NULL,
    [DepartmentStatus] nvarchar(20) NOT NULL,
    CONSTRAINT [PK_Departments] PRIMARY KEY ([DepartmentId]),
    CONSTRAINT [CK_Departments_HierarchyLevel] CHECK ([HierarchyLevel] BETWEEN 1 AND 6),
    CONSTRAINT [FK_Departments_Departments_ParentDepartmentId] FOREIGN KEY ([ParentDepartmentId]) REFERENCES [Departments] ([DepartmentId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [Positions] (
    [PositionId] int NOT NULL IDENTITY,
    [DepartmentId] int NOT NULL,
    [PositionCode] nvarchar(30) NOT NULL,
    [PositionTitle] nvarchar(150) NOT NULL,
    [HeadcountLimit] int NOT NULL,
    [DefaultSalaryGrade] nvarchar(20) NOT NULL,
    [MinSalary] decimal(18,2) NOT NULL,
    [MaxSalary] decimal(18,2) NOT NULL,
    [SalaryRange] nvarchar(100) NOT NULL,
    [EducationLevel] nvarchar(30) NOT NULL,
    CONSTRAINT [PK_Positions] PRIMARY KEY ([PositionId]),
    CONSTRAINT [FK_Positions_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([DepartmentId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [Employees] (
    [EmployeeId] int NOT NULL IDENTITY,
    [DepartmentId] int NOT NULL,
    [PositionId] int NOT NULL,
    [EmployeeCode] nvarchar(25) NOT NULL,
    [FullName] nvarchar(120) NOT NULL,
    [DateOfBirth] date NOT NULL,
    [Gender] nvarchar(15) NOT NULL,
    [NationalIdEncrypted] nvarchar(255) NOT NULL,
    [NationalIdIssueDate] date NULL,
    [NationalIdIssuePlace] nvarchar(150) NULL,
    [PhoneNumber] nvarchar(20) NOT NULL,
    [WorkEmail] nvarchar(120) NOT NULL,
    [Address] nvarchar(300) NULL,
    [MaritalStatus] nvarchar(20) NULL,
    [EducationDegree] nvarchar(60) NOT NULL,
    [MajorName] nvarchar(120) NULL,
    [SalaryGradeCode] nvarchar(20) NOT NULL,
    [SalaryStepNumber] int NOT NULL,
    [TaxCode] nvarchar(20) NULL,
    [IsNonResident] bit NOT NULL,
    [BankAccountEncrypted] nvarchar(255) NULL,
    [BankName] nvarchar(120) NULL,
    [AvatarPath] nvarchar(300) NULL,
    [DocumentPath] nvarchar(300) NULL,
    [DataProcessingConsent] bit NOT NULL,
    [CarryOverLeaveDays] decimal(5,2) NOT NULL,
    [CompensatoryLeaveDays] decimal(5,2) NOT NULL,
    [PendingProfileJson] nvarchar(max) NULL,
    [HireDate] date NOT NULL,
    [ResignationDate] date NULL,
    [WorkStatus] nvarchar(25) NOT NULL,
    CONSTRAINT [PK_Employees] PRIMARY KEY ([EmployeeId]),
    CONSTRAINT [FK_Employees_Departments_DepartmentId] FOREIGN KEY ([DepartmentId]) REFERENCES [Departments] ([DepartmentId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Employees_Positions_PositionId] FOREIGN KEY ([PositionId]) REFERENCES [Positions] ([PositionId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [Dependents] (
    [DependentId] int NOT NULL IDENTITY,
    [EmployeeId] int NOT NULL,
    [FullName] nvarchar(120) NOT NULL,
    [DateOfBirth] date NULL,
    [NationalIdNumber] nvarchar(30) NOT NULL,
    [Relationship] nvarchar(50) NOT NULL,
    [EffectiveFrom] date NOT NULL,
    [EffectiveTo] date NULL,
    [DocumentPath] nvarchar(300) NULL,
    [ApprovalStatus] nvarchar(25) NOT NULL,
    [RejectReason] nvarchar(500) NULL,
    [IsApproved] bit NOT NULL,
    CONSTRAINT [PK_Dependents] PRIMARY KEY ([DependentId]),
    CONSTRAINT [FK_Dependents_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [InsuranceProfiles] (
    [InsuranceProfileId] int NOT NULL IDENTITY,
    [EmployeeId] int NOT NULL,
    [SocialInsuranceNumber] nvarchar(20) NOT NULL,
    [SocialInsuranceEncrypted] nvarchar(255) NULL,
    [HealthCardNumber] nvarchar(30) NULL,
    [HospitalCode] nvarchar(30) NOT NULL,
    [HospitalName] nvarchar(150) NULL,
    [CardExpiryDate] date NULL,
    CONSTRAINT [PK_InsuranceProfiles] PRIMARY KEY ([InsuranceProfileId]),
    CONSTRAINT [FK_InsuranceProfiles_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [LaborContracts] (
    [ContractId] int NOT NULL IDENTITY,
    [EmployeeId] int NOT NULL,
    [ParentContractId] int NULL,
    [ApprovedByEmployeeId] int NULL,
    [ContractNumber] nvarchar(40) NOT NULL,
    [ContractType] nvarchar(30) NOT NULL,
    [StartDate] date NOT NULL,
    [EndDate] date NULL,
    [OfficialSalary] decimal(18,2) NOT NULL,
    [ProbationSalary] decimal(18,2) NULL,
    [InsuranceSalary] decimal(18,2) NOT NULL,
    [AllowanceAmount] decimal(18,2) NOT NULL,
    [SalaryEncryptedPayload] nvarchar(500) NULL,
    [ScanFilePath] nvarchar(300) NULL,
    [RenewalEvaluationNote] nvarchar(500) NULL,
    [IsExpiringSoon] bit NOT NULL,
    [RejectReason] nvarchar(500) NULL,
    [ContractStatus] nvarchar(25) NOT NULL,
    CONSTRAINT [PK_LaborContracts] PRIMARY KEY ([ContractId]),
    CONSTRAINT [CK_LaborContracts_ProbationSalary] CHECK ([ProbationSalary] IS NULL OR [ProbationSalary] >= [OfficialSalary] * 0.85),
    CONSTRAINT [FK_LaborContracts_Employees_ApprovedByEmployeeId] FOREIGN KEY ([ApprovedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LaborContracts_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LaborContracts_LaborContracts_ParentContractId] FOREIGN KEY ([ParentContractId]) REFERENCES [LaborContracts] ([ContractId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [LeaveRequests] (
    [LeaveRequestId] int NOT NULL IDENTITY,
    [EmployeeId] int NOT NULL,
    [ApproverEmployeeId] int NULL,
    [DelegatedFromEmployeeId] int NULL,
    [RequestType] nvarchar(30) NOT NULL,
    [FromDate] date NOT NULL,
    [ToDate] date NOT NULL,
    [TotalDays] decimal(5,2) NOT NULL,
    [IsCompensatoryOt] bit NOT NULL,
    [ApprovalStage] int NOT NULL,
    [Reason] nvarchar(1000) NOT NULL,
    [AttachmentPath] nvarchar(300) NULL,
    [RejectReason] nvarchar(500) NULL,
    [OffboardingJson] nvarchar(max) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [RequestStatus] nvarchar(30) NOT NULL,
    CONSTRAINT [PK_LeaveRequests] PRIMARY KEY ([LeaveRequestId]),
    CONSTRAINT [FK_LeaveRequests_Employees_ApproverEmployeeId] FOREIGN KEY ([ApproverEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_LeaveRequests_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [PerformanceReviews] (
    [ReviewId] int NOT NULL IDENTITY,
    [EmployeeId] int NOT NULL,
    [ReviewerEmployeeId] int NULL,
    [ReviewPeriodName] nvarchar(50) NOT NULL,
    [SelfScore] decimal(5,2) NULL,
    [KpiScore] decimal(5,2) NOT NULL,
    [PerformanceGrade] nvarchar(10) NOT NULL,
    [PerformanceMultiplier] decimal(4,2) NOT NULL,
    [CriteriaBreakdownJson] nvarchar(max) NULL,
    [ActionRecommendation] nvarchar(200) NULL,
    [Comments] nvarchar(500) NULL,
    [ReviewStatus] nvarchar(25) NOT NULL,
    CONSTRAINT [PK_PerformanceReviews] PRIMARY KEY ([ReviewId]),
    CONSTRAINT [FK_PerformanceReviews_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_PerformanceReviews_Employees_ReviewerEmployeeId] FOREIGN KEY ([ReviewerEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [RecruitmentRequests] (
    [RecruitmentRequestId] int NOT NULL IDENTITY,
    [RequestCode] nvarchar(30) NOT NULL,
    [PositionId] int NOT NULL,
    [RequestedByEmployeeId] int NOT NULL,
    [ApprovedByEmployeeId] int NULL,
    [ReplacementEmployeeId] int NULL,
    [RequestType] nvarchar(30) NOT NULL,
    [Quantity] int NOT NULL,
    [ExpectedStartDate] date NOT NULL,
    [DeadlineDate] date NOT NULL,
    [SalaryMin] decimal(18,2) NOT NULL,
    [SalaryMax] decimal(18,2) NOT NULL,
    [SalaryRangeEncrypted] nvarchar(500) NULL,
    [JobDescription] nvarchar(2000) NOT NULL,
    [CandidateCriteria] nvarchar(2000) NOT NULL,
    [IsUrgentConfirmed] bit NOT NULL,
    [IsOverHeadcount] bit NOT NULL,
    [OverHeadcountReason] nvarchar(1000) NULL,
    [ProposalFilePath] nvarchar(300) NULL,
    [RejectReason] nvarchar(500) NULL,
    [CandidatesJson] nvarchar(max) NULL,
    [CreatedAt] datetime2 NOT NULL,
    [RequestStatus] nvarchar(30) NOT NULL,
    CONSTRAINT [PK_RecruitmentRequests] PRIMARY KEY ([RecruitmentRequestId]),
    CONSTRAINT [FK_RecruitmentRequests_Employees_ApprovedByEmployeeId] FOREIGN KEY ([ApprovedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_RecruitmentRequests_Employees_RequestedByEmployeeId] FOREIGN KEY ([RequestedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_RecruitmentRequests_Positions_PositionId] FOREIGN KEY ([PositionId]) REFERENCES [Positions] ([PositionId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [RewardDisciplines] (
    [DecisionId] int NOT NULL IDENTITY,
    [DecisionNumber] nvarchar(40) NOT NULL,
    [EmployeeId] int NOT NULL,
    [ProposedByEmployeeId] int NULL,
    [ApproverEmployeeId] int NULL,
    [DecisionType] nvarchar(30) NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [NewDepartmentId] int NULL,
    [NewPositionId] int NULL,
    [NewSalaryGrade] nvarchar(20) NULL,
    [NewSalaryStep] int NULL,
    [OldSalary] decimal(18,2) NULL,
    [NewSalary] decimal(18,2) NULL,
    [EffectiveDate] date NOT NULL,
    [IsTaxable] bit NOT NULL,
    [IsAppliedToProfile] bit NOT NULL,
    [EvidenceFilePath] nvarchar(300) NULL,
    [Reason] nvarchar(1000) NOT NULL,
    [RejectReason] nvarchar(500) NULL,
    [DecisionStatus] nvarchar(25) NOT NULL,
    CONSTRAINT [PK_RewardDisciplines] PRIMARY KEY ([DecisionId]),
    CONSTRAINT [FK_RewardDisciplines_Employees_ApproverEmployeeId] FOREIGN KEY ([ApproverEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_RewardDisciplines_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [SalaryFormulas] (
    [FormulaId] int NOT NULL IDENTITY,
    [ApprovedByEmployeeId] int NULL,
    [FormulaCode] nvarchar(30) NOT NULL,
    [FormulaName] nvarchar(150) NOT NULL,
    [TargetGroup] nvarchar(30) NOT NULL,
    [ExpressionText] nvarchar(1000) NOT NULL,
    [EffectiveFrom] date NOT NULL,
    [EffectiveTo] date NULL,
    [RejectReason] nvarchar(500) NULL,
    [FormulaStatus] nvarchar(25) NOT NULL,
    CONSTRAINT [PK_SalaryFormulas] PRIMARY KEY ([FormulaId]),
    CONSTRAINT [FK_SalaryFormulas_Employees_ApprovedByEmployeeId] FOREIGN KEY ([ApprovedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [TimesheetPeriods] (
    [TimesheetPeriodId] int NOT NULL IDENTITY,
    [PeriodMonth] int NOT NULL,
    [PeriodYear] int NOT NULL,
    [StandardWorkDays] decimal(4,1) NOT NULL,
    [ClosingStatus] nvarchar(25) NOT NULL,
    [SubmittedByEmployeeId] int NULL,
    [SubmittedAt] datetime2 NULL,
    [IsLocked] bit NOT NULL,
    [LockedByEmployeeId] int NULL,
    [LockedAt] datetime2 NULL,
    CONSTRAINT [PK_TimesheetPeriods] PRIMARY KEY ([TimesheetPeriodId]),
    CONSTRAINT [FK_TimesheetPeriods_Employees_LockedByEmployeeId] FOREIGN KEY ([LockedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [UserAccounts] (
    [AccountId] int NOT NULL IDENTITY,
    [EmployeeId] int NULL,
    [Username] nvarchar(50) NOT NULL,
    [PasswordHash] nvarchar(255) NOT NULL,
    [FailedAttempts] int NOT NULL,
    [AccountStatus] nvarchar(20) NOT NULL,
    [LastLoginAt] datetime2 NULL,
    [ScheduledLockAt] datetime2 NULL,
    CONSTRAINT [PK_UserAccounts] PRIMARY KEY ([AccountId]),
    CONSTRAINT [FK_UserAccounts_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [InsuranceAdjustments] (
    [InsuranceAdjustmentId] int NOT NULL IDENTITY,
    [InsuranceProfileId] int NOT NULL,
    [ApprovedByEmployeeId] int NULL,
    [PeriodMonth] int NOT NULL,
    [PeriodYear] int NOT NULL,
    [ChangeType] nvarchar(25) NOT NULL,
    [InsuranceSalaryBase] decimal(18,2) NOT NULL,
    [EmployerRate] decimal(5,2) NOT NULL,
    [EmployeeRate] decimal(5,2) NOT NULL,
    [IsManual] bit NOT NULL,
    [Note] nvarchar(500) NULL,
    [RejectReason] nvarchar(500) NULL,
    [AdjustmentStatus] nvarchar(25) NOT NULL,
    CONSTRAINT [PK_InsuranceAdjustments] PRIMARY KEY ([InsuranceAdjustmentId]),
    CONSTRAINT [CK_InsuranceAdjustments_Ceiling] CHECK ([InsuranceSalaryBase] <= 50600000),
    CONSTRAINT [FK_InsuranceAdjustments_Employees_ApprovedByEmployeeId] FOREIGN KEY ([ApprovedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_InsuranceAdjustments_InsuranceProfiles_InsuranceProfileId] FOREIGN KEY ([InsuranceProfileId]) REFERENCES [InsuranceProfiles] ([InsuranceProfileId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [PayrollPeriods] (
    [PayrollPeriodId] int NOT NULL IDENTITY,
    [TimesheetPeriodId] int NOT NULL,
    [PeriodMonth] int NOT NULL,
    [PeriodYear] int NOT NULL,
    [TotalGrossAmount] decimal(18,2) NOT NULL,
    [TotalNetAmount] decimal(18,2) NOT NULL,
    [ApprovalLevel] int NOT NULL,
    [PayrollStatus] nvarchar(30) NOT NULL,
    [RejectReason] nvarchar(500) NULL,
    [UnlockReason] nvarchar(500) NULL,
    [UnlockApprovedByHr] bit NOT NULL,
    [UnlockApprovedByBoard] bit NOT NULL,
    [IsBankExported] bit NOT NULL,
    [PayslipsPublishedAt] datetime2 NULL,
    [LockedAt] datetime2 NULL,
    [RowVersion] rowversion NULL,
    CONSTRAINT [PK_PayrollPeriods] PRIMARY KEY ([PayrollPeriodId]),
    CONSTRAINT [CK_PayrollPeriods_ApprovalLevel] CHECK ([ApprovalLevel] BETWEEN 0 AND 3),
    CONSTRAINT [FK_PayrollPeriods_TimesheetPeriods_TimesheetPeriodId] FOREIGN KEY ([TimesheetPeriodId]) REFERENCES [TimesheetPeriods] ([TimesheetPeriodId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [UserRoles] (
    [AccountId] int NOT NULL,
    [RoleId] int NOT NULL,
    CONSTRAINT [PK_UserRoles] PRIMARY KEY ([AccountId], [RoleId]),
    CONSTRAINT [FK_UserRoles_Roles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [Roles] ([RoleId]) ON DELETE CASCADE,
    CONSTRAINT [FK_UserRoles_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId]) ON DELETE CASCADE
);
GO


CREATE TABLE [PayrollDetails] (
    [PayrollDetailId] int NOT NULL IDENTITY,
    [PayrollPeriodId] int NOT NULL,
    [EmployeeId] int NOT NULL,
    [SalaryFormulaId] int NOT NULL,
    [InsuranceAdjustmentId] int NULL,
    [ActualWorkDays] decimal(5,2) NOT NULL,
    [TimeSalary] decimal(18,2) NOT NULL,
    [OvertimePay] decimal(18,2) NOT NULL,
    [NightShiftAllowance] decimal(18,2) NOT NULL,
    [KpiPerformancePay] decimal(18,2) NOT NULL,
    [AllowanceTotal] decimal(18,2) NOT NULL,
    [BonusTotal] decimal(18,2) NOT NULL,
    [AdvanceDeduction] decimal(18,2) NOT NULL,
    [OtherDeduction] decimal(18,2) NOT NULL,
    [GrossSalary] decimal(18,2) NOT NULL,
    [InsuranceDeduction] decimal(18,2) NOT NULL,
    [PersonalIncomeTaxAmount] decimal(18,2) NOT NULL,
    [UnionFee] decimal(18,2) NOT NULL,
    [NetSalary] decimal(18,2) NOT NULL,
    [EncryptedFinancialPayload] nvarchar(600) NULL,
    [IsNegativeFlag] bit NOT NULL,
    [ExplanationNote] nvarchar(500) NULL,
    CONSTRAINT [PK_PayrollDetails] PRIMARY KEY ([PayrollDetailId]),
    CONSTRAINT [FK_PayrollDetails_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_PayrollDetails_InsuranceAdjustments_InsuranceAdjustmentId] FOREIGN KEY ([InsuranceAdjustmentId]) REFERENCES [InsuranceAdjustments] ([InsuranceAdjustmentId]) ON DELETE NO ACTION,
    CONSTRAINT [FK_PayrollDetails_PayrollPeriods_PayrollPeriodId] FOREIGN KEY ([PayrollPeriodId]) REFERENCES [PayrollPeriods] ([PayrollPeriodId]) ON DELETE CASCADE,
    CONSTRAINT [FK_PayrollDetails_SalaryFormulas_SalaryFormulaId] FOREIGN KEY ([SalaryFormulaId]) REFERENCES [SalaryFormulas] ([FormulaId]) ON DELETE NO ACTION
);
GO


CREATE TABLE [TaxCalculationDetails] (
    [TaxCalculationId] int NOT NULL IDENTITY,
    [PayrollDetailId] int NOT NULL,
    [TaxableIncome] decimal(18,2) NOT NULL,
    [ExemptIncome] decimal(18,2) NOT NULL,
    [PersonalDeduction] decimal(18,2) NOT NULL,
    [DependentCount] int NOT NULL,
    [DependentDeduction] decimal(18,2) NOT NULL,
    [InsuranceDeduction] decimal(18,2) NOT NULL,
    [AssessableIncome] decimal(18,2) NOT NULL,
    [TaxMethod] nvarchar(25) NOT NULL,
    [TaxPayable] decimal(18,2) NOT NULL,
    [TaxBracketBreakdownJson] nvarchar(max) NULL,
    CONSTRAINT [PK_TaxCalculationDetails] PRIMARY KEY ([TaxCalculationId]),
    CONSTRAINT [FK_TaxCalculationDetails_PayrollDetails_PayrollDetailId] FOREIGN KEY ([PayrollDetailId]) REFERENCES [PayrollDetails] ([PayrollDetailId]) ON DELETE CASCADE
);
GO


CREATE UNIQUE INDEX [IX_AttendanceRecords_EmployeeId_WorkDate] ON [AttendanceRecords] ([EmployeeId], [WorkDate]);
GO


CREATE INDEX [IX_AttendanceRecords_ShiftId] ON [AttendanceRecords] ([ShiftId]);
GO


CREATE INDEX [IX_AttendanceRecords_TimesheetPeriodId] ON [AttendanceRecords] ([TimesheetPeriodId]);
GO


CREATE INDEX [IX_AuditLogs_AccountId] ON [AuditLogs] ([AccountId]);
GO


CREATE UNIQUE INDEX [IX_Departments_DepartmentCode] ON [Departments] ([DepartmentCode]);
GO


CREATE INDEX [IX_Departments_ManagerEmployeeId] ON [Departments] ([ManagerEmployeeId]);
GO


CREATE INDEX [IX_Departments_ParentDepartmentId] ON [Departments] ([ParentDepartmentId]);
GO


CREATE INDEX [IX_Dependents_EmployeeId] ON [Dependents] ([EmployeeId]);
GO


CREATE UNIQUE INDEX [IX_Dependents_NationalIdNumber] ON [Dependents] ([NationalIdNumber]);
GO


CREATE INDEX [IX_Employees_DepartmentId] ON [Employees] ([DepartmentId]);
GO


CREATE UNIQUE INDEX [IX_Employees_EmployeeCode] ON [Employees] ([EmployeeCode]);
GO


CREATE UNIQUE INDEX [IX_Employees_NationalIdEncrypted] ON [Employees] ([NationalIdEncrypted]);
GO


CREATE INDEX [IX_Employees_PositionId] ON [Employees] ([PositionId]);
GO


CREATE UNIQUE INDEX [IX_Employees_WorkEmail] ON [Employees] ([WorkEmail]);
GO


CREATE INDEX [IX_InsuranceAdjustments_ApprovedByEmployeeId] ON [InsuranceAdjustments] ([ApprovedByEmployeeId]);
GO


CREATE UNIQUE INDEX [IX_InsuranceAdjustments_InsuranceProfileId_PeriodMonth_PeriodYear] ON [InsuranceAdjustments] ([InsuranceProfileId], [PeriodMonth], [PeriodYear]);
GO


CREATE UNIQUE INDEX [IX_InsuranceProfiles_EmployeeId] ON [InsuranceProfiles] ([EmployeeId]);
GO


CREATE UNIQUE INDEX [IX_InsuranceProfiles_SocialInsuranceNumber] ON [InsuranceProfiles] ([SocialInsuranceNumber]);
GO


CREATE INDEX [IX_LaborContracts_ApprovedByEmployeeId] ON [LaborContracts] ([ApprovedByEmployeeId]);
GO


CREATE UNIQUE INDEX [IX_LaborContracts_ContractNumber] ON [LaborContracts] ([ContractNumber]);
GO


CREATE INDEX [IX_LaborContracts_EmployeeId] ON [LaborContracts] ([EmployeeId]);
GO


CREATE INDEX [IX_LaborContracts_ParentContractId] ON [LaborContracts] ([ParentContractId]);
GO


CREATE INDEX [IX_LeaveRequests_ApproverEmployeeId] ON [LeaveRequests] ([ApproverEmployeeId]);
GO


CREATE INDEX [IX_LeaveRequests_EmployeeId] ON [LeaveRequests] ([EmployeeId]);
GO


CREATE INDEX [IX_PayrollDetails_EmployeeId] ON [PayrollDetails] ([EmployeeId]);
GO


CREATE INDEX [IX_PayrollDetails_InsuranceAdjustmentId] ON [PayrollDetails] ([InsuranceAdjustmentId]);
GO


CREATE UNIQUE INDEX [IX_PayrollDetails_PayrollPeriodId_EmployeeId] ON [PayrollDetails] ([PayrollPeriodId], [EmployeeId]);
GO


CREATE INDEX [IX_PayrollDetails_SalaryFormulaId] ON [PayrollDetails] ([SalaryFormulaId]);
GO


CREATE UNIQUE INDEX [IX_PayrollPeriods_PeriodMonth_PeriodYear] ON [PayrollPeriods] ([PeriodMonth], [PeriodYear]);
GO


CREATE UNIQUE INDEX [IX_PayrollPeriods_TimesheetPeriodId] ON [PayrollPeriods] ([TimesheetPeriodId]);
GO


CREATE INDEX [IX_PerformanceReviews_EmployeeId] ON [PerformanceReviews] ([EmployeeId]);
GO


CREATE INDEX [IX_PerformanceReviews_ReviewerEmployeeId] ON [PerformanceReviews] ([ReviewerEmployeeId]);
GO


CREATE UNIQUE INDEX [IX_Permissions_ModuleCode_ActionType] ON [Permissions] ([ModuleCode], [ActionType]);
GO


CREATE INDEX [IX_Positions_DepartmentId] ON [Positions] ([DepartmentId]);
GO


CREATE UNIQUE INDEX [IX_Positions_PositionCode] ON [Positions] ([PositionCode]);
GO


CREATE INDEX [IX_RecruitmentRequests_ApprovedByEmployeeId] ON [RecruitmentRequests] ([ApprovedByEmployeeId]);
GO


CREATE INDEX [IX_RecruitmentRequests_PositionId] ON [RecruitmentRequests] ([PositionId]);
GO


CREATE UNIQUE INDEX [IX_RecruitmentRequests_RequestCode] ON [RecruitmentRequests] ([RequestCode]);
GO


CREATE INDEX [IX_RecruitmentRequests_RequestedByEmployeeId] ON [RecruitmentRequests] ([RequestedByEmployeeId]);
GO


CREATE INDEX [IX_RewardDisciplines_ApproverEmployeeId] ON [RewardDisciplines] ([ApproverEmployeeId]);
GO


CREATE UNIQUE INDEX [IX_RewardDisciplines_DecisionNumber] ON [RewardDisciplines] ([DecisionNumber]);
GO


CREATE INDEX [IX_RewardDisciplines_EmployeeId] ON [RewardDisciplines] ([EmployeeId]);
GO


CREATE INDEX [IX_RolePermissions_PermissionId] ON [RolePermissions] ([PermissionId]);
GO


CREATE UNIQUE INDEX [IX_Roles_RoleName] ON [Roles] ([RoleName]);
GO


CREATE INDEX [IX_SalaryFormulas_ApprovedByEmployeeId] ON [SalaryFormulas] ([ApprovedByEmployeeId]);
GO


CREATE UNIQUE INDEX [IX_SalaryFormulas_FormulaCode] ON [SalaryFormulas] ([FormulaCode]);
GO


CREATE UNIQUE INDEX [IX_Shifts_ShiftCode] ON [Shifts] ([ShiftCode]);
GO


CREATE UNIQUE INDEX [IX_TaxCalculationDetails_PayrollDetailId] ON [TaxCalculationDetails] ([PayrollDetailId]);
GO


CREATE INDEX [IX_TimesheetPeriods_LockedByEmployeeId] ON [TimesheetPeriods] ([LockedByEmployeeId]);
GO


CREATE UNIQUE INDEX [IX_TimesheetPeriods_PeriodMonth_PeriodYear] ON [TimesheetPeriods] ([PeriodMonth], [PeriodYear]);
GO


CREATE UNIQUE INDEX [IX_UserAccounts_EmployeeId] ON [UserAccounts] ([EmployeeId]) WHERE [EmployeeId] IS NOT NULL;
GO


CREATE UNIQUE INDEX [IX_UserAccounts_Username] ON [UserAccounts] ([Username]);
GO


CREATE INDEX [IX_UserRoles_RoleId] ON [UserRoles] ([RoleId]);
GO


ALTER TABLE [AttendanceRecords] ADD CONSTRAINT [FK_AttendanceRecords_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION;
GO


ALTER TABLE [AttendanceRecords] ADD CONSTRAINT [FK_AttendanceRecords_TimesheetPeriods_TimesheetPeriodId] FOREIGN KEY ([TimesheetPeriodId]) REFERENCES [TimesheetPeriods] ([TimesheetPeriodId]) ON DELETE NO ACTION;
GO


ALTER TABLE [AuditLogs] ADD CONSTRAINT [FK_AuditLogs_UserAccounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [UserAccounts] ([AccountId]) ON DELETE NO ACTION;
GO


ALTER TABLE [Departments] ADD CONSTRAINT [FK_Departments_Employees_ManagerEmployeeId] FOREIGN KEY ([ManagerEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION;
GO

-- ============================================================================
-- PHẦN 2: TRIGGER BẢO VỆ TÍNH BẤT BIẾN NHẬT KÝ KIỂM TOÁN
-- ============================================================================
CREATE TRIGGER [dbo].[TR_AuditLogs_AppendOnly]
ON [dbo].[AuditLogs]
INSTEAD OF UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    RAISERROR(N'Bảng AuditLogs chỉ cho phép ghi thêm (Append-only), không được phép sửa hoặc xóa.', 16, 1);
    ROLLBACK TRANSACTION;
END
GO

-- ============================================================================
-- PHẦN 3: DỮ LIỆU KHỞI TẠO MẪU (VIETNAMESE UNICODE UTF-8 SEED DATA)
-- ============================================================================

-- Seed bảng Permissions (72 bản ghi)
SET IDENTITY_INSERT [dbo].[Permissions] ON;
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (1, N'SYSTEM', N'View', N'Xem - Quản trị hệ thống & Bảo mật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (2, N'SYSTEM', N'Create', N'Thêm - Quản trị hệ thống & Bảo mật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (3, N'SYSTEM', N'Edit', N'Sửa - Quản trị hệ thống & Bảo mật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (4, N'SYSTEM', N'Delete', N'Xóa - Quản trị hệ thống & Bảo mật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (5, N'SYSTEM', N'Approve', N'Duyệt - Quản trị hệ thống & Bảo mật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (6, N'SYSTEM', N'Export', N'Xuất báo cáo - Quản trị hệ thống & Bảo mật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (7, N'PROFILE', N'View', N'Xem - Cơ cấu tổ chức, Hồ sơ & Hợp đồng');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (8, N'PROFILE', N'Create', N'Thêm - Cơ cấu tổ chức, Hồ sơ & Hợp đồng');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (9, N'PROFILE', N'Edit', N'Sửa - Cơ cấu tổ chức, Hồ sơ & Hợp đồng');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (10, N'PROFILE', N'Delete', N'Xóa - Cơ cấu tổ chức, Hồ sơ & Hợp đồng');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (11, N'PROFILE', N'Approve', N'Duyệt - Cơ cấu tổ chức, Hồ sơ & Hợp đồng');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (12, N'PROFILE', N'Export', N'Xuất báo cáo - Cơ cấu tổ chức, Hồ sơ & Hợp đồng');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (13, N'RECRUITMENT', N'View', N'Xem - Quản lý Tuyển dụng & Tiếp nhận');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (14, N'RECRUITMENT', N'Create', N'Thêm - Quản lý Tuyển dụng & Tiếp nhận');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (15, N'RECRUITMENT', N'Edit', N'Sửa - Quản lý Tuyển dụng & Tiếp nhận');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (16, N'RECRUITMENT', N'Delete', N'Xóa - Quản lý Tuyển dụng & Tiếp nhận');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (17, N'RECRUITMENT', N'Approve', N'Duyệt - Quản lý Tuyển dụng & Tiếp nhận');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (18, N'RECRUITMENT', N'Export', N'Xuất báo cáo - Quản lý Tuyển dụng & Tiếp nhận');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (19, N'ATTENDANCE', N'View', N'Xem - Quản lý Ca làm việc & Chấm công');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (20, N'ATTENDANCE', N'Create', N'Thêm - Quản lý Ca làm việc & Chấm công');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (21, N'ATTENDANCE', N'Edit', N'Sửa - Quản lý Ca làm việc & Chấm công');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (22, N'ATTENDANCE', N'Delete', N'Xóa - Quản lý Ca làm việc & Chấm công');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (23, N'ATTENDANCE', N'Approve', N'Duyệt - Quản lý Ca làm việc & Chấm công');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (24, N'ATTENDANCE', N'Export', N'Xuất báo cáo - Quản lý Ca làm việc & Chấm công');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (25, N'PAYROLL', N'View', N'Xem - Quản lý Tiền lương & Thuế TNCN');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (26, N'PAYROLL', N'Create', N'Thêm - Quản lý Tiền lương & Thuế TNCN');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (27, N'PAYROLL', N'Edit', N'Sửa - Quản lý Tiền lương & Thuế TNCN');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (28, N'PAYROLL', N'Delete', N'Xóa - Quản lý Tiền lương & Thuế TNCN');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (29, N'PAYROLL', N'Approve', N'Duyệt - Quản lý Tiền lương & Thuế TNCN');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (30, N'PAYROLL', N'Export', N'Xuất báo cáo - Quản lý Tiền lương & Thuế TNCN');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (31, N'INSURANCE', N'View', N'Xem - Quản lý Bảo hiểm xã hội');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (32, N'INSURANCE', N'Create', N'Thêm - Quản lý Bảo hiểm xã hội');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (33, N'INSURANCE', N'Edit', N'Sửa - Quản lý Bảo hiểm xã hội');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (34, N'INSURANCE', N'Delete', N'Xóa - Quản lý Bảo hiểm xã hội');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (35, N'INSURANCE', N'Approve', N'Duyệt - Quản lý Bảo hiểm xã hội');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (36, N'INSURANCE', N'Export', N'Xuất báo cáo - Quản lý Bảo hiểm xã hội');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (37, N'PERFORMANCE', N'View', N'Xem - Đánh giá Hiệu suất KPI/OKR');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (38, N'PERFORMANCE', N'Create', N'Thêm - Đánh giá Hiệu suất KPI/OKR');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (39, N'PERFORMANCE', N'Edit', N'Sửa - Đánh giá Hiệu suất KPI/OKR');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (40, N'PERFORMANCE', N'Delete', N'Xóa - Đánh giá Hiệu suất KPI/OKR');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (41, N'PERFORMANCE', N'Approve', N'Duyệt - Đánh giá Hiệu suất KPI/OKR');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (42, N'PERFORMANCE', N'Export', N'Xuất báo cáo - Đánh giá Hiệu suất KPI/OKR');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (43, N'TRAINING', N'View', N'Xem - Quản lý Đào tạo & Chứng chỉ');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (44, N'TRAINING', N'Create', N'Thêm - Quản lý Đào tạo & Chứng chỉ');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (45, N'TRAINING', N'Edit', N'Sửa - Quản lý Đào tạo & Chứng chỉ');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (46, N'TRAINING', N'Delete', N'Xóa - Quản lý Đào tạo & Chứng chỉ');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (47, N'TRAINING', N'Approve', N'Duyệt - Quản lý Đào tạo & Chứng chỉ');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (48, N'TRAINING', N'Export', N'Xuất báo cáo - Quản lý Đào tạo & Chứng chỉ');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (49, N'ESS', N'View', N'Xem - Cổng Tự phục vụ (ESS)');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (50, N'ESS', N'Create', N'Thêm - Cổng Tự phục vụ (ESS)');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (51, N'ESS', N'Edit', N'Sửa - Cổng Tự phục vụ (ESS)');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (52, N'ESS', N'Delete', N'Xóa - Cổng Tự phục vụ (ESS)');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (53, N'ESS', N'Approve', N'Duyệt - Cổng Tự phục vụ (ESS)');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (54, N'ESS', N'Export', N'Xuất báo cáo - Cổng Tự phục vụ (ESS)');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (55, N'STATISTICS', N'View', N'Xem - Thống kê Nhân sự');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (56, N'STATISTICS', N'Create', N'Thêm - Thống kê Nhân sự');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (57, N'STATISTICS', N'Edit', N'Sửa - Thống kê Nhân sự');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (58, N'STATISTICS', N'Delete', N'Xóa - Thống kê Nhân sự');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (59, N'STATISTICS', N'Approve', N'Duyệt - Thống kê Nhân sự');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (60, N'STATISTICS', N'Export', N'Xuất báo cáo - Thống kê Nhân sự');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (61, N'REPORTS', N'View', N'Xem - Xuất Báo cáo Quản trị & Pháp lý');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (62, N'REPORTS', N'Create', N'Thêm - Xuất Báo cáo Quản trị & Pháp lý');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (63, N'REPORTS', N'Edit', N'Sửa - Xuất Báo cáo Quản trị & Pháp lý');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (64, N'REPORTS', N'Delete', N'Xóa - Xuất Báo cáo Quản trị & Pháp lý');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (65, N'REPORTS', N'Approve', N'Duyệt - Xuất Báo cáo Quản trị & Pháp lý');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (66, N'REPORTS', N'Export', N'Xuất báo cáo - Xuất Báo cáo Quản trị & Pháp lý');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (67, N'HELP', N'View', N'Xem - Trợ giúp & Hỗ trợ kỹ thuật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (68, N'HELP', N'Create', N'Thêm - Trợ giúp & Hỗ trợ kỹ thuật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (69, N'HELP', N'Edit', N'Sửa - Trợ giúp & Hỗ trợ kỹ thuật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (70, N'HELP', N'Delete', N'Xóa - Trợ giúp & Hỗ trợ kỹ thuật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (71, N'HELP', N'Approve', N'Duyệt - Trợ giúp & Hỗ trợ kỹ thuật');
INSERT INTO [dbo].[Permissions] ([PermissionId], [ModuleCode], [ActionType], [Description]) VALUES (72, N'HELP', N'Export', N'Xuất báo cáo - Trợ giúp & Hỗ trợ kỹ thuật');
SET IDENTITY_INSERT [dbo].[Permissions] OFF;
GO

-- Seed bảng Roles (8 bản ghi)
SET IDENTITY_INSERT [dbo].[Roles] ON;
INSERT INTO [dbo].[Roles] ([RoleId], [RoleName], [DataScope], [Description]) VALUES (1, N'Nhân viên', N'Self', N'Vai trò cơ sở tự phục vụ cá nhân (ESS), chấm công, gửi đơn từ và tra cứu phiếu lương.');
INSERT INTO [dbo].[Roles] ([RoleId], [RoleName], [DataScope], [Description]) VALUES (2, N'Quản lý cấp trung & Trưởng bộ phận', N'Department', N'Đề xuất tuyển dụng, đề xuất khen thưởng/kỷ luật, phân ca, duyệt đơn cấp 1 và đánh giá hiệu suất bộ phận.');
INSERT INTO [dbo].[Roles] ([RoleId], [RoleName], [DataScope], [Description]) VALUES (3, N'Chuyên viên Nhân sự & Tuyển dụng', N'Company', N'Quản trị cơ cấu tổ chức, hồ sơ, hợp đồng, tuyển dụng, tiếp nhận và đào tạo.');
INSERT INTO [dbo].[Roles] ([RoleId], [RoleName], [DataScope], [Description]) VALUES (4, N'Chuyên viên Tiền lương & Phúc lợi', N'Company', N'Quản lý chấm công, công thức lương, tính lương, thuế TNCN và biến động BHXH.');
INSERT INTO [dbo].[Roles] ([RoleId], [RoleName], [DataScope], [Description]) VALUES (5, N'Giám đốc Nhân sự', N'Company', N'Điều hành toàn diện nhân sự, phê duyệt phân quyền, hợp đồng, thư mời nhận việc, quyết định, bảng công và bảng lương.');
INSERT INTO [dbo].[Roles] ([RoleId], [RoleName], [DataScope], [Description]) VALUES (6, N'Kế toán Tiền lương & Kế toán Trưởng', N'Company', N'Đối soát bảng lương, duyệt lương cấp 1, đối soát thuế/BHXH và kết xuất lệnh chi ngân hàng.');
INSERT INTO [dbo].[Roles] ([RoleId], [RoleName], [DataScope], [Description]) VALUES (7, N'Ban Giám đốc & Lãnh đạo cấp cao', N'Company', N'Phê duyệt định biên, vượt định biên, quyết định cấp cao, phê duyệt khóa sổ lương cấp 3 và xem thống kê.');
INSERT INTO [dbo].[Roles] ([RoleId], [RoleName], [DataScope], [Description]) VALUES (8, N'Quản trị viên Hệ thống', N'Company', N'Quản trị tài khoản, phân quyền hệ thống, nhật ký truy vết, sao lưu - phục hồi và hỗ trợ kỹ thuật.');
SET IDENTITY_INSERT [dbo].[Roles] OFF;
GO

-- Seed bảng RolePermissions (167 bản ghi)
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 1);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 1);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 2);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 2);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 3);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 3);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 4);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 5);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 5);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 6);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 7);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 7);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 7);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 7);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 7);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 7);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 8);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 8);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 8);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 8);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 9);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 9);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 9);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 10);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 10);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 11);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 11);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 11);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 12);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 13);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 13);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 13);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 13);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 14);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 14);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 14);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 15);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 15);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 15);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 16);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 16);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 17);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 17);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 17);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 18);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 18);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 19);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 19);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 19);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 19);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 20);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 20);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 20);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 20);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 21);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 21);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 21);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 22);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 22);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 23);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 23);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 23);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 24);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 24);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 25);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 25);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 25);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 25);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 26);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 26);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 27);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 27);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 27);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 28);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 29);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 29);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 29);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 30);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 30);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 30);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 30);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 31);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 31);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 31);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 31);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 32);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 32);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 32);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 33);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 33);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 33);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 34);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 35);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 35);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 36);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 36);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 36);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 37);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 37);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 37);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 38);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 38);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 38);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 39);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 39);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 40);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 41);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 41);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 42);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 43);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 43);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 43);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 44);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 44);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 44);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 45);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 45);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 46);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 46);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 47);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 47);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 48);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 48);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 49);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 50);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 51);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 54);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (2, 55);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 55);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 55);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 55);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 56);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 57);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 58);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 59);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 60);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 61);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 61);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 61);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 61);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 61);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 62);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 63);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 64);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 65);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 66);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (4, 66);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 66);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (6, 66);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (7, 66);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 67);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 67);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 67);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 67);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (1, 68);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 68);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 68);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 68);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (3, 69);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 69);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 69);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 70);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 70);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 71);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 71);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (5, 72);
INSERT INTO [dbo].[RolePermissions] ([RoleId], [PermissionId]) VALUES (8, 72);
GO

-- Seed bảng Shifts (4 bản ghi)
SET IDENTITY_INSERT [dbo].[Shifts] ON;
INSERT INTO [dbo].[Shifts] ([ShiftId], [ShiftCode], [ShiftName], [ShiftModel], [StartTime], [EndTime], [BreakStartTime], [BreakEndTime], [StandardHours], [IsNightShift], [NightAllowanceMultiplier], [IsActive]) VALUES (1, N'CA-HC', N'Ca Hành chính (08:00 - 17:00)', N'Administrative', '08:00:00', '17:00:00', '12:00:00', '13:00:00', 8.00, 0, 1.30, 1);
INSERT INTO [dbo].[Shifts] ([ShiftId], [ShiftCode], [ShiftName], [ShiftModel], [StartTime], [EndTime], [BreakStartTime], [BreakEndTime], [StandardHours], [IsNightShift], [NightAllowanceMultiplier], [IsActive]) VALUES (2, N'CA-XOAY1', N'Ca Xoay Sáng (06:00 - 14:00)', N'Rotating', '06:00:00', '14:00:00', '10:00:00', '10:30:00', 8.00, 0, 1.30, 1);
INSERT INTO [dbo].[Shifts] ([ShiftId], [ShiftCode], [ShiftName], [ShiftModel], [StartTime], [EndTime], [BreakStartTime], [BreakEndTime], [StandardHours], [IsNightShift], [NightAllowanceMultiplier], [IsActive]) VALUES (3, N'CA-GAY', N'Ca Gãy Hỗ trợ Khách hàng (08:00-11:30 & 15:30-20:00)', N'Split', '08:00:00', '20:00:00', '11:30:00', '15:30:00', 8.00, 0, 1.30, 1);
INSERT INTO [dbo].[Shifts] ([ShiftId], [ShiftCode], [ShiftName], [ShiftModel], [StartTime], [EndTime], [BreakStartTime], [BreakEndTime], [StandardHours], [IsNightShift], [NightAllowanceMultiplier], [IsActive]) VALUES (4, N'CA-DEM', N'Ca Đêm Vận hành Hệ thống (22:00 - 06:00)', N'Night', '22:00:00', '06:00:00', '02:00:00', '02:45:00', 8.00, 1, 1.30, 1);
SET IDENTITY_INSERT [dbo].[Shifts] OFF;
GO

-- Seed bảng Departments (6 bản ghi)
SET IDENTITY_INSERT [dbo].[Departments] ON;
INSERT INTO [dbo].[Departments] ([DepartmentId], [ParentDepartmentId], [ManagerEmployeeId], [DepartmentCode], [DepartmentName], [UnitType], [CostCenterCode], [RegionZone], [OfficeLatitude], [OfficeLongitude], [AllowedRadiusMeters], [AllowedWifiIpPrefix], [HierarchyLevel], [EffectiveDate], [DepartmentStatus]) VALUES (1, NULL, NULL, N'CTY-TL', N'Công ty Cổ phần Công nghệ Thăng Long', N'Company', N'CC-CORP', N'Vùng I', 20.9756, 105.8189, 350, N'192.168.', 1, '2020-01-01', N'Active');
INSERT INTO [dbo].[Departments] ([DepartmentId], [ParentDepartmentId], [ManagerEmployeeId], [DepartmentCode], [DepartmentName], [UnitType], [CostCenterCode], [RegionZone], [OfficeLatitude], [OfficeLongitude], [AllowedRadiusMeters], [AllowedWifiIpPrefix], [HierarchyLevel], [EffectiveDate], [DepartmentStatus]) VALUES (2, 1, NULL, N'KHOI-CN', N'Khối Công nghệ & Sản phẩm', N'Division', N'CC-TECH', N'Vùng I', 20.9756, 105.8189, 350, N'192.168.', 2, '2020-01-01', N'Active');
INSERT INTO [dbo].[Departments] ([DepartmentId], [ParentDepartmentId], [ManagerEmployeeId], [DepartmentCode], [DepartmentName], [UnitType], [CostCenterCode], [RegionZone], [OfficeLatitude], [OfficeLongitude], [AllowedRadiusMeters], [AllowedWifiIpPrefix], [HierarchyLevel], [EffectiveDate], [DepartmentStatus]) VALUES (3, 1, NULL, N'KHOI-VH', N'Khối Vận hành & Tài chính', N'Division', N'CC-OPS', N'Vùng I', 20.9756, 105.8189, 350, N'192.168.', 2, '2020-01-01', N'Active');
INSERT INTO [dbo].[Departments] ([DepartmentId], [ParentDepartmentId], [ManagerEmployeeId], [DepartmentCode], [DepartmentName], [UnitType], [CostCenterCode], [RegionZone], [OfficeLatitude], [OfficeLongitude], [AllowedRadiusMeters], [AllowedWifiIpPrefix], [HierarchyLevel], [EffectiveDate], [DepartmentStatus]) VALUES (4, 2, NULL, N'PB-KTPM', N'Phòng Kỹ thuật Phần mềm', N'Department', N'CC-TECH-SW', N'Vùng I', 20.9756, 105.8189, 350, N'192.168.', 3, '2021-01-01', N'Active');
INSERT INTO [dbo].[Departments] ([DepartmentId], [ParentDepartmentId], [ManagerEmployeeId], [DepartmentCode], [DepartmentName], [UnitType], [CostCenterCode], [RegionZone], [OfficeLatitude], [OfficeLongitude], [AllowedRadiusMeters], [AllowedWifiIpPrefix], [HierarchyLevel], [EffectiveDate], [DepartmentStatus]) VALUES (5, 3, NULL, N'PB-HCNS', N'Phòng Hành chính - Nhân sự', N'Department', N'CC-HR-ADM', N'Vùng I', 20.9756, 105.8189, 350, N'192.168.', 3, '2021-01-01', N'Active');
INSERT INTO [dbo].[Departments] ([DepartmentId], [ParentDepartmentId], [ManagerEmployeeId], [DepartmentCode], [DepartmentName], [UnitType], [CostCenterCode], [RegionZone], [OfficeLatitude], [OfficeLongitude], [AllowedRadiusMeters], [AllowedWifiIpPrefix], [HierarchyLevel], [EffectiveDate], [DepartmentStatus]) VALUES (6, 3, NULL, N'PB-TCKT', N'Phòng Tài chính - Kế toán', N'Department', N'CC-FIN-ACC', N'Vùng I', 20.9756, 105.8189, 350, N'192.168.', 3, '2021-01-01', N'Active');
SET IDENTITY_INSERT [dbo].[Departments] OFF;
GO

-- Seed bảng Positions (8 bản ghi)
SET IDENTITY_INSERT [dbo].[Positions] ON;
INSERT INTO [dbo].[Positions] ([PositionId], [DepartmentId], [PositionCode], [PositionTitle], [HeadcountLimit], [DefaultSalaryGrade], [MinSalary], [MaxSalary], [SalaryRange], [EducationLevel]) VALUES (1, 1, N'CD-CEO', N'Tổng Giám đốc', 1, N'Ngạch A', 45000000.00, 80000000.00, N'45.000.000 - 80.000.000 VND', N'Manager');
INSERT INTO [dbo].[Positions] ([PositionId], [DepartmentId], [PositionCode], [PositionTitle], [HeadcountLimit], [DefaultSalaryGrade], [MinSalary], [MaxSalary], [SalaryRange], [EducationLevel]) VALUES (2, 5, N'CD-GDNS', N'Giám đốc Nhân sự', 1, N'Ngạch B', 30000000.00, 50000000.00, N'30.000.000 - 50.000.000 VND', N'Manager');
INSERT INTO [dbo].[Positions] ([PositionId], [DepartmentId], [PositionCode], [PositionTitle], [HeadcountLimit], [DefaultSalaryGrade], [MinSalary], [MaxSalary], [SalaryRange], [EducationLevel]) VALUES (3, 6, N'CD-KTT', N'Kế toán trưởng', 1, N'Ngạch B', 28000000.00, 45000000.00, N'28.000.000 - 45.000.000 VND', N'Manager');
INSERT INTO [dbo].[Positions] ([PositionId], [DepartmentId], [PositionCode], [PositionTitle], [HeadcountLimit], [DefaultSalaryGrade], [MinSalary], [MaxSalary], [SalaryRange], [EducationLevel]) VALUES (4, 5, N'CD-CVNS', N'Chuyên viên NS & Tuyển dụng', 3, N'Ngạch D', 12000000.00, 22000000.00, N'12.000.000 - 22.000.000 VND', N'CollegeOrAbove');
INSERT INTO [dbo].[Positions] ([PositionId], [DepartmentId], [PositionCode], [PositionTitle], [HeadcountLimit], [DefaultSalaryGrade], [MinSalary], [MaxSalary], [SalaryRange], [EducationLevel]) VALUES (5, 5, N'CD-CVCB', N'Chuyên viên Tiền lương & Phúc lợi', 2, N'Ngạch C', 14000000.00, 25000000.00, N'14.000.000 - 25.000.000 VND', N'CollegeOrAbove');
INSERT INTO [dbo].[Positions] ([PositionId], [DepartmentId], [PositionCode], [PositionTitle], [HeadcountLimit], [DefaultSalaryGrade], [MinSalary], [MaxSalary], [SalaryRange], [EducationLevel]) VALUES (6, 4, N'CD-TPKT', N'Trưởng phòng Kỹ thuật Phần mềm', 1, N'Ngạch B', 32000000.00, 55000000.00, N'32.000.000 - 55.000.000 VND', N'Manager');
INSERT INTO [dbo].[Positions] ([PositionId], [DepartmentId], [PositionCode], [PositionTitle], [HeadcountLimit], [DefaultSalaryGrade], [MinSalary], [MaxSalary], [SalaryRange], [EducationLevel]) VALUES (7, 4, N'CD-DEV', N'Kỹ sư Phát triển Phần mềm', 4, N'Ngạch C', 15000000.00, 35000000.00, N'15.000.000 - 35.000.000 VND', N'CollegeOrAbove');
INSERT INTO [dbo].[Positions] ([PositionId], [DepartmentId], [PositionCode], [PositionTitle], [HeadcountLimit], [DefaultSalaryGrade], [MinSalary], [MaxSalary], [SalaryRange], [EducationLevel]) VALUES (8, 4, N'CD-QA', N'Chuyên viên Kiểm thử Phần mềm (QA)', 2, N'Ngạch D', 12000000.00, 24000000.00, N'12.000.000 - 24.000.000 VND', N'CollegeOrAbove');
SET IDENTITY_INSERT [dbo].[Positions] OFF;
GO

-- Seed bảng Employees (10 bản ghi)
SET IDENTITY_INSERT [dbo].[Employees] ON;
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (1, 1, 1, N'NV-2021-0001', N'Nguyễn Quốc Hùng', '1982-04-15', N'Male', N'AES256:GUYtYNhhJ9Dx0Gj5pvVUt0+oolY8TPpqMOWnAZayGEo=', '2021-05-10', N'Cục CS QLHC về TTXH', N'0901100001', N'hung.nq@thanglongtech.vn', N'KĐT Ciputra, Tây Hồ, Hà Nội', N'Married', N'Thạc sĩ', N'Quản trị Kinh doanh (MBA)', N'Ngạch A', 2, N'8123456701', 0, N'AES256:6FT+oWM/aYzDV1nz8fXP70Ae/IDnwe5RrZpJDBbbBbA=', N'Techcombank', NULL, NULL, 1, 0.00, 0.00, NULL, '2021-01-10', NULL, N'Active');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (2, 5, 2, N'NV-2021-0002', N'Phạm Thị Mai Hương', '1987-08-22', N'Female', N'AES256:M/lBVNh4accVhcyIVcKWkHf3d69LWBT1tD9X9pYHQz0=', '2021-06-12', N'Cục CS QLHC về TTXH', N'0901100002', N'huong.ptm@thanglongtech.vn', N'Cầu Giấy, Hà Nội', N'Married', N'Thạc sĩ', N'Quản trị Nguồn nhân lực', N'Ngạch B', 3, N'8123456702', 0, N'AES256:vvhrjBPz0aNE64JU6/aDIe+SHscJHEQfXuToTqzEe7U=', N'Vietcombank', NULL, NULL, 1, 0.00, 0.00, NULL, '2021-03-01', NULL, N'Active');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (3, 6, 3, N'NV-2022-0003', N'Vũ Minh Tuấn', '1986-11-05', N'Male', N'AES256:BaAbZbUdZja9HUxUD09+AhT9ZapyOiNExKCJ8usXTGQ=', '2022-01-18', N'Cục CS QLHC về TTXH', N'0901100003', N'tuan.vm@thanglongtech.vn', N'Thanh Xuân, Hà Nội', N'Married', N'Đại học', N'Kế toán - Kiểm toán', N'Ngạch B', 2, N'8123456703', 0, N'AES256:ii84IKe9iJive+4VhwohyE1WnPOIa3/nWchlvJPBSNY=', N'BIDV', NULL, NULL, 1, 0.00, 0.00, NULL, '2022-02-15', NULL, N'Active');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (4, 5, 4, N'NV-2023-0004', N'Hoàng Lan Anh', '1996-03-14', N'Female', N'AES256:Tzz1So+xGVIxddPH/j6Ub14LEE2HEkUFB9L9nqUqUmY=', '2022-04-20', N'Cục CS QLHC về TTXH', N'0901100004', N'anh.hl@thanglongtech.vn', N'Đống Đa, Hà Nội', N'Single', N'Đại học', N'Quản trị Nhân lực', N'Ngạch D', 2, N'8123456704', 0, N'AES256:DmWhz6TLQZM0eRyUknUrfYoVD9JiPMXL1H+j/mHM6eA=', N'Vietcombank', NULL, NULL, 1, 0.00, 0.00, NULL, '2023-04-01', NULL, N'Active');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (5, 5, 5, N'NV-2023-0005', N'Ngô Bích Ngọc', '1995-07-19', N'Female', N'AES256:44O5gzMLUmUGTCY6uasEdLm2F715aqWK6kfU1NHwc0w=', '2022-08-15', N'Cục CS QLHC về TTXH', N'0901100005', N'ngoc.nb@thanglongtech.vn', N'Hai Bà Trưng, Hà Nội', N'Married', N'Đại học', N'Kinh tế Lao động', N'Ngạch C', 1, N'8123456705', 0, N'AES256:clxorplDKQeCO/4CrDFTxYuQUrIPGnoktqF4Fq1xvjI=', N'MB Bank', NULL, NULL, 1, 0.00, 0.00, NULL, '2023-05-02', NULL, N'Active');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (6, 4, 6, N'NV-2022-0006', N'Trần Quốc Bảo', '1990-09-10', N'Male', N'AES256:GghSxVdL3CmlFsAZ3siwEOhAvU6i80WZpYGKwTa/tCU=', '2021-11-02', N'Cục CS QLHC về TTXH', N'0901100006', N'bao.tq@thanglongtech.vn', N'Nam Từ Liêm, Hà Nội', N'Married', N'Thạc sĩ', N'Kỹ thuật Phần mềm', N'Ngạch B', 3, N'8123456706', 0, N'AES256:D17VuaYhUAQ1II8++mzJt2VwvtbYdyYGS8BjgwDyU58=', N'Techcombank', NULL, NULL, 1, 0.00, 0.00, NULL, '2022-06-01', NULL, N'Active');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (7, 4, 7, N'NV-2023-0007', N'Lê Hoàng Nam', '1997-02-25', N'Male', N'AES256:JHBCvp0vdWzOmVqGuj68WgYWbuNSgKOGhLthheYHFAs=', '2022-03-05', N'Cục CS QLHC về TTXH', N'0901100007', N'nam.lh@thanglongtech.vn', N'Hoàng Mai, Hà Nội', N'Married', N'Đại học', N'Công nghệ Thông tin', N'Ngạch C', 3, N'8123456707', 0, N'AES256:6XzPDBuxgKC+s1bjUmrZy1w6sZQsl9zVBAXOZhzVyYs=', N'TPBank', NULL, NULL, 1, 2.00, 1.00, NULL, '2023-01-02', NULL, N'Active');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (8, 4, 8, N'NV-2025-0008', N'Bùi Quang Huy', '1999-12-03', N'Male', N'AES256:o4WZsbRsZFZN9I/dUNeJAcGkxsSP9/Rp9r6wcFQOy6U=', '2023-01-10', N'Cục CS QLHC về TTXH', N'0901100008', N'huy.bq@thanglongtech.vn', N'Hà Đông, Hà Nội', N'Single', N'Đại học', N'Hệ thống Thông tin', N'Ngạch D', 2, N'8123456708', 0, N'AES256:JJn0Ry9uS4h/M9JIIngxlvWnDoksg1ZljDYc6yEtUCU=', N'VPBank', NULL, NULL, 1, 0.00, 0.00, NULL, '2025-01-05', NULL, N'Active');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (9, 4, 7, N'NV-2024-0009', N'Đặng Thu Thảo', '1996-06-18', N'Female', N'AES256:lDCddL65lBXqJ4toiOUIZpfPkMKPJe21nrcQfvzBKLs=', '2022-09-09', N'Cục CS QLHC về TTXH', N'0901100009', N'thao.dt@thanglongtech.vn', N'Long Biên, Hà Nội', N'Married', N'Đại học', N'Khoa học Máy tính', N'Ngạch C', 1, N'8123456709', 0, N'AES256:ic5tnuUJRsdhr8+kY1StwmqF03eb0xHk4hReGXrJeVE=', N'VietinBank', NULL, NULL, 1, 0.00, 0.00, NULL, '2024-03-01', NULL, N'OnLeave');
INSERT INTO [dbo].[Employees] ([EmployeeId], [DepartmentId], [PositionId], [EmployeeCode], [FullName], [DateOfBirth], [Gender], [NationalIdEncrypted], [NationalIdIssueDate], [NationalIdIssuePlace], [PhoneNumber], [WorkEmail], [Address], [MaritalStatus], [EducationDegree], [MajorName], [SalaryGradeCode], [SalaryStepNumber], [TaxCode], [IsNonResident], [BankAccountEncrypted], [BankName], [AvatarPath], [DocumentPath], [DataProcessingConsent], [CarryOverLeaveDays], [CompensatoryLeaveDays], [PendingProfileJson], [HireDate], [ResignationDate], [WorkStatus]) VALUES (10, 4, 7, N'NV-2026-0010', N'Phan Gia Khánh', '2001-05-20', N'Male', N'AES256:nXiFrFFP/ZdYGUnpOMV26F6UrSjsCv4R0gAIgz+TVfU=', '2024-02-14', N'Cục CS QLHC về TTXH', N'0901100010', N'khanh.pg@thanglongtech.vn', N'Bắc Từ Liêm, Hà Nội', N'Single', N'Đại học', N'Kỹ thuật Phần mềm', N'Ngạch D', 1, N'8123456710', 0, N'AES256:WIgCWvuPeqvpnw9Tr5lLUEg28TWcQ+jhbU3csfOyYMM=', N'ACB', NULL, NULL, 1, 0.00, 0.00, NULL, '2026-11-01', NULL, N'Probation');
SET IDENTITY_INSERT [dbo].[Employees] OFF;
GO

-- Seed bảng Dependents (4 bản ghi)
SET IDENTITY_INSERT [dbo].[Dependents] ON;
INSERT INTO [dbo].[Dependents] ([DependentId], [EmployeeId], [FullName], [DateOfBirth], [NationalIdNumber], [Relationship], [EffectiveFrom], [EffectiveTo], [DocumentPath], [ApprovalStatus], [RejectReason], [IsApproved]) VALUES (1, 1, N'Nguyễn Gia Minh', '2014-05-12', N'001214001122', N'Con', '2022-01-01', NULL, NULL, N'Approved', NULL, 1);
INSERT INTO [dbo].[Dependents] ([DependentId], [EmployeeId], [FullName], [DateOfBirth], [NationalIdNumber], [Relationship], [EffectiveFrom], [EffectiveTo], [DocumentPath], [ApprovalStatus], [RejectReason], [IsApproved]) VALUES (2, 6, N'Trần Bảo Châu', '2018-09-20', N'001318002233', N'Con', '2023-01-01', NULL, NULL, N'Approved', NULL, 1);
INSERT INTO [dbo].[Dependents] ([DependentId], [EmployeeId], [FullName], [DateOfBirth], [NationalIdNumber], [Relationship], [EffectiveFrom], [EffectiveTo], [DocumentPath], [ApprovalStatus], [RejectReason], [IsApproved]) VALUES (3, 7, N'Lê Minh Khang', '2021-03-08', N'001221003344', N'Con', '2024-01-01', NULL, NULL, N'Approved', NULL, 1);
INSERT INTO [dbo].[Dependents] ([DependentId], [EmployeeId], [FullName], [DateOfBirth], [NationalIdNumber], [Relationship], [EffectiveFrom], [EffectiveTo], [DocumentPath], [ApprovalStatus], [RejectReason], [IsApproved]) VALUES (4, 7, N'Nguyễn Thị Lụa', '1960-10-02', N'001160004455', N'Mẹ đẻ', '2025-01-01', NULL, NULL, N'Approved', NULL, 1);
SET IDENTITY_INSERT [dbo].[Dependents] OFF;
GO

-- Seed bảng LaborContracts (11 bản ghi)
SET IDENTITY_INSERT [dbo].[LaborContracts] ON;
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (1, 1, NULL, 2, N'HD-2021-001', N'Indefinite', '2021-01-10', NULL, 60000000.00, NULL, 50600000.00, 5000000.00, NULL, NULL, NULL, 0, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (2, 2, NULL, 2, N'HD-2021-002', N'Indefinite', '2021-03-01', NULL, 38000000.00, NULL, 38000000.00, 3000000.00, NULL, NULL, NULL, 0, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (3, 3, NULL, 2, N'HD-2022-003', N'Indefinite', '2022-02-15', NULL, 34000000.00, NULL, 34000000.00, 2500000.00, NULL, NULL, NULL, 0, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (4, 4, NULL, 2, N'HD-2023-004', N'FixedTerm', '2023-06-01', '2027-05-31', 16000000.00, NULL, 16000000.00, 1500000.00, NULL, NULL, NULL, 0, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (5, 5, NULL, 2, N'HD-2023-005', N'FixedTerm', '2023-07-01', '2027-06-30', 18000000.00, NULL, 18000000.00, 1500000.00, NULL, NULL, NULL, 0, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (6, 6, NULL, 2, N'HD-2022-006', N'Indefinite', '2022-08-01', NULL, 40000000.00, NULL, 40000000.00, 3500000.00, NULL, NULL, NULL, 0, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (7, 7, NULL, 2, N'HD-2023-007A', N'FixedTerm', '2023-01-02', '2025-01-01', 22000000.00, NULL, 22000000.00, 1500000.00, NULL, NULL, NULL, 0, NULL, N'Expired');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (8, 7, NULL, 2, N'HD-2025-007B', N'FixedTerm', '2025-01-02', '2027-01-01', 26000000.00, NULL, 26000000.00, 2000000.00, NULL, NULL, NULL, 0, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (9, 8, NULL, 2, N'HD-2025-008', N'FixedTerm', '2025-01-05', '2027-01-04', 15500000.00, NULL, 15500000.00, 1200000.00, NULL, NULL, NULL, 1, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (10, 9, NULL, 2, N'HD-2024-009', N'FixedTerm', '2024-05-01', '2027-04-30', 20000000.00, NULL, 20000000.00, 1500000.00, NULL, NULL, NULL, 0, NULL, N'Active');
INSERT INTO [dbo].[LaborContracts] ([ContractId], [EmployeeId], [ParentContractId], [ApprovedByEmployeeId], [ContractNumber], [ContractType], [StartDate], [EndDate], [OfficialSalary], [ProbationSalary], [InsuranceSalary], [AllowanceAmount], [SalaryEncryptedPayload], [ScanFilePath], [RenewalEvaluationNote], [IsExpiringSoon], [RejectReason], [ContractStatus]) VALUES (11, 10, NULL, 2, N'HDTV-2026-010', N'Probation', '2026-11-01', '2026-12-30', 16000000.00, 14000000.00, 0.00, 1000000.00, NULL, NULL, NULL, 1, NULL, N'Active');
SET IDENTITY_INSERT [dbo].[LaborContracts] OFF;
GO

-- Seed bảng RecruitmentRequests (1 bản ghi)
SET IDENTITY_INSERT [dbo].[RecruitmentRequests] ON;
INSERT INTO [dbo].[RecruitmentRequests] ([RecruitmentRequestId], [RequestCode], [PositionId], [RequestedByEmployeeId], [ApprovedByEmployeeId], [ReplacementEmployeeId], [RequestType], [Quantity], [ExpectedStartDate], [DeadlineDate], [SalaryMin], [SalaryMax], [SalaryRangeEncrypted], [JobDescription], [CandidateCriteria], [IsUrgentConfirmed], [IsOverHeadcount], [OverHeadcountReason], [ProposalFilePath], [RejectReason], [CandidatesJson], [CreatedAt], [RequestStatus]) VALUES (1, N'YCTD-2026-001', 7, 6, 2, NULL, N'NewInQuota', 1, '2026-12-20', '2026-12-30', 15000000.00, 25000000.00, N'AES256:+oidplNxHkEg5mE7wITa1KuIHEbwzvF9Q5MbqvvmtiOwhjPR2+jkcXy4psqjLwnk', N'Phát triển phân hệ Web quản trị doanh nghiệp trên nền tảng ASP.NET Core MVC và SQL Server.', N'Tốt nghiệp Đại học chuyên ngành CNTT/HTTT, nắm vững OOP, kiến trúc Web và SQL Server.', 0, 0, NULL, NULL, NULL, N'[{"CandidateId":"UV202601","FullName":"\u0110\u1ED7 Minh Kh\u00F4i","DateOfBirth":"1999-10-12T00:00:00","Gender":"Male","Email":"khoi.dm.candidate@gmail.com","Phone":"0988776655","Education":"\u0110\u1EA1i h\u1ECDc C\u00F4ng ngh\u1EC7 th\u00F4ng tin","CvNote":"3 n\u0103m kinh nghi\u1EC7m ASP.NET Core \u0026 SQL Server","CvFilePath":null,"SourceChannel":"LinkedIn","Status":"WaitingOnboard","Interviews":[{"RoundNumber":1,"RoundName":"Ph\u1ECFng v\u1EA5n chuy\u00EAn m\u00F4n","InterviewerEmployeeId":6,"InterviewerName":"Tr\u1EA7n Qu\u1ED1c B\u1EA3o","StartTime":"2026-12-08T09:00:00+07:00","EndTime":"2026-12-08T10:00:00+07:00","Location":"Ph\u00F2ng h\u1ECDp A2 / H\u1ECDp tr\u1EF1c tuy\u1EBFn","Score":88,"EvaluationNote":"N\u1EAFm v\u1EEFng OOP, Entity Framework Core v\u00E0 t\u1ED1i \u01B0u truy v\u1EA5n SQL Server","Result":"Passed"}],"OfferOfficialSalary":18000000,"OfferProbationSalary":15500000,"ProbationDays":60,"ExpectedOnboardDate":"2026-12-15T00:00:00+07:00","OriginalOfferOnboardDate":"2026-12-15T00:00:00+07:00","OfferApprovalStatus":"Approved","OfferApprovedBy":"Ph\u1EA1m Th\u1ECB Mai H\u01B0\u01A1ng","OfferApprovedAt":"2026-12-12T00:00:00+07:00","OfferRejectReason":null,"CandidateOfferResponse":"Accepted","StatusNote":null,"OnboardedEmployeeId":null,"OnboardingScanFilePath":null,"ExistingSocialInsuranceNumber":null,"OnboardingChecklist":[{"Code":"OB-01","TaskName":"Thu nh\u1EADn b\u1EA3n sao c\u00F4ng ch\u1EE9ng CCCD, B\u1EB1ng c\u1EA5p, Gi\u1EA5y kh\u00E1m s\u1EE9c kh\u1ECFe","OwnerUnit":"Ph\u00F2ng Nh\u00E2n s\u1EF1","IsCompleted":true},{"Code":"OB-02","TaskName":"C\u1EA5p ph\u00E1t m\u00E1y t\u00EDnh l\u00E0m vi\u1EC7c v\u00E0 th\u1EBB t\u1EEB ra v\u00E0o","OwnerUnit":"H\u00E0nh ch\u00EDnh - IT","IsCompleted":true},{"Code":"OB-03","TaskName":"Kh\u1EDFi t\u1EA1o t\u00E0i kho\u1EA3n h\u1EC7 th\u1ED1ng v\u00E0 Email doanh nghi\u1EC7p","OwnerUnit":"Qu\u1EA3n tr\u1ECB h\u1EC7 th\u1ED1ng","IsCompleted":false},{"Code":"OB-04","TaskName":"Ghi danh kh\u00F3a \u0110\u00E0o t\u1EA1o H\u1ED9i nh\u1EADp Nh\u00E2n s\u1EF1 m\u1EDBi","OwnerUnit":"B\u1ED9 ph\u1EADn \u0110\u00E0o t\u1EA1o","IsCompleted":false}]},{"CandidateId":"UV202602","FullName":"Nguy\u1EC5n Th\u1EA3o Vy","DateOfBirth":"2001-04-08T00:00:00","Gender":"Female","Email":"vy.nt.candidate@gmail.com","Phone":"0977665544","Education":"\u0110\u1EA1i h\u1ECDc Kinh t\u1EBF Qu\u1ED1c d\u00E2n","CvNote":"\u1EE8ng tuy\u1EC3n v\u1ECB tr\u00ED K\u1EF9 s\u01B0 Ph\u1EA7n m\u1EC1m Frontend","CvFilePath":null,"SourceChannel":"Website tuy\u1EC3n d\u1EE5ng","Status":"Screening","Interviews":[],"OfferOfficialSalary":0,"OfferProbationSalary":0,"ProbationDays":60,"ExpectedOnboardDate":null,"OriginalOfferOnboardDate":null,"OfferApprovalStatus":"None","OfferApprovedBy":null,"OfferApprovedAt":null,"OfferRejectReason":null,"CandidateOfferResponse":"Pending","StatusNote":null,"OnboardedEmployeeId":null,"OnboardingScanFilePath":null,"ExistingSocialInsuranceNumber":null,"OnboardingChecklist":[]}]', '2026-12-15 00:04:59.6307339', N'Approved');
SET IDENTITY_INSERT [dbo].[RecruitmentRequests] OFF;
GO

-- Seed bảng TimesheetPeriods (2 bản ghi)
SET IDENTITY_INSERT [dbo].[TimesheetPeriods] ON;
INSERT INTO [dbo].[TimesheetPeriods] ([TimesheetPeriodId], [PeriodMonth], [PeriodYear], [StandardWorkDays], [ClosingStatus], [SubmittedByEmployeeId], [SubmittedAt], [IsLocked], [LockedByEmployeeId], [LockedAt]) VALUES (1, 11, 2026, 26.0, N'Locked', 5, '2026-12-01 08:30:00.0000000', 1, 2, '2026-12-01 09:00:00.0000000');
INSERT INTO [dbo].[TimesheetPeriods] ([TimesheetPeriodId], [PeriodMonth], [PeriodYear], [StandardWorkDays], [ClosingStatus], [SubmittedByEmployeeId], [SubmittedAt], [IsLocked], [LockedByEmployeeId], [LockedAt]) VALUES (2, 12, 2026, 26.0, N'Open', NULL, NULL, 0, NULL, NULL);
SET IDENTITY_INSERT [dbo].[TimesheetPeriods] OFF;
GO

-- Seed bảng AttendanceRecords (336 bản ghi)
SET IDENTITY_INSERT [dbo].[AttendanceRecords] ON;
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (1, 1, 1, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (2, 1, 2, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (3, 1, 3, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (4, 1, 4, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (5, 1, 5, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (6, 1, 6, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (7, 1, 7, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (8, 1, 8, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (9, 1, 9, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (10, 1, 10, 1, '2026-11-02', '2026-11-02 08:00:00.0000000', '2026-11-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (11, 1, 1, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (12, 1, 2, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (13, 1, 3, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (14, 1, 4, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (15, 1, 5, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (16, 1, 6, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (17, 1, 7, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (18, 1, 8, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (19, 1, 9, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (20, 1, 10, 1, '2026-11-03', '2026-11-03 08:00:00.0000000', '2026-11-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (21, 1, 1, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (22, 1, 2, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (23, 1, 3, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (24, 1, 4, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (25, 1, 5, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (26, 1, 6, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (27, 1, 7, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (28, 1, 8, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (29, 1, 9, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (30, 1, 10, 1, '2026-11-04', '2026-11-04 08:00:00.0000000', '2026-11-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (31, 1, 1, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (32, 1, 2, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (33, 1, 3, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (34, 1, 4, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (35, 1, 5, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (36, 1, 6, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (37, 1, 7, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (38, 1, 8, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (39, 1, 9, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (40, 1, 10, 1, '2026-11-05', '2026-11-05 08:00:00.0000000', '2026-11-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (41, 1, 1, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (42, 1, 2, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (43, 1, 3, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (44, 1, 4, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (45, 1, 5, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (46, 1, 6, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (47, 1, 7, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 19:00:00.0000000', 0, 2.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (48, 1, 8, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (49, 1, 9, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (50, 1, 10, 1, '2026-11-06', '2026-11-06 08:00:00.0000000', '2026-11-06 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (51, 1, 1, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (52, 1, 2, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (53, 1, 3, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (54, 1, 4, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (55, 1, 5, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (56, 1, 6, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (57, 1, 7, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (58, 1, 8, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (59, 1, 9, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (60, 1, 10, 1, '2026-11-07', '2026-11-07 08:00:00.0000000', '2026-11-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (61, 1, 1, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (62, 1, 2, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (63, 1, 3, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (64, 1, 4, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (65, 1, 5, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (66, 1, 6, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (67, 1, 7, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (68, 1, 8, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (69, 1, 9, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (70, 1, 10, 1, '2026-11-09', '2026-11-09 08:00:00.0000000', '2026-11-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (71, 1, 1, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (72, 1, 2, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (73, 1, 3, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (74, 1, 4, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (75, 1, 5, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (76, 1, 6, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (77, 1, 7, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (78, 1, 8, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (79, 1, 9, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (80, 1, 10, 1, '2026-11-10', '2026-11-10 08:00:00.0000000', '2026-11-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (81, 1, 1, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (82, 1, 2, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (83, 1, 3, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (84, 1, 4, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (85, 1, 5, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (86, 1, 6, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (87, 1, 7, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (88, 1, 8, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (89, 1, 9, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (90, 1, 10, 1, '2026-11-11', '2026-11-11 08:00:00.0000000', '2026-11-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (91, 1, 1, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (92, 1, 2, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (93, 1, 3, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (94, 1, 4, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (95, 1, 5, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (96, 1, 6, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (97, 1, 7, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 19:00:00.0000000', 0, 2.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (98, 1, 8, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (99, 1, 9, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (100, 1, 10, 1, '2026-11-12', '2026-11-12 08:00:00.0000000', '2026-11-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (101, 1, 1, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (102, 1, 2, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (103, 1, 3, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (104, 1, 4, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (105, 1, 5, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (106, 1, 6, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (107, 1, 7, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (108, 1, 8, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (109, 1, 9, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (110, 1, 10, 1, '2026-11-13', '2026-11-13 08:00:00.0000000', '2026-11-13 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (111, 1, 1, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (112, 1, 2, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (113, 1, 3, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (114, 1, 4, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (115, 1, 5, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (116, 1, 6, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (117, 1, 7, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (118, 1, 8, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (119, 1, 9, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (120, 1, 10, 1, '2026-11-14', '2026-11-14 08:00:00.0000000', '2026-11-14 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (121, 1, 1, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (122, 1, 2, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (123, 1, 3, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (124, 1, 4, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (125, 1, 5, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (126, 1, 6, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (127, 1, 7, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (128, 1, 8, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (129, 1, 10, 1, '2026-11-16', '2026-11-16 08:00:00.0000000', '2026-11-16 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (130, 1, 1, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (131, 1, 2, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (132, 1, 3, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (133, 1, 4, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (134, 1, 5, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (135, 1, 6, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (136, 1, 7, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (137, 1, 8, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (138, 1, 10, 1, '2026-11-17', '2026-11-17 08:00:00.0000000', '2026-11-17 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (139, 1, 1, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (140, 1, 2, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (141, 1, 3, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (142, 1, 4, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (143, 1, 5, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (144, 1, 6, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (145, 1, 7, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 19:00:00.0000000', 0, 2.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (146, 1, 8, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (147, 1, 10, 1, '2026-11-18', '2026-11-18 08:00:00.0000000', '2026-11-18 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (148, 1, 1, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (149, 1, 2, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (150, 1, 3, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (151, 1, 4, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (152, 1, 5, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (153, 1, 6, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (154, 1, 7, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (155, 1, 8, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (156, 1, 10, 1, '2026-11-19', '2026-11-19 08:00:00.0000000', '2026-11-19 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (157, 1, 1, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (158, 1, 2, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (159, 1, 3, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (160, 1, 4, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (161, 1, 5, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (162, 1, 6, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (163, 1, 7, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (164, 1, 8, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (165, 1, 10, 1, '2026-11-20', '2026-11-20 08:00:00.0000000', '2026-11-20 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (166, 1, 1, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (167, 1, 2, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (168, 1, 3, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (169, 1, 4, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (170, 1, 5, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (171, 1, 6, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (172, 1, 7, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (173, 1, 8, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (174, 1, 10, 1, '2026-11-21', '2026-11-21 08:00:00.0000000', '2026-11-21 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (175, 1, 1, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (176, 1, 2, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (177, 1, 3, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (178, 1, 4, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (179, 1, 5, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (180, 1, 6, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (181, 1, 7, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (182, 1, 8, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (183, 1, 10, 1, '2026-11-23', '2026-11-23 08:00:00.0000000', '2026-11-23 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (184, 1, 1, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (185, 1, 2, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (186, 1, 3, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (187, 1, 4, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (188, 1, 5, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (189, 1, 6, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (190, 1, 7, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 19:00:00.0000000', 0, 2.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (191, 1, 8, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (192, 1, 10, 1, '2026-11-24', '2026-11-24 08:00:00.0000000', '2026-11-24 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (193, 1, 1, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (194, 1, 2, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (195, 1, 3, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (196, 1, 4, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (197, 1, 5, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (198, 1, 6, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (199, 1, 7, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (200, 1, 8, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (201, 1, 10, 1, '2026-11-25', '2026-11-25 08:00:00.0000000', '2026-11-25 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (202, 1, 1, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (203, 1, 2, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (204, 1, 3, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (205, 1, 4, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (206, 1, 5, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (207, 1, 6, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (208, 1, 7, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (209, 1, 8, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (210, 1, 10, 1, '2026-11-26', '2026-11-26 08:00:00.0000000', '2026-11-26 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (211, 1, 1, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (212, 1, 2, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (213, 1, 3, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (214, 1, 4, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (215, 1, 5, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (216, 1, 6, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (217, 1, 7, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (218, 1, 8, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (219, 1, 10, 1, '2026-11-27', '2026-11-27 08:00:00.0000000', '2026-11-27 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (220, 1, 1, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (221, 1, 2, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (222, 1, 3, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (223, 1, 4, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (224, 1, 5, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (225, 1, 6, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (226, 1, 7, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (227, 1, 8, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (228, 1, 10, 1, '2026-11-28', '2026-11-28 08:00:00.0000000', '2026-11-28 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (229, 1, 1, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (230, 1, 2, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (231, 1, 3, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (232, 1, 4, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (233, 1, 5, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (234, 1, 6, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (235, 1, 7, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 19:00:00.0000000', 0, 2.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (236, 1, 8, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (237, 1, 10, 1, '2026-11-30', '2026-11-30 08:00:00.0000000', '2026-11-30 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (238, 2, 1, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (239, 2, 2, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (240, 2, 3, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (241, 2, 4, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (242, 2, 5, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (243, 2, 6, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (244, 2, 7, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (245, 2, 8, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (246, 2, 10, 1, '2026-12-01', '2026-12-01 08:00:00.0000000', '2026-12-01 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (247, 2, 1, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (248, 2, 2, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (249, 2, 3, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (250, 2, 4, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (251, 2, 5, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (252, 2, 6, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (253, 2, 7, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (254, 2, 8, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (255, 2, 10, 1, '2026-12-02', '2026-12-02 08:00:00.0000000', '2026-12-02 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (256, 2, 1, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (257, 2, 2, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (258, 2, 3, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (259, 2, 4, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (260, 2, 5, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (261, 2, 6, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (262, 2, 7, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (263, 2, 8, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (264, 2, 10, 1, '2026-12-03', '2026-12-03 08:00:00.0000000', '2026-12-03 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (265, 2, 1, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (266, 2, 2, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (267, 2, 3, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (268, 2, 4, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (269, 2, 5, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (270, 2, 6, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (271, 2, 7, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (272, 2, 8, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (273, 2, 10, 1, '2026-12-04', '2026-12-04 08:00:00.0000000', '2026-12-04 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (274, 2, 1, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (275, 2, 2, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (276, 2, 3, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (277, 2, 4, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (278, 2, 5, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (279, 2, 6, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (280, 2, 7, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (281, 2, 8, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 15, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (282, 2, 10, 1, '2026-12-05', '2026-12-05 08:00:00.0000000', '2026-12-05 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (283, 2, 1, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (284, 2, 2, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (285, 2, 3, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (286, 2, 4, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (287, 2, 5, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (288, 2, 6, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (289, 2, 7, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (290, 2, 8, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (291, 2, 10, 1, '2026-12-07', '2026-12-07 08:00:00.0000000', '2026-12-07 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (292, 2, 1, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (293, 2, 2, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (294, 2, 3, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (295, 2, 4, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (296, 2, 5, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (297, 2, 6, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (298, 2, 7, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (299, 2, 8, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (300, 2, 10, 1, '2026-12-08', '2026-12-08 08:00:00.0000000', '2026-12-08 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (301, 2, 1, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (302, 2, 2, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (303, 2, 3, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (304, 2, 4, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (305, 2, 5, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (306, 2, 6, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (307, 2, 7, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (308, 2, 8, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (309, 2, 10, 1, '2026-12-09', '2026-12-09 08:00:00.0000000', '2026-12-09 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (310, 2, 1, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (311, 2, 2, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (312, 2, 3, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (313, 2, 4, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (314, 2, 5, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (315, 2, 6, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (316, 2, 7, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (317, 2, 8, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (318, 2, 10, 1, '2026-12-10', '2026-12-10 08:00:00.0000000', '2026-12-10 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (319, 2, 1, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (320, 2, 2, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (321, 2, 3, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (322, 2, 4, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (323, 2, 5, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (324, 2, 6, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (325, 2, 7, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (326, 2, 8, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (327, 2, 10, 1, '2026-12-11', '2026-12-11 08:00:00.0000000', '2026-12-11 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (328, 2, 1, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (329, 2, 2, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (330, 2, 3, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (331, 2, 4, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (332, 2, 5, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (333, 2, 6, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (334, 2, 7, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (335, 2, 8, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
INSERT INTO [dbo].[AttendanceRecords] ([AttendanceRecordId], [TimesheetPeriodId], [EmployeeId], [ShiftId], [WorkDate], [CheckInTime], [CheckOutTime], [LateMinutes], [OvertimeHours], [NightHours], [DayType], [WorkUnit], [AttendanceSource], [GpsCoordinates], [PunchIpAddress], [AdjustReason]) VALUES (336, 2, 10, 1, '2026-12-12', '2026-12-12 08:00:00.0000000', '2026-12-12 17:00:00.0000000', 0, 0.00, 0.00, N'Normal', 1.00, N'Biometric', NULL, NULL, NULL);
SET IDENTITY_INSERT [dbo].[AttendanceRecords] OFF;
GO

-- Seed bảng LeaveRequests (2 bản ghi)
SET IDENTITY_INSERT [dbo].[LeaveRequests] ON;
INSERT INTO [dbo].[LeaveRequests] ([LeaveRequestId], [EmployeeId], [ApproverEmployeeId], [DelegatedFromEmployeeId], [RequestType], [FromDate], [ToDate], [TotalDays], [IsCompensatoryOt], [ApprovalStage], [Reason], [AttachmentPath], [RejectReason], [OffboardingJson], [CreatedAt], [RequestStatus]) VALUES (1, 9, 2, NULL, N'MaternityLeave', '2026-11-16', '2027-05-15', 26.00, 0, 2, N'Nghỉ chế độ thai sản theo quy định Luật BHXH 2024', NULL, NULL, NULL, '2026-11-10 00:00:00.0000000', N'Approved');
INSERT INTO [dbo].[LeaveRequests] ([LeaveRequestId], [EmployeeId], [ApproverEmployeeId], [DelegatedFromEmployeeId], [RequestType], [FromDate], [ToDate], [TotalDays], [IsCompensatoryOt], [ApprovalStage], [Reason], [AttachmentPath], [RejectReason], [OffboardingJson], [CreatedAt], [RequestStatus]) VALUES (2, 8, 6, NULL, N'AnnualLeave', '2026-12-20', '2026-12-21', 2.00, 0, 1, N'Nghỉ phép năm giải quyết việc gia đình', NULL, NULL, NULL, '2026-12-14 00:04:59.5408860', N'Pending');
SET IDENTITY_INSERT [dbo].[LeaveRequests] OFF;
GO

-- Seed bảng PerformanceReviews (2 bản ghi)
SET IDENTITY_INSERT [dbo].[PerformanceReviews] ON;
INSERT INTO [dbo].[PerformanceReviews] ([ReviewId], [EmployeeId], [ReviewerEmployeeId], [ReviewPeriodName], [SelfScore], [KpiScore], [PerformanceGrade], [PerformanceMultiplier], [CriteriaBreakdownJson], [ActionRecommendation], [Comments], [ReviewStatus]) VALUES (1, 7, 6, N'Q4/2026', 90.00, 92.00, N'A', 1.20, NULL, N'Đề xuất nâng bậc lương & khen thưởng cuối năm', N'Hoàn thành vượt tiến độ toàn bộ các module cốt lõi', N'Finalized');
INSERT INTO [dbo].[PerformanceReviews] ([ReviewId], [EmployeeId], [ReviewerEmployeeId], [ReviewPeriodName], [SelfScore], [KpiScore], [PerformanceGrade], [PerformanceMultiplier], [CriteriaBreakdownJson], [ActionRecommendation], [Comments], [ReviewStatus]) VALUES (2, 8, 6, N'Q4/2026', 84.00, 85.00, N'B', 1.00, NULL, N'Duy trì hiệu suất ổn định', N'Đảm bảo chất lượng kiểm thử hồi quy tốt', N'ManagerReviewed');
SET IDENTITY_INSERT [dbo].[PerformanceReviews] OFF;
GO

-- Seed bảng RewardDisciplines (2 bản ghi)
SET IDENTITY_INSERT [dbo].[RewardDisciplines] ON;
INSERT INTO [dbo].[RewardDisciplines] ([DecisionId], [DecisionNumber], [EmployeeId], [ProposedByEmployeeId], [ApproverEmployeeId], [DecisionType], [Amount], [NewDepartmentId], [NewPositionId], [NewSalaryGrade], [NewSalaryStep], [OldSalary], [NewSalary], [EffectiveDate], [IsTaxable], [IsAppliedToProfile], [EvidenceFilePath], [Reason], [RejectReason], [DecisionStatus]) VALUES (1, N'QD-2026-011', 7, 6, 1, N'SalaryAdjustment', 2000000.00, NULL, NULL, N'Ngạch C', 3, 24000000.00, 26000000.00, '2026-11-16', 1, 1, NULL, N'Điều chỉnh nâng bậc lương giữa kỳ từ ngày 16/11/2026 do đạt KPI xuất sắc', NULL, N'Approved');
INSERT INTO [dbo].[RewardDisciplines] ([DecisionId], [DecisionNumber], [EmployeeId], [ProposedByEmployeeId], [ApproverEmployeeId], [DecisionType], [Amount], [NewDepartmentId], [NewPositionId], [NewSalaryGrade], [NewSalaryStep], [OldSalary], [NewSalary], [EffectiveDate], [IsTaxable], [IsAppliedToProfile], [EvidenceFilePath], [Reason], [RejectReason], [DecisionStatus]) VALUES (2, N'QD-2026-012', 6, NULL, 2, N'Reward', 3000000.00, NULL, NULL, NULL, NULL, NULL, NULL, '2026-11-25', 1, 1, NULL, N'Thưởng hoàn thành nghiệm thu dự án chuyển đổi số giai đoạn 1', NULL, N'Approved');
SET IDENTITY_INSERT [dbo].[RewardDisciplines] OFF;
GO

-- Seed bảng SalaryFormulas (1 bản ghi)
SET IDENTITY_INSERT [dbo].[SalaryFormulas] ON;
INSERT INTO [dbo].[SalaryFormulas] ([FormulaId], [ApprovedByEmployeeId], [FormulaCode], [FormulaName], [TargetGroup], [ExpressionText], [EffectiveFrom], [EffectiveTo], [RejectReason], [FormulaStatus]) VALUES (1, 2, N'CT-CHUAN-2026', N'Công thức tính lương chuẩn toàn công ty năm 2026', N'All', N'LUONG_THOI_GIAN + LUONG_TANG_CA + PHU_CAP_CA_DEM + LUONG_HIEU_QUA + PHU_CAP + THUONG', '2026-01-01', NULL, NULL, N'Active');
SET IDENTITY_INSERT [dbo].[SalaryFormulas] OFF;
GO

-- Seed bảng InsuranceProfiles (9 bản ghi)
SET IDENTITY_INSERT [dbo].[InsuranceProfiles] ON;
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (1, 1, N'0123456701', N'AES256:SFH0ZZ42Lmd4jLbkyGa0oWrdZDEX6ZNNW9ddVV9Svrk=', N'DN4010123456701', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2027-12-31');
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (2, 2, N'0123456702', N'AES256:JjpQxkLuXrHdiNof28qW9eC0aBP1YN+mZui8KTKhSGk=', N'DN4010123456702', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2027-12-31');
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (3, 3, N'0123456703', N'AES256:8WRxmNxyLYPMa57MVAyK0aekO+hBbyL7RFMXlw1YMz8=', N'DN4010123456703', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2027-12-31');
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (4, 4, N'0123456704', N'AES256:QAUmslw9hZU3MpJsU3IUghoE/CawIQUHgxieT//Z484=', N'DN4010123456704', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2027-12-31');
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (5, 5, N'0123456705', N'AES256:YSn463emuuCdvI/zE7jzK20OFrHp/s59Twlt51veszM=', N'DN4010123456705', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2027-12-31');
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (6, 6, N'0123456706', N'AES256:wv+WApwkI6Pv+gx1z2Yp/eNWP8d7md0YGz5K5wmhKBI=', N'DN4010123456706', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2027-12-31');
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (7, 7, N'0123456707', N'AES256:/hFj3WIqzV4XchVXi7W7N3wXfTbirLHw7pJauj55GVE=', N'DN4010123456707', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2027-12-31');
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (8, 8, N'0123456708', N'AES256:cEBfIWpDOfDdCFsXDmB5p/Hrtiqc/283CGbThdTK9uQ=', N'DN4010123456708', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2026-12-31');
INSERT INTO [dbo].[InsuranceProfiles] ([InsuranceProfileId], [EmployeeId], [SocialInsuranceNumber], [SocialInsuranceEncrypted], [HealthCardNumber], [HospitalCode], [HospitalName], [CardExpiryDate]) VALUES (9, 9, N'0123456709', N'AES256:he3VLAXpbAVozBAleM01N4z24n7L74g7WO5gYe7naYI=', N'DN4010123456709', N'01-015', N'Bệnh viện Đa khoa Xanh Pôn - Hà Nội', '2027-12-31');
SET IDENTITY_INSERT [dbo].[InsuranceProfiles] OFF;
GO

-- Seed bảng InsuranceAdjustments (1 bản ghi)
SET IDENTITY_INSERT [dbo].[InsuranceAdjustments] ON;
INSERT INTO [dbo].[InsuranceAdjustments] ([InsuranceAdjustmentId], [InsuranceProfileId], [ApprovedByEmployeeId], [PeriodMonth], [PeriodYear], [ChangeType], [InsuranceSalaryBase], [EmployerRate], [EmployeeRate], [IsManual], [Note], [RejectReason], [AdjustmentStatus]) VALUES (1, 7, 2, 11, 2026, N'Adjust', 26000000.00, 21.50, 10.50, 0, N'Điều chỉnh mức đóng theo quyết định nâng lương tháng 11/2026', NULL, N'Finalized');
SET IDENTITY_INSERT [dbo].[InsuranceAdjustments] OFF;
GO

-- Seed bảng UserAccounts (9 bản ghi)
SET IDENTITY_INSERT [dbo].[UserAccounts] ON;
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (1, NULL, N'admin', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (2, 1, N'giamdoc', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (3, 2, N'gdnhansu', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (4, 3, N'ketoan', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (5, 4, N'nhansu', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (6, 5, N'tienluong', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (7, 6, N'truongphong', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (8, 7, N'nhanvien1', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
INSERT INTO [dbo].[UserAccounts] ([AccountId], [EmployeeId], [Username], [PasswordHash], [FailedAttempts], [AccountStatus], [LastLoginAt], [ScheduledLockAt]) VALUES (9, 8, N'nhanvien2', N'8D969EEF6ECAD3C29A3A629280E686CF0C3F5D5A86AFF3CA12020C923ADC6C92', 0, N'Active', NULL, NULL);
SET IDENTITY_INSERT [dbo].[UserAccounts] OFF;
GO

-- Seed bảng UserRoles (15 bản ghi)
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (2, 1);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (3, 1);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (4, 1);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (5, 1);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (6, 1);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (7, 1);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (8, 1);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (9, 1);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (7, 2);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (5, 3);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (6, 4);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (3, 5);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (4, 6);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (2, 7);
INSERT INTO [dbo].[UserRoles] ([AccountId], [RoleId]) VALUES (1, 8);
GO

-- Seed bảng AuditLogs (1 bản ghi)
SET IDENTITY_INSERT [dbo].[AuditLogs] ON;
INSERT INTO [dbo].[AuditLogs] ([LogId], [AccountId], [ActionName], [TargetTable], [RecordKey], [OldValue], [NewValue], [IpAddress], [CreatedAt]) VALUES (1, 1, N'SYSTEM_INIT', N'HRMSDb', N'SEED-2026', NULL, N'Khởi tạo thành công dữ liệu nền tảng hệ thống quản trị nhân sự doanh nghiệp', N'127.0.0.1', '2026-12-15 00:04:59.7172716');
SET IDENTITY_INSERT [dbo].[AuditLogs] OFF;
GO

-- Cập nhật Trưởng bộ phận cho bảng Departments sau khi đã có bảng Employees
UPDATE [dbo].[Departments] SET [ManagerEmployeeId] = 1 WHERE [DepartmentId] = 1;
UPDATE [dbo].[Departments] SET [ManagerEmployeeId] = 6 WHERE [DepartmentId] = 2;
UPDATE [dbo].[Departments] SET [ManagerEmployeeId] = 2 WHERE [DepartmentId] = 3;
UPDATE [dbo].[Departments] SET [ManagerEmployeeId] = 6 WHERE [DepartmentId] = 4;
UPDATE [dbo].[Departments] SET [ManagerEmployeeId] = 2 WHERE [DepartmentId] = 5;
UPDATE [dbo].[Departments] SET [ManagerEmployeeId] = 3 WHERE [DepartmentId] = 6;
GO
