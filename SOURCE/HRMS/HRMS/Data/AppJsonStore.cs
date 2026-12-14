using System.Text.Json;
using HRMS.ViewModels;

namespace HRMS.Data
{
    /// <summary>
    /// Kho lưu trữ JSON trong App_Data/system_store.json cho các tham số động, thông báo hệ thống
    /// và các danh mục vận hành phụ trợ.
    /// </summary>
    public class AppJsonStore
    {
        private readonly string _filePath;
        private readonly object _lock = new();
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            WriteIndented = true
        };

        public string FilePath => _filePath;

        public AppJsonStore(IWebHostEnvironment env)
        {
            string dir = Path.Combine(env.ContentRootPath, "App_Data");
            Directory.CreateDirectory(dir);
            _filePath = Path.Combine(dir, "system_store.json");
            EnsureInitialized();
        }

        public static SystemStoreData CreateDefaultSeed()
        {
            return new SystemStoreData
            {
                FinalizedInsurancePeriods = new List<string> { "2026-11" },
                AccountantReconciledInsurancePeriods = new List<string> { "2026-11" },
                Holidays = new List<HolidayCalendarItem>
                {
                    new() { Id = 1, HolidayDate = new DateTime(2026, 1, 1), HolidayName = "Tết Dương lịch", IsPaidHoliday = true, OtMultiplier = 3.0m },
                    new() { Id = 2, HolidayDate = new DateTime(2026, 4, 26), HolidayName = "Giỗ Tổ Hùng Vương (10/3 Âm lịch)", IsPaidHoliday = true, OtMultiplier = 3.0m },
                    new() { Id = 3, HolidayDate = new DateTime(2026, 4, 30), HolidayName = "Ngày Chiến thắng 30/4", IsPaidHoliday = true, OtMultiplier = 3.0m },
                    new() { Id = 4, HolidayDate = new DateTime(2026, 5, 1), HolidayName = "Ngày Quốc tế Lao động 1/5", IsPaidHoliday = true, OtMultiplier = 3.0m },
                    new() { Id = 5, HolidayDate = new DateTime(2026, 9, 2), HolidayName = "Quốc khánh nước CHXHCN Việt Nam 2/9", IsPaidHoliday = true, OtMultiplier = 3.0m }
                },
                PrintTemplates = new List<PrintTemplateItem>
                {
                    new() { TemplateCode = "CONTRACT", TemplateName = "Mẫu Hợp đồng Lao động & Phụ lục chuẩn", CompanyHeader = "CÔNG TY CỔ PHẦN CÔNG NGHỆ THĂNG LONG", LegalBasisText = "Căn cứ Bộ luật Lao động nước CHXHCN Việt Nam năm 2019 và Quy chế Quản trị Nhân sự Công ty;", FooterLeftTitle = "NGƯỜI LAO ĐỘNG", FooterRightTitle = "ĐẠI DIỆN NGƯỜI SỬ DỤNG LAO ĐỘNG" },
                    new() { TemplateCode = "DECISION", TemplateName = "Mẫu Quyết định Nhân sự - Lương - Phúc lợi", CompanyHeader = "CÔNG TY CỔ PHẦN CÔNG NGHỆ THĂNG LONG", LegalBasisText = "Căn cứ Điều lệ tổ chức hoạt động và Quy chế Tiền lương - Thưởng - Phúc lợi của Công ty;", FooterLeftTitle = "NƠI NHẬN & LƯU HỒ SƠ", FooterRightTitle = "TM. BAN LÃNH ĐẠO CÔNG TY" },
                    new() { TemplateCode = "OFFER", TemplateName = "Mẫu Thư mời nhận việc (Offer Letter)", CompanyHeader = "CÔNG TY CỔ PHẦN CÔNG NGHỆ THĂNG LONG", LegalBasisText = "Trân trọng thông báo kết quả trúng tuyển và gửi đề nghị giao kết hợp đồng lao động chính thức như sau:", FooterLeftTitle = "XÁC NHẬN CỦA ỨNG VIÊN", FooterRightTitle = "GIÁM ĐỐC NHÂN SỰ" },
                    new() { TemplateCode = "HANDOVER", TemplateName = "Mẫu Biên bản bàn giao & Tất toán nghỉ việc", CompanyHeader = "CÔNG TY CỔ PHẦN CÔNG NGHỆ THĂNG LONG", LegalBasisText = "Căn cứ quy định chấm dứt hợp đồng lao động, bàn giao công việc, tài sản và đối chiếu công nợ tài chính:", FooterLeftTitle = "NGƯỜI BÀN GIAO", FooterRightTitle = "XÁC NHẬN NHÂN SỰ & TÀI CHÍNH" }
                },
                OrgChangeHistory = new List<OrgHistoryItem>
                {
                    new() { Id = 1, DepartmentCode = "CTY-TL", DepartmentName = "Công ty Cổ phần Công nghệ Thăng Long", ChangeType = "Thành lập pháp nhân", ChangeSummary = "Khởi tạo đơn vị cấp 1 Trụ sở chính Vùng I (Hà Nội)", EffectiveDate = new DateTime(2020, 1, 1), ActorUsername = "admin", CreatedAt = new DateTime(2020, 1, 1) },
                    new() { Id = 2, DepartmentCode = "PB-KTPM", DepartmentName = "Phòng Kỹ thuật Phần mềm", ChangeType = "Thành lập phòng ban", ChangeSummary = "Thiết lập Phòng Kỹ thuật Phần mềm trực thuộc Khối Công nghệ & Sản phẩm (Mã TTCP: CC-TECH)", EffectiveDate = new DateTime(2021, 1, 1), ActorUsername = "gdnhansu", CreatedAt = new DateTime(2021, 1, 1) }
                },
                SalaryGrades = new List<SalaryGradeItem>
                {
                    new() { Id = 1, GradeCode = "Ngạch A", GradeName = "Ngạch Lãnh đạo Điều hành cấp cao", ApplicableGroup = "Tổng Giám đốc & Phó Tổng Giám đốc", Step1Salary = 50000000m, Step2Salary = 58000000m, Step3Salary = 65000000m, Step4Salary = 72000000m, Step5Salary = 80000000m },
                    new() { Id = 2, GradeCode = "Ngạch B", GradeName = "Ngạch Giám đốc Khối & Trưởng phòng", ApplicableGroup = "Giám đốc Nhân sự, Kế toán trưởng, Trưởng phòng", Step1Salary = 30000000m, Step2Salary = 35000000m, Step3Salary = 40000000m, Step4Salary = 45000000m, Step5Salary = 52000000m },
                    new() { Id = 3, GradeCode = "Ngạch C", GradeName = "Ngạch Kỹ sư & Chuyên viên cao cấp", ApplicableGroup = "Kỹ sư Phần mềm chính, Chuyên viên C&B chính", Step1Salary = 20000000m, Step2Salary = 23000000m, Step3Salary = 26000000m, Step4Salary = 30000000m, Step5Salary = 35000000m },
                    new() { Id = 4, GradeCode = "Ngạch D", GradeName = "Ngạch Chuyên viên & Kỹ sư tiêu chuẩn", ApplicableGroup = "Chuyên viên NS, QA, Kỹ sư phát triển", Step1Salary = 14000000m, Step2Salary = 16000000m, Step3Salary = 18000000m, Step4Salary = 20500000m, Step5Salary = 23000000m },
                    new() { Id = 5, GradeCode = "Ngạch E", GradeName = "Ngạch Nhân viên nghiệp vụ", ApplicableGroup = "Nhân viên hành chính, Hỗ trợ vận hành", Step1Salary = 9000000m, Step2Salary = 10500000m, Step3Salary = 12000000m, Step4Salary = 13500000m, Step5Salary = 15000000m },
                    new() { Id = 6, GradeCode = "Ngạch F", GradeName = "Ngạch Tập sự & Hỗ trợ cơ sở", ApplicableGroup = "Cộng tác viên, Tập sự đào tạo nghề", Step1Salary = 6000000m, Step2Salary = 7000000m, Step3Salary = 8000000m, Step4Salary = 9000000m, Step5Salary = 10000000m }
                },
                QuotaProposals = new List<QuotaAdjustmentProposalItem>
                {
                    new() { Id = 1, ProposalCode = "DB-2026-01", DepartmentId = 4, DepartmentName = "Phòng Kỹ thuật Phần mềm", PositionId = 7, PositionTitle = "Kỹ sư Phát triển Phần mềm", CurrentLimit = 4, ProposedLimit = 6, Reason = "Mở rộng đội ngũ triển khai nền tảng chuyển đổi số doanh nghiệp năm 2027", ProposedBy = "Trần Quốc Bảo", HrDirectorComment = "Phù hợp kế hoạch nhân lực Khối Công nghệ", Status = "PendingBoard", CreatedAt = DateTime.Now.AddDays(-2) }
                },
                EmployeeWorkHistory = new List<EmployeeWorkHistoryItem>
                {
                    new() { Id = 1, EmployeeId = 7, EffectiveDate = new DateTime(2023, 1, 2), EventType = "Tiếp nhận chính thức", DepartmentName = "Phòng Kỹ thuật Phần mềm", PositionTitle = "Kỹ sư Phát triển Phần mềm", SalaryGradeStep = "Ngạch C - Bậc 1", OfficialSalary = 22000000m, ReferenceCode = "HD-2023-007A", Note = "Ký HĐLĐ xác định thời hạn lần 1" },
                    new() { Id = 2, EmployeeId = 7, EffectiveDate = new DateTime(2025, 1, 2), EventType = "Tái ký hợp đồng & Nâng bậc", DepartmentName = "Phòng Kỹ thuật Phần mềm", PositionTitle = "Kỹ sư Phát triển Phần mềm", SalaryGradeStep = "Ngạch C - Bậc 2", OfficialSalary = 24000000m, ReferenceCode = "HD-2025-007B", Note = "Ký HĐLĐ xác định thời hạn lần 2" },
                    new() { Id = 3, EmployeeId = 7, EffectiveDate = new DateTime(2026, 11, 16), EventType = "Quyết định nâng bậc lương", DepartmentName = "Phòng Kỹ thuật Phần mềm", PositionTitle = "Kỹ sư Phát triển Phần mềm", SalaryGradeStep = "Ngạch C - Bậc 3", OfficialSalary = 26000000m, ReferenceCode = "QD-2026-011", Note = "Đạt xếp loại hiệu suất KPI hạng A" }
                },
                TaxBrackets = new List<TaxBracketConfigItem>
                {
                    new() { BracketNumber = 1, LowerBound = 0m, UpperBound = 10000000m, TaxRatePercent = 5m },
                    new() { BracketNumber = 2, LowerBound = 10000000m, UpperBound = 30000000m, TaxRatePercent = 10m },
                    new() { BracketNumber = 3, LowerBound = 30000000m, UpperBound = 60000000m, TaxRatePercent = 20m },
                    new() { BracketNumber = 4, LowerBound = 60000000m, UpperBound = 100000000m, TaxRatePercent = 30m },
                    new() { BracketNumber = 5, LowerBound = 100000000m, UpperBound = null, TaxRatePercent = 35m }
                },
                MonthlyPayrollInputs = new List<MonthlyVariableInputItem>
                {
                    new() { Id = 1, EmployeeId = 7, PeriodMonth = 11, PeriodYear = 2026, VariableAllowance = 800000m, PeriodBonus = 1000000m, AdvanceAmount = 500000m, ResponsibilityDeduction = 0m, Note = "Phụ cấp dự án trực hệ thống & khấu trừ tạm ứng công tác", UpdatedBy = "tienluong" }
                },
                Criterias = new List<EvaluationCriteriaItem>
                {
                    new() { Id = 1, Code = "KPI-01", Name = "Hoàn thành tiến độ và chất lượng công việc chuyên môn", TargetGroup = "Toàn công ty", WeightPercent = 50, Description = "Đánh giá tỷ lệ hoàn thành mục tiêu tháng/quý đúng hạn và đạt chuẩn chất lượng" },
                    new() { Id = 2, Code = "KPI-02", Name = "Tuân thủ kỷ luật lao động và chuyên cần", TargetGroup = "Toàn công ty", WeightPercent = 25, Description = "Đi làm đúng giờ, tuân thủ quy trình báo cáo và bảo mật thông tin" },
                    new() { Id = 3, Code = "KPI-03", Name = "Phối hợp đội nhóm và sáng kiến cải tiến", TargetGroup = "Toàn công ty", WeightPercent = 25, Description = "Hỗ trợ đồng nghiệp và đóng góp sáng kiến tối ưu quy trình" }
                },
                Trainings = new List<TrainingCourseItem>
                {
                    new()
                    {
                        Id = 1,
                        CourseCode = "DT-2026-01",
                        CourseName = "Đào tạo Hội nhập Nhân sự mới & An toàn dữ liệu cá nhân",
                        Trainer = "Phòng Hành chính - Nhân sự",
                        BudgetAmount = 12000000m,
                        StartDate = new DateTime(2026, 12, 1),
                        EndDate = new DateTime(2026, 12, 5),
                        ApprovalStatus = "Approved",
                        Status = "Đã hoàn thành",
                        Enrollments = new List<TrainingEnrollmentItem>
                        {
                            new() { EmployeeId = 8, EmployeeName = "Bùi Quang Huy", AttendancePercent = 100m, ExamScore = 92m, CompletionStatus = "Đạt", CertificateIssued = true },
                            new() { EmployeeId = 10, EmployeeName = "Phan Gia Khánh", AttendancePercent = 100m, ExamScore = 88m, CompletionStatus = "Đạt", CertificateIssued = true }
                        }
                    },
                    new()
                    {
                        Id = 2,
                        CourseCode = "DT-2026-02",
                        CourseName = "Kỹ năng Quản trị Hiệu suất KPI/OKR dành cho Quản lý cấp trung",
                        Trainer = "Giám đốc Nhân sự",
                        BudgetAmount = 25000000m,
                        StartDate = new DateTime(2026, 12, 15),
                        EndDate = new DateTime(2026, 12, 20),
                        ApprovalStatus = "Approved",
                        Status = "Đang triển khai",
                        Enrollments = new List<TrainingEnrollmentItem>
                        {
                            new() { EmployeeId = 6, EmployeeName = "Trần Quốc Bảo", AttendancePercent = 95m, CompletionStatus = "Đang học", CertificateIssued = false }
                        }
                    }
                },
                Certificates = new List<CertificateItem>
                {
                    new() { Id = 1, EmployeeId = 6, EmployeeName = "Trần Quốc Bảo", CertificateName = "Chứng chỉ Kiến trúc sư Phần mềm Cloud Azure", IssuedBy = "Microsoft", IssuedDate = new DateTime(2026, 6, 15), VerificationStatus = "Verified" },
                    new() { Id = 2, EmployeeId = 7, EmployeeName = "Lê Hoàng Nam", CertificateName = "Chứng chỉ Bảo mật Dữ liệu Doanh nghiệp ISO 27001", IssuedBy = "TÜV Rheinland", IssuedDate = new DateTime(2026, 9, 10), VerificationStatus = "Verified" },
                    new() { Id = 3, EmployeeId = 8, EmployeeName = "Bùi Quang Huy", CertificateName = "Chứng nhận hoàn thành Đào tạo Hội nhập & An toàn dữ liệu", IssuedBy = "Công ty CP Công nghệ Thăng Long", IssuedDate = new DateTime(2026, 12, 5), CourseCode = "DT-2026-01", VerificationStatus = "Verified" }
                },
                InsuranceClaims = new List<InsuranceClaimItem>
                {
                    new() { Id = 1, EmployeeId = 9, EmployeeName = "Đặng Thu Thảo", SocialInsuranceNumber = "0123456709", RegimeType = "Thai sản", FromDate = new DateTime(2026, 12, 1), ToDate = new DateTime(2026, 12, 31), Days = 26, BaseInsuranceSalary = 20000000m, AllowanceAmount = 20000000m, ReconciledByAccountant = true, Status = "Đã đối soát thanh toán" }
                },
                Tickets = new List<SupportTicketItem>
                {
                    new()
                    {
                        Id = 1,
                        TicketCode = "TK-2026-001",
                        CreatedByUsername = "nhanvien1",
                        CreatedByName = "Lê Hoàng Nam",
                        Category = "Chấm công & Thiết bị",
                        Priority = "Cao",
                        Subject = "Xin đồng bộ lại vân tay máy chấm công tầng 3",
                        Content = "Sáng ngày 10/12 máy vân tay sảnh A báo mờ, nhờ bộ phận kỹ thuật kiểm tra giúp.",
                        Status = "Đã giải quyết",
                        AdminReply = "Đã đồng bộ lại mẫu sinh trắc học lên thiết bị sảnh A.",
                        Messages = new List<SupportTicketMessageItem>
                        {
                            new() { SenderName = "Lê Hoàng Nam", SenderRole = "Nhân viên", MessageText = "Sáng ngày 10/12 máy vân tay sảnh A báo mờ, nhờ bộ phận kỹ thuật kiểm tra giúp.", SentAt = DateTime.Now.AddDays(-3) },
                            new() { SenderName = "Quản trị viên Hệ thống", SenderRole = "Quản trị kỹ thuật", MessageText = "Đã đồng bộ lại mẫu sinh trắc học lên thiết bị sảnh A, bạn kiểm tra lại nhé.", SentAt = DateTime.Now.AddDays(-2) }
                        },
                        CreatedAt = DateTime.Now.AddDays(-3),
                        UpdatedAt = DateTime.Now.AddDays(-2)
                    }
                },
                Policies = new List<CompanyPolicyDocumentItem>
                {
                    new() { Id = 1, DocCode = "NQ-LD-2026", Title = "Nội quy Lao động Công ty Cổ phần Công nghệ Thăng Long", Category = "Nội quy lao động", EffectiveDate = new DateTime(2026, 1, 1), Summary = "Quy định thời giờ làm việc, thời giờ nghỉ ngơi, trật tự tại nơi làm việc và kỷ luật lao động.", FullContent = "Điều 1: Thời giờ làm việc chuẩn 08 giờ/ngày từ Thứ Hai đến Thứ Bảy. Giờ hành chính từ 08:00 đến 17:00 (nghỉ trưa 12:00 - 13:00). Điều 2: Người lao động có đủ 12 tháng làm việc được nghỉ phép năm hưởng nguyên lương 12 ngày, cứ đủ 05 năm thâm niên được cộng thêm 01 ngày phép. Phép tồn năm trước được sử dụng đến hết ngày 31/03 năm kế tiếp." },
                    new() { Id = 2, DocCode = "QC-TL-2026", Title = "Quy chế Tiền lương, Thưởng KPI và Phúc lợi năm 2026", Category = "Quy chế tiền lương", EffectiveDate = new DateTime(2026, 1, 1), Summary = "Quy định hệ thống thang bảng lương 6 ngạch (A-F), phụ cấp, làm thêm giờ, trích nộp BHXH và thuế TNCN.", FullContent = "Điều 1: Lương thử việc tối thiểu bằng 85% mức lương chính thức của vị trí tuyển dụng. Điều 2: Làm thêm giờ ngày thường hưởng 150%, ngày nghỉ hàng tuần hưởng 200%, ngày lễ tết hưởng 300%; ca đêm được hưởng thêm phụ cấp tối thiểu 30% đơn giá giờ. Điều 3: Lương hiệu quả gắn với xếp loại KPI định kỳ (Hạng A: 120%, Hạng B: 100%, Hạng C: 85%, Hạng D: 0%)." },
                    new() { Id = 3, DocCode = "QC-BM-2026", Title = "Quy định Bảo vệ Dữ liệu cá nhân Người lao động", Category = "Chính sách bảo mật", EffectiveDate = new DateTime(2026, 1, 1), Summary = "Quy định mã hóa dữ liệu định danh và tài khoản ngân hàng theo Nghị định 13/2023/NĐ-CP.", FullContent = "Toàn bộ số Căn cước công dân, Số tài khoản ngân hàng và thông tin thu nhập cá nhân được mã hóa chuẩn AES-256 trên cơ sở dữ liệu và phân quyền nghiêm ngặt theo phạm vi trách nhiệm công việc." }
                },
                Notifications = new List<NotificationItem>
                {
                    new() { Id = 1, RecipientRoleOrUsername = "nhansu", Channel = "Email & Push", Subject = "Hệ thống HRMS đã sẵn sàng hoạt động", Message = "Dữ liệu 12 phân hệ nghiệp vụ nhân sự, chấm công, tiền lương, thuế và bảo hiểm đã được khởi tạo đầy đủ.", DeliveryStatus = "Sent", CreatedAt = DateTime.Now.AddHours(-2) }
                }
            };
        }

        private void EnsureInitialized()
        {
            lock (_lock)
            {
                if (File.Exists(_filePath)) return;
                var seed = CreateDefaultSeed();
                File.WriteAllText(_filePath, JsonSerializer.Serialize(seed, JsonOpts));
            }
        }

        public SystemStoreData Read()
        {
            lock (_lock)
            {
                if (!File.Exists(_filePath))
                {
                    EnsureInitialized();
                }
                string json = File.ReadAllText(_filePath);
                var data = JsonSerializer.Deserialize<SystemStoreData>(json) ?? CreateDefaultSeed();
                EnsureDefaultsPopulated(data);
                return data;
            }
        }

        public void Update(Action<SystemStoreData> mutator)
        {
            lock (_lock)
            {
                if (!File.Exists(_filePath))
                {
                    EnsureInitialized();
                }
                string json = File.ReadAllText(_filePath);
                var data = JsonSerializer.Deserialize<SystemStoreData>(json) ?? CreateDefaultSeed();
                EnsureDefaultsPopulated(data);
                mutator(data);
                File.WriteAllText(_filePath, JsonSerializer.Serialize(data, JsonOpts));
            }
        }

        public void OverwriteRawJson(string rawJson)
        {
            lock (_lock)
            {
                var parsed = JsonSerializer.Deserialize<SystemStoreData>(rawJson)
                    ?? throw new InvalidOperationException("Tệp cấu hình JSON không hợp lệ.");
                EnsureDefaultsPopulated(parsed);
                File.WriteAllText(_filePath, JsonSerializer.Serialize(parsed, JsonOpts));
            }
        }

        private static void EnsureDefaultsPopulated(SystemStoreData data)
        {
            var seed = CreateDefaultSeed();
            if (data.TaxBrackets.Count == 0) data.TaxBrackets = seed.TaxBrackets;
            if (data.Holidays.Count == 0) data.Holidays = seed.Holidays;
            if (data.PrintTemplates.Count == 0) data.PrintTemplates = seed.PrintTemplates;
            if (data.SalaryGrades.Count == 0) data.SalaryGrades = seed.SalaryGrades;
            if (data.Policies.Count == 0) data.Policies = seed.Policies;
        }
    }
}
