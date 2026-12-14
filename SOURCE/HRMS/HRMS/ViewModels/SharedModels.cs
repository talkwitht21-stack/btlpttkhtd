namespace HRMS.ViewModels
{
    /// <summary>
    /// Hằng số mã 12 phân hệ chức năng và 6 hành động phân quyền.
    /// </summary>
    public static class HrmsModules
    {
        public const string System = "SYSTEM";
        public const string Profile = "PROFILE";
        public const string Recruitment = "RECRUITMENT";
        public const string Attendance = "ATTENDANCE";
        public const string Payroll = "PAYROLL";
        public const string Insurance = "INSURANCE";
        public const string Performance = "PERFORMANCE";
        public const string Training = "TRAINING";
        public const string Ess = "ESS";
        public const string Statistics = "STATISTICS";
        public const string Reports = "REPORTS";
        public const string Help = "HELP";

        public static readonly (string Code, string Name)[] All =
        {
            (System, "Quản trị hệ thống & Bảo mật"),
            (Profile, "Cơ cấu tổ chức, Hồ sơ & Hợp đồng"),
            (Recruitment, "Quản lý Tuyển dụng & Tiếp nhận"),
            (Attendance, "Quản lý Ca làm việc & Chấm công"),
            (Payroll, "Quản lý Tiền lương & Thuế TNCN"),
            (Insurance, "Quản lý Bảo hiểm xã hội"),
            (Performance, "Đánh giá Hiệu suất KPI/OKR"),
            (Training, "Quản lý Đào tạo & Chứng chỉ"),
            (Ess, "Cổng Tự phục vụ (ESS)"),
            (Statistics, "Thống kê Nhân sự"),
            (Reports, "Xuất Báo cáo Quản trị & Pháp lý"),
            (Help, "Trợ giúp & Hỗ trợ kỹ thuật")
        };

        public static readonly (string Code, string Name)[] Actions =
        {
            ("View", "Xem"),
            ("Create", "Thêm"),
            ("Edit", "Sửa"),
            ("Delete", "Xóa"),
            ("Approve", "Duyệt"),
            ("Export", "Xuất báo cáo")
        };
    }

    /// <summary>
    /// Đề xuất cập nhật thông tin cá nhân của nhân viên chờ bộ phận Nhân sự duyệt.
    /// </summary>
    public class PendingProfileUpdateDto
    {
        public string PhoneNumber { get; set; } = "";
        public string Address { get; set; } = "";
        public string MaritalStatus { get; set; } = "Single";
        public string? NewDocumentPath { get; set; }
        public string? Note { get; set; }
        public DateTime RequestedAt { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// Dữ liệu hồ sơ ứng viên, phỏng vấn, phê duyệt thư mời nhận việc và tiếp nhận.
    /// </summary>
    public class CandidateItem
    {
        public string CandidateId { get; set; } = Guid.NewGuid().ToString("N")[..8].ToUpper();
        public string FullName { get; set; } = "";
        public DateTime DateOfBirth { get; set; } = new DateTime(2000, 1, 1);
        public string Gender { get; set; } = "Male";
        public string Email { get; set; } = "";
        public string Phone { get; set; } = "";
        public string Education { get; set; } = "Đại học";
        public string? CvNote { get; set; }
        public string? CvFilePath { get; set; }
        public string SourceChannel { get; set; } = "Website tuyển dụng";
        // Applied -> Screening -> InterviewScheduled -> HrInterview -> InterviewPassed -> InterviewFailed -> OfferPendingApproval -> OfferApproved -> OfferSent -> WaitingOnboard -> Onboarded -> TalentPool -> OfferDeclined -> NoShow
        public string Status { get; set; } = "Applied";
        public List<InterviewItem> Interviews { get; set; } = new();
        public decimal OfferOfficialSalary { get; set; }
        public decimal OfferProbationSalary { get; set; }
        public int ProbationDays { get; set; } = 60;
        public DateTime? ExpectedOnboardDate { get; set; }
        public DateTime? OriginalOfferOnboardDate { get; set; }
        public string OfferApprovalStatus { get; set; } = "None"; // None, PendingHrDirector, Approved, Rejected
        public string? OfferApprovedBy { get; set; }
        public DateTime? OfferApprovedAt { get; set; }
        public string? OfferRejectReason { get; set; }
        public string CandidateOfferResponse { get; set; } = "Pending"; // Pending, Accepted, Declined
        public string? StatusNote { get; set; }
        public int? OnboardedEmployeeId { get; set; }
        public string? OnboardingScanFilePath { get; set; }
        public string? ExistingSocialInsuranceNumber { get; set; }
        public List<OnboardingChecklistItem> OnboardingChecklist { get; set; } = new();
    }

    public class OnboardingChecklistItem
    {
        public string Code { get; set; } = "";
        public string TaskName { get; set; } = "";
        public string OwnerUnit { get; set; } = "";
        public bool IsCompleted { get; set; }
    }

    public class InterviewItem
    {
        public int RoundNumber { get; set; } = 1;
        public string RoundName { get; set; } = "Phỏng vấn chuyên môn";
        public int InterviewerEmployeeId { get; set; }
        public string InterviewerName { get; set; } = "";
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public string Location { get; set; } = "Phòng họp A2 / Họp trực tuyến";
        public decimal? Score { get; set; }
        public string? EvaluationNote { get; set; }
        public string Result { get; set; } = "Scheduled"; // Scheduled, Passed, NextRound, Failed
    }

    /// <summary>
    /// Dữ liệu quy trình bàn giao & tất toán nghỉ việc lưu trong LeaveRequest.OffboardingJson.
    /// </summary>
    public class OffboardingDto
    {
        public bool IsEmployerInitiated { get; set; }
        public int RequiredNoticeDays { get; set; }
        public int ActualNoticeDays { get; set; }
        public bool IsUrgentResignation { get; set; }
        public bool CompensationConsent { get; set; }
        public string? UrgentReason { get; set; }
        public bool ManagerApproved { get; set; }
        public DateTime? ManagerApprovedAt { get; set; }
        public bool HrDirectorApproved { get; set; }
        public DateTime? HrDirectorApprovedAt { get; set; }
        public List<HandoverCheckItem> Checklist { get; set; } = new();
        public bool HandoverConfirmedByHr { get; set; }
        public DateTime? HandoverConfirmedAt { get; set; }
        public decimal FinalMonthWorkDays { get; set; }
        public decimal UnusedLeaveDays { get; set; }
        public decimal YearsOfServiceForSeverance { get; set; }
        public decimal Average6MonthSalary { get; set; }
        public decimal SalaryPayable { get; set; }
        public decimal UnusedLeavePayable { get; set; }
        public decimal SeveranceAllowance { get; set; }
        public decimal DebtDeduction { get; set; }
        public decimal TotalNetSettlement { get; set; }
        public bool SettlementApproved { get; set; }
        public DateTime? CompletedAt { get; set; }
        public string? DecisionNumber { get; set; }
    }

    public class HandoverCheckItem
    {
        public string Code { get; set; } = "";
        public string Category { get; set; } = "";
        public string ItemName { get; set; } = "";
        public string ResponsibleUnit { get; set; } = "";
        public bool IsCompleted { get; set; }
        public string? ConfirmedBy { get; set; }
        public DateTime? ConfirmedAt { get; set; }
    }

    /// <summary>
    /// Cấu trúc dữ liệu cấu hình động và danh mục vận hành lưu trong App_Data/system_store.json.
    /// </summary>
    public class SystemStoreData
    {
        public PayrollParametersDto Parameters { get; set; } = new();
        public PayrollRoundingConfigDto RoundingConfig { get; set; } = new();
        public List<HolidayCalendarItem> Holidays { get; set; } = new();
        public List<PrintTemplateItem> PrintTemplates { get; set; } = new();
        public List<OrgHistoryItem> OrgChangeHistory { get; set; } = new();
        public List<SalaryGradeItem> SalaryGrades { get; set; } = new();
        public List<QuotaAdjustmentProposalItem> QuotaProposals { get; set; } = new();
        public List<EmployeeWorkHistoryItem> EmployeeWorkHistory { get; set; } = new();
        public List<ApprovalDelegationItem> ApprovalDelegations { get; set; } = new();
        public List<TaxBracketConfigItem> TaxBrackets { get; set; } = new();
        public List<MonthlyVariableInputItem> MonthlyPayrollInputs { get; set; } = new();
        public List<NotificationItem> Notifications { get; set; } = new();
        public List<EvaluationCriteriaItem> Criterias { get; set; } = new();
        public List<TrainingCourseItem> Trainings { get; set; } = new();
        public List<CertificateItem> Certificates { get; set; } = new();
        public List<InsuranceClaimItem> InsuranceClaims { get; set; } = new();
        public List<SupportTicketItem> Tickets { get; set; } = new();
        public List<CompanyPolicyDocumentItem> Policies { get; set; } = new();
        public List<OtpResetItem> OtpTokens { get; set; } = new();
        public List<string> FinalizedInsurancePeriods { get; set; } = new(); // "2026-11"
        public List<string> AccountantReconciledInsurancePeriods { get; set; } = new(); // "2026-11"
    }

    public class PayrollParametersDto
    {
        public decimal RegionalMinWage { get; set; } = 5310000m;
        public decimal BhxhReferenceLevel { get; set; } = 2530000m;
        public decimal BhxhMaxCeiling { get; set; } = 50600000m; // 20 x 2.530.000
        public decimal EmployerInsuranceRate { get; set; } = 21.5m;
        public decimal EmployeeInsuranceRate { get; set; } = 10.5m;
        public decimal EmployerBhxhRate { get; set; } = 17.5m;
        public decimal EmployerBhytRate { get; set; } = 3.0m;
        public decimal EmployerBhtnRate { get; set; } = 1.0m;
        public decimal EmployeeBhxhRate { get; set; } = 8.0m;
        public decimal EmployeeBhytRate { get; set; } = 1.5m;
        public decimal EmployeeBhtnRate { get; set; } = 1.0m;
        public decimal UnionFeeEmployeeRate { get; set; } = 1.0m;
        public decimal PersonalTaxDeduction { get; set; } = 15500000m; // Luật Thuế TNCN 109/2025/QH15
        public decimal DependentTaxDeduction { get; set; } = 6200000m;
        public decimal StandardWorkDays { get; set; } = 26.0m;
        public decimal OtNormalMultiplier { get; set; } = 1.5m;
        public decimal OtWeekendMultiplier { get; set; } = 2.0m;
        public decimal OtHolidayMultiplier { get; set; } = 3.0m;
        public decimal MaxMonthlyOtHours { get; set; } = 40.0m;
        public decimal MaxYearlyOtHours { get; set; } = 200.0m;
        public decimal KpiTargetBasePay { get; set; } = 2000000m;
        public bool SimulateNotificationFailure { get; set; } = false;
    }

    public class PayrollRoundingConfigDto
    {
        public int WorkUnitDecimalPlaces { get; set; } = 2;
        public int LateGraceMinutes { get; set; } = 5;
        public int MoneyRoundingUnit { get; set; } = 1; // 1 VND hoặc 1000 VND
        public bool AutoBackupEnabled { get; set; } = true;
        public string AutoBackupTime { get; set; } = "23:30";
        public DateTime? LastAutoBackupAt { get; set; }
        public string IntegrationApiKey { get; set; } = "TL-HRMS-OPENAPI-2026";
    }

    public class HolidayCalendarItem
    {
        public int Id { get; set; }
        public DateTime HolidayDate { get; set; }
        public string HolidayName { get; set; } = "";
        public bool IsPaidHoliday { get; set; } = true;
        public decimal OtMultiplier { get; set; } = 3.0m;
    }

    public class PrintTemplateItem
    {
        public string TemplateCode { get; set; } = ""; // CONTRACT, DECISION, OFFER, HANDOVER
        public string TemplateName { get; set; } = "";
        public string CompanyHeader { get; set; } = "CÔNG TY CỔ PHẦN CÔNG NGHỆ THĂNG LONG";
        public string LegalBasisText { get; set; } = "Căn cứ Bộ luật Lao động năm 2019 và Nội quy lao động, Quy chế quản trị nhân sự hiện hành của Công ty;";
        public string FooterLeftTitle { get; set; } = "NGƯỜI LAO ĐỘNG / NGƯỜI NHẬN";
        public string FooterRightTitle { get; set; } = "ĐẠI DIỆN CÔNG TY";
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }

    public class OrgHistoryItem
    {
        public int Id { get; set; }
        public string DepartmentCode { get; set; } = "";
        public string DepartmentName { get; set; } = "";
        public string ChangeType { get; set; } = "Thiết lập đơn vị";
        public string ChangeSummary { get; set; } = "";
        public DateTime EffectiveDate { get; set; } = DateTime.Today;
        public string ActorUsername { get; set; } = "system";
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }

    public class SalaryGradeItem
    {
        public int Id { get; set; }
        public string GradeCode { get; set; } = "Ngạch C";
        public string GradeName { get; set; } = "Ngạch Chuyên viên";
        public string ApplicableGroup { get; set; } = "Chuyên viên & Kỹ sư";
        public decimal Step1Salary { get; set; }
        public decimal Step2Salary { get; set; }
        public decimal Step3Salary { get; set; }
        public decimal Step4Salary { get; set; }
        public decimal Step5Salary { get; set; }
    }

    public class QuotaAdjustmentProposalItem
    {
        public int Id { get; set; }
        public string ProposalCode { get; set; } = "";
        public int DepartmentId { get; set; }
        public string DepartmentName { get; set; } = "";
        public int PositionId { get; set; }
        public string PositionTitle { get; set; } = "";
        public int CurrentLimit { get; set; }
        public int ProposedLimit { get; set; }
        public string Reason { get; set; } = "";
        public string ProposedBy { get; set; } = "";
        public string? HrDirectorComment { get; set; }
        public string? RejectReason { get; set; }
        public string Status { get; set; } = "PendingHrDirector"; // PendingHrDirector, PendingBoard, Approved, Rejected
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? ApprovedAt { get; set; }
    }

    public class EmployeeWorkHistoryItem
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public DateTime EffectiveDate { get; set; }
        public string EventType { get; set; } = "";
        public string DepartmentName { get; set; } = "";
        public string PositionTitle { get; set; } = "";
        public string SalaryGradeStep { get; set; } = "";
        public decimal OfficialSalary { get; set; }
        public string ReferenceCode { get; set; } = "";
        public string Note { get; set; } = "";
    }

    public class ApprovalDelegationItem
    {
        public int Id { get; set; }
        public int FromEmployeeId { get; set; }
        public string FromEmployeeName { get; set; } = "";
        public int ToEmployeeId { get; set; }
        public string ToEmployeeName { get; set; } = "";
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public string Reason { get; set; } = "";
        public bool IsActive { get; set; } = true;
    }

    public class TaxBracketConfigItem
    {
        public int BracketNumber { get; set; }
        public decimal LowerBound { get; set; }
        public decimal? UpperBound { get; set; } // null = Trên mức LowerBound
        public decimal TaxRatePercent { get; set; }
    }

    public class MonthlyVariableInputItem
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public int PeriodMonth { get; set; }
        public int PeriodYear { get; set; }
        public decimal VariableAllowance { get; set; }
        public decimal PeriodBonus { get; set; }
        public decimal AdvanceAmount { get; set; }
        public decimal ResponsibilityDeduction { get; set; }
        public string? Note { get; set; }
        public string UpdatedBy { get; set; } = "";
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
    }

    public class KpiCriteriaScoreDto
    {
        public int CriteriaId { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public int WeightPercent { get; set; }
        public decimal SelfScore { get; set; }
        public decimal ManagerScore { get; set; }
    }

    public class NotificationItem
    {
        public int Id { get; set; }
        public string RecipientRoleOrUsername { get; set; } = "";
        public string Channel { get; set; } = "Email & Push";
        public string Subject { get; set; } = "";
        public string Message { get; set; } = "";
        public string DeliveryStatus { get; set; } = "Sent"; // Sent, RetryQueue
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }

    public class EvaluationCriteriaItem
    {
        public int Id { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public string TargetGroup { get; set; } = "Toàn công ty";
        public int? DepartmentId { get; set; }
        public int? PositionId { get; set; }
        public int WeightPercent { get; set; } = 25;
        public string Description { get; set; } = "";
    }

    public class TrainingCourseItem
    {
        public int Id { get; set; }
        public string CourseCode { get; set; } = "";
        public string CourseName { get; set; } = "";
        public string Trainer { get; set; } = "";
        public decimal BudgetAmount { get; set; } = 15000000m;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string ApprovalStatus { get; set; } = "Approved"; // PendingHrDirector, Approved, Rejected
        public string Status { get; set; } = "Đang triển khai";
        public List<TrainingEnrollmentItem> Enrollments { get; set; } = new();
    }

    public class TrainingEnrollmentItem
    {
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = "";
        public decimal AttendancePercent { get; set; } = 100m;
        public decimal? ExamScore { get; set; }
        public string CompletionStatus { get; set; } = "Đang học"; // Đang học, Đạt, Không đạt
        public bool CertificateIssued { get; set; }
    }

    public class CertificateItem
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = "";
        public string CertificateName { get; set; } = "";
        public string IssuedBy { get; set; } = "";
        public DateTime IssuedDate { get; set; }
        public string? CourseCode { get; set; }
        public string? FilePath { get; set; }
        public string VerificationStatus { get; set; } = "Verified"; // PendingVerification, Verified, Rejected
    }

    public class InsuranceClaimItem
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = "";
        public string? SocialInsuranceNumber { get; set; }
        public string RegimeType { get; set; } = "Ốm đau"; // Ốm đau, Thai sản, Dưỡng sức
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public int Days { get; set; }
        public decimal BaseInsuranceSalary { get; set; }
        public decimal AllowanceAmount { get; set; }
        public bool ReconciledByAccountant { get; set; }
        public string? RejectReason { get; set; }
        public string Status { get; set; } = "Chờ duyệt hồ sơ BHXH"; // Chờ duyệt hồ sơ BHXH, Đã duyệt hồ sơ BHXH, Đã đối soát thanh toán, Từ chối
    }

    public class SupportTicketItem
    {
        public int Id { get; set; }
        public string TicketCode { get; set; } = "";
        public string CreatedByUsername { get; set; } = "";
        public string CreatedByName { get; set; } = "";
        public string Category { get; set; } = "Hỗ trợ kỹ thuật";
        public string Priority { get; set; } = "Bình thường"; // Bình thường, Cao, Khẩn cấp
        public string Subject { get; set; } = "";
        public string Content { get; set; } = "";
        public string? AttachmentPath { get; set; }
        public string Status { get; set; } = "Mới gửi"; // Mới gửi, Đang xử lý, Đã giải quyết, Đã đóng
        public string? AdminReply { get; set; }
        public List<SupportTicketMessageItem> Messages { get; set; } = new();
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? UpdatedAt { get; set; }
    }

    public class SupportTicketMessageItem
    {
        public string SenderName { get; set; } = "";
        public string SenderRole { get; set; } = "";
        public string MessageText { get; set; } = "";
        public DateTime SentAt { get; set; } = DateTime.Now;
    }

    public class CompanyPolicyDocumentItem
    {
        public int Id { get; set; }
        public string DocCode { get; set; } = "";
        public string Title { get; set; } = "";
        public string Category { get; set; } = "Nội quy lao động";
        public DateTime EffectiveDate { get; set; } = new DateTime(2026, 1, 1);
        public string Summary { get; set; } = "";
        public string FullContent { get; set; } = "";
        public string UpdatedBy { get; set; } = "Phòng Hành chính - Nhân sự";
    }

    public class OtpResetItem
    {
        public string Username { get; set; } = "";
        public string Email { get; set; } = "";
        public string OtpCode { get; set; } = "";
        public DateTime ExpiresAt { get; set; }
    }
}
