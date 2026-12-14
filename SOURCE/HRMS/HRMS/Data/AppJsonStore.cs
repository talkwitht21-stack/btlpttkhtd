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

        public AppJsonStore(IWebHostEnvironment env)
        {
            string dir = Path.Combine(env.ContentRootPath, "App_Data");
            Directory.CreateDirectory(dir);
            _filePath = Path.Combine(dir, "system_store.json");
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            lock (_lock)
            {
                if (File.Exists(_filePath)) return;

                var seed = new SystemStoreData
                {
                    FinalizedInsurancePeriods = new List<string> { "2026-11" },
                    Criterias = new List<EvaluationCriteriaItem>
                    {
                        new() { Id = 1, Code = "KPI-01", Name = "Hoàn thành tiến độ và chất lượng công việc", TargetGroup = "Toàn công ty", WeightPercent = 50, Description = "Đánh giá tỷ lệ hoàn thành mục tiêu tháng/quý đúng hạn" },
                        new() { Id = 2, Code = "KPI-02", Name = "Tuân thủ kỷ luật lao động và chuyên cần", TargetGroup = "Toàn công ty", WeightPercent = 25, Description = "Đi làm đúng giờ, tuân thủ quy trình phê duyệt nội bộ" },
                        new() { Id = 3, Code = "KPI-03", Name = "Phối hợp đội nhóm và sáng kiến cải tiến", TargetGroup = "Toàn công ty", WeightPercent = 25, Description = "Hỗ trợ đồng nghiệp và đóng góp cải tiến nghiệp vụ" }
                    },
                    Trainings = new List<TrainingCourseItem>
                    {
                        new() { Id = 1, CourseCode = "DT-2026-01", CourseName = "Đào tạo Hội nhập Nhân sự mới & An toàn thông tin NĐ 13/2023", Trainer = "Phòng Hành chính - Nhân sự", StartDate = new DateTime(2026, 12, 1), EndDate = new DateTime(2026, 12, 5), Status = "Đã hoàn thành" },
                        new() { Id = 2, CourseCode = "DT-2026-02", CourseName = "Kỹ năng Quản trị Hiệu suất KPI/OKR dành cho Quản lý cấp trung", Trainer = "Giám đốc Nhân sự", StartDate = new DateTime(2026, 12, 15), EndDate = new DateTime(2026, 12, 20), Status = "Đang triển khai" }
                    },
                    Certificates = new List<CertificateItem>
                    {
                        new() { Id = 1, EmployeeId = 6, EmployeeName = "Trần Quốc Bảo", CertificateName = "Chứng chỉ Kiến trúc sư Phần mềm Cloud Azure", IssuedBy = "Microsoft", IssuedDate = new DateTime(2026, 6, 15) },
                        new() { Id = 2, EmployeeId = 7, EmployeeName = "Lê Hoàng Nam", CertificateName = "Chứng chỉ Bảo mật Dữ liệu Doanh nghiệp ISO 27001", IssuedBy = "TÜV Rheinland", IssuedDate = new DateTime(2026, 9, 10) }
                    },
                    InsuranceClaims = new List<InsuranceClaimItem>
                    {
                        new() { Id = 1, EmployeeId = 9, EmployeeName = "Đặng Thu Thảo", RegimeType = "Thai sản", FromDate = new DateTime(2026, 12, 1), ToDate = new DateTime(2026, 12, 31), Days = 26, AllowanceAmount = 14000000m, Status = "Đã duyệt hồ sơ BHXH" }
                    },
                    Tickets = new List<SupportTicketItem>
                    {
                        new() { Id = 1, TicketCode = "TK-2026-001", CreatedByUsername = "nhanvien1", CreatedByName = "Lê Hoàng Nam", Category = "Chấm công & Thiết bị", Subject = "Xin đồng bộ lại vân tay máy chấm công tầng 3", Content = "Sáng ngày 10/12 máy vân tay sảnh A báo mờ, nhờ IT kiểm tra giúp.", Status = "Đã giải quyết", AdminReply = "Đã đồng bộ lại mẫu sinh trắc học lên thiết bị sảnh A.", CreatedAt = DateTime.Now.AddDays(-3), UpdatedAt = DateTime.Now.AddDays(-2) }
                    },
                    Notifications = new List<NotificationItem>
                    {
                        new() { Id = 1, RecipientRoleOrUsername = "nhansu", Channel = "Email & Push", Subject = "Hệ thống HRMS đã sẵn sàng hoạt động", Message = "Dữ liệu các phân hệ nghiệp vụ nhân sự và tiền lương đã được khởi tạo đầy đủ.", DeliveryStatus = "Sent", CreatedAt = DateTime.Now.AddHours(-2) }
                    }
                };

                File.WriteAllText(_filePath, JsonSerializer.Serialize(seed, JsonOpts));
            }
        }

        public SystemStoreData Read()
        {
            lock (_lock)
            {
                string json = File.ReadAllText(_filePath);
                return JsonSerializer.Deserialize<SystemStoreData>(json) ?? new SystemStoreData();
            }
        }

        public void Update(Action<SystemStoreData> mutator)
        {
            lock (_lock)
            {
                string json = File.ReadAllText(_filePath);
                var data = JsonSerializer.Deserialize<SystemStoreData>(json) ?? new SystemStoreData();
                mutator(data);
                File.WriteAllText(_filePath, JsonSerializer.Serialize(data, JsonOpts));
            }
        }
    }
}
