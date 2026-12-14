using HRMS.Controllers;
using HRMS.Data;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Services
{
    /// <summary>
    /// Tác vụ nền lập lịch định kỳ tự động của hệ thống (6 nhóm tác vụ):
    /// 1. Quét hợp đồng sắp hết hạn (<= 30 ngày cho HĐ XĐTH, <= 15 ngày cho HĐ thử việc) &amp; đánh dấu HĐ đã hết hạn.
    /// 2. Quét thẻ BHYT sắp/đã hết hạn trong 30 ngày &amp; nhắc lập dự thảo biến động BHXH hàng tháng.
    /// 3. Tự động đồng bộ các Quyết định nhân sự đã phê duyệt đến Ngày hiệu lực lên Hồ sơ NV.
    /// 4. Tự động hủy phép tồn năm trước quá hạn sau Quý I (từ tháng 04 trở đi).
    /// 5. Tự động chuyển cấp đơn từ chờ duyệt quá hạn 48 giờ lên Giám đốc Nhân sự.
    /// 6. Khóa tự động tài khoản nhân sự nghỉ việc đến hạn 24:00, gửi lại hàng đợi thông báo &amp; sao lưu snapshot JSON khi bật lịch.
    /// </summary>
    public class ScheduledJobsService : BackgroundService
    {
        private readonly IServiceProvider _services;

        public ScheduledJobsService(IServiceProvider services)
        {
            _services = services;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(30), stoppingToken);
                    await RunAllJobsOnceAsync(_services);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
                catch
                {
                    // Bảo toàn tiến trình nền không bị dừng khi có lỗi tạm thời
                }
            }
        }

        public static async Task<string> RunAllJobsOnceAsync(IServiceProvider rootServices)
        {
            using var scope = rootServices.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var store = scope.ServiceProvider.GetRequiredService<AppJsonStore>();
            var notify = scope.ServiceProvider.GetRequiredService<NotificationService>();
            var audit = scope.ServiceProvider.GetRequiredService<AuditService>();
            var env = scope.ServiceProvider.GetRequiredService<IWebHostEnvironment>();

            DateTime today = DateTime.Today;
            DateTime now = DateTime.Now;

            // 1. Quét HĐLĐ sắp hết hạn & hết hạn
            var activeContracts = await db.LaborContracts
                .Include(c => c.Employee)
                .Where(c => (c.ContractStatus == "Active" || c.ContractStatus == "ExpiringSoon") && c.EndDate.HasValue)
                .ToListAsync();

            int expiringCount = 0;
            foreach (var contract in activeContracts)
            {
                double daysLeft = (contract.EndDate!.Value.Date - today).TotalDays;
                int threshold = contract.ContractType == "Probation" ? 15 : 30;
                if (daysLeft >= 0 && daysLeft <= threshold)
                {
                    contract.IsExpiringSoon = true;
                    contract.ContractStatus = "ExpiringSoon";
                    expiringCount++;
                }
                else if (daysLeft < 0)
                {
                    contract.ContractStatus = "Expired";
                    contract.IsExpiringSoon = false;
                }
            }

            // 2. Quét thẻ BHYT sắp/đã hết hạn trong 30 ngày
            DateTime cardCutoff = today.AddDays(30);
            int expiringCards = await db.InsuranceProfiles
                .CountAsync(p => p.CardExpiryDate.HasValue && p.CardExpiryDate.Value <= cardCutoff);

            // 3. Tự động áp dụng Quyết định nhân sự đã phê duyệt đến Ngày hiệu lực
            var dueDecisions = await db.RewardDisciplines
                .Where(d => d.DecisionStatus == "Approved" && !d.IsAppliedToProfile && d.EffectiveDate <= today)
                .ToListAsync();
            int appliedDecisions = 0;
            foreach (var dec in dueDecisions)
            {
                await DecisionsController.ApplyDecisionToProfileAsync(db, store, dec);
                appliedDecisions++;
            }

            // 4. Sau Quý I (tháng > 3), tự động tất toán hủy phép tồn năm trước chưa sử dụng
            int expiredCarryOverCount = 0;
            if (today.Month > 3)
            {
                var carryEmps = await db.Employees.Where(e => e.CarryOverLeaveDays > 0).ToListAsync();
                foreach (var e in carryEmps)
                {
                    e.CarryOverLeaveDays = 0m;
                    expiredCarryOverCount++;
                }
            }

            // 5. Vô hiệu hóa tài khoản nhân sự nghỉ việc đã đến hạn 24:00
            var dueAccounts = await db.UserAccounts
                .Where(u => u.AccountStatus == "Active" && u.ScheduledLockAt.HasValue && u.ScheduledLockAt.Value <= now)
                .ToListAsync();

            foreach (var acc in dueAccounts)
            {
                acc.AccountStatus = "Inactive";
            }

            // 6. Chuyển cấp đơn từ chờ duyệt quá 48 giờ lên Giám đốc Nhân sự
            DateTime overdueCutoff = now.AddHours(-48);
            var overdueLeaves = await db.LeaveRequests
                .Where(l => l.RequestType != "Resignation" && l.RequestStatus == "Pending" && l.CreatedAt <= overdueCutoff)
                .ToListAsync();

            int escalatedCount = 0;
            foreach (var leave in overdueLeaves)
            {
                leave.RequestStatus = "PendingHrDirector";
                escalatedCount++;
            }

            await db.SaveChangesAsync();

            if (expiringCount > 0)
            {
                await notify.SendAsync("nhansu",
                    $"Cảnh báo {expiringCount} hợp đồng lao động sắp hết hạn",
                    $"Hệ thống quét định kỳ phát hiện {expiringCount} HĐLĐ còn thời hạn <= 15/30 ngày cần đánh giá tái ký.");
                await notify.SendAsync("gdnhansu",
                    $"Tổng hợp {expiringCount} hợp đồng sắp hết hạn",
                    $"Vui lòng kiểm tra phân hệ Hợp đồng lao động để phê duyệt gia hạn đúng Bộ luật Lao động 2019.");
            }

            if (expiringCards > 0)
            {
                await notify.SendAsync("tienluong",
                    $"Cảnh báo {expiringCards} thẻ BHYT sắp hết hạn / cần gia hạn",
                    $"Có {expiringCards} hồ sơ thẻ BHYT đến hạn trong vòng 30 ngày tới tại mục Sổ BHXH & Thẻ BHYT.");
            }

            int retried = notify.ProcessRetryQueue();

            // Sao lưu cấu hình JSON định kỳ nếu bật lịch sao lưu tự động
            var rules = store.Read().RoundingConfig;
            bool autoBackedUp = false;
            if (rules.AutoBackupEnabled && (!rules.LastAutoBackupAt.HasValue || rules.LastAutoBackupAt.Value.Date < today))
            {
                string backupDir = Path.Combine(env.ContentRootPath, "App_Data", "Backups");
                Directory.CreateDirectory(backupDir);
                string snapPath = Path.Combine(backupDir, $"HRMS_AutoBackup_{now:yyyyMMdd_HHmm}.json");
                if (File.Exists(store.FilePath))
                {
                    File.Copy(store.FilePath, snapPath, true);
                    store.Update(d => d.RoundingConfig.LastAutoBackupAt = now);
                    autoBackedUp = true;
                }
            }

            string summary =
                $"Quét HĐ sắp hết hạn: {expiringCount}; Thẻ BHYT sắp hết hạn: {expiringCards}; " +
                $"Áp dụng QĐ đến hiệu lực: {appliedDecisions}; Hủy phép tồn Q1: {expiredCarryOverCount}; " +
                $"Khóa TK nghỉ việc: {dueAccounts.Count}; Chuyển cấp đơn >48h: {escalatedCount}; " +
                $"Gửi lại thông báo: {retried}; Sao lưu tự động: {(autoBackedUp ? "Có" : "Đã cập nhật trong ngày")}.";

            await audit.LogAsync("SCHEDULED_JOBS_RUN", "SystemJobs", today.ToString("yyyy-MM-dd"), null, summary);
            return summary;
        }
    }
}
