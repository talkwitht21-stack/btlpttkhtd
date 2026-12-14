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
        public DateTime RequestedAt { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// Dữ liệu hồ sơ ứng viên, phỏng vấn và thư mời nhận việc lưu trong RecruitmentRequest.CandidatesJson.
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
        // Applied -> InterviewScheduled -> InterviewPassed -> InterviewFailed -> OfferSent -> WaitingOnboard -> Onboarded -> NoShow
        public string Status { get; set; } = "Applied";
        public List<InterviewItem> Interviews { get; set; } = new();
        public decimal OfferOfficialSalary { get; set; }
        public decimal OfferProbationSalary { get; set; }
        public int ProbationDays { get; set; } = 60;
        public DateTime? ExpectedOnboardDate { get; set; }
        public DateTime? OriginalOfferOnboardDate { get; set; }
        public string? StatusNote { get; set; }
        public int? OnboardedEmployeeId { get; set; }
    }

    public class InterviewItem
    {
        public int RoundNumber { get; set; } = 1;
        public string RoundName { get; set; } = "Phỏng vấn chuyên môn";
        public int InterviewerEmployeeId { get; set; }
        public string InterviewerName { get; set; } = "";
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public string Location { get; set; } = "Phòng họp A2 / Google Meet";
        public decimal? Score { get; set; }
        public string? EvaluationNote { get; set; }
        public string Result { get; set; } = "Scheduled"; // Scheduled, Passed, NextRound, Failed
    }

    /// <summary>
    /// Dữ liệu quy trình bàn giao & tất toán nghỉ việc lưu trong LeaveRequest.OffboardingJson.
    /// </summary>
    public class OffboardingDto
    {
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
    /// Cấu trúc dữ liệu cấu hình và danh mục phụ trợ lưu trong App_Data/system_store.json.
    /// </summary>
    public class SystemStoreData
    {
        public PayrollParametersDto Parameters { get; set; } = new();
        public List<NotificationItem> Notifications { get; set; } = new();
        public List<EvaluationCriteriaItem> Criterias { get; set; } = new();
        public List<TrainingCourseItem> Trainings { get; set; } = new();
        public List<CertificateItem> Certificates { get; set; } = new();
        public List<InsuranceClaimItem> InsuranceClaims { get; set; } = new();
        public List<SupportTicketItem> Tickets { get; set; } = new();
        public List<OtpResetItem> OtpTokens { get; set; } = new();
        public List<string> FinalizedInsurancePeriods { get; set; } = new(); // "2026-11"
    }

    public class PayrollParametersDto
    {
        public decimal RegionalMinWage { get; set; } = 5310000m;
        public decimal BhxhReferenceLevel { get; set; } = 2530000m;
        public decimal BhxhMaxCeiling { get; set; } = 50600000m; // 20 x 2.530.000
        public decimal EmployerInsuranceRate { get; set; } = 21.5m;
        public decimal EmployeeInsuranceRate { get; set; } = 10.5m;
        public decimal UnionFeeEmployeeRate { get; set; } = 1.0m;
        public decimal PersonalTaxDeduction { get; set; } = 15500000m; // Luật Thuế TNCN 109/2025/QH15
        public decimal DependentTaxDeduction { get; set; } = 6200000m;
        public decimal StandardWorkDays { get; set; } = 26.0m;
        public decimal OtNormalMultiplier { get; set; } = 1.5m;
        public decimal OtWeekendMultiplier { get; set; } = 2.0m;
        public decimal OtHolidayMultiplier { get; set; } = 3.0m;
        public bool SimulateNotificationFailure { get; set; } = false;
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
        public int WeightPercent { get; set; } = 25;
        public string Description { get; set; } = "";
    }

    public class TrainingCourseItem
    {
        public int Id { get; set; }
        public string CourseCode { get; set; } = "";
        public string CourseName { get; set; } = "";
        public string Trainer { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string Status { get; set; } = "Đang triển khai";
    }

    public class CertificateItem
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = "";
        public string CertificateName { get; set; } = "";
        public string IssuedBy { get; set; } = "";
        public DateTime IssuedDate { get; set; }
    }

    public class InsuranceClaimItem
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = "";
        public string RegimeType { get; set; } = "Ốm đau"; // Ốm đau, Thai sản, Dưỡng sức
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        public int Days { get; set; }
        public decimal AllowanceAmount { get; set; }
        public string Status { get; set; } = "Chờ duyệt cơ quan BHXH";
    }

    public class SupportTicketItem
    {
        public int Id { get; set; }
        public string TicketCode { get; set; } = "";
        public string CreatedByUsername { get; set; } = "";
        public string CreatedByName { get; set; } = "";
        public string Category { get; set; } = "Hỗ trợ kỹ thuật";
        public string Subject { get; set; } = "";
        public string Content { get; set; } = "";
        public string Status { get; set; } = "Mới gửi"; // Mới gửi, Đang xử lý, Đã giải quyết
        public string? AdminReply { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime? UpdatedAt { get; set; }
    }

    public class OtpResetItem
    {
        public string Username { get; set; } = "";
        public string Email { get; set; } = "";
        public string OtpCode { get; set; } = "";
        public DateTime ExpiresAt { get; set; }
    }
}
