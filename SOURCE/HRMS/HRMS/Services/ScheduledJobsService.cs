using HRMS.Data;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Services
{
    /// <summary>
    /// Tác vụ nền lập lịch định kỳ tự động của hệ thống:
    /// 1. Quét hợp đồng sắp hết hạn (<= 30 ngày cho HĐ XĐTH, <= 15 ngày cho HĐ thử việc).
    /// 2. Khóa tự động tài khoản nhân sự đã nghỉ việc tới hạn 24:00 ngày làm việc cuối.
    /// 3. Tự động chuyển cấp duyệt đơn từ quá hạn 48 giờ lên Giám đốc Nhân sự.
    /// 4. Xử lý hàng đợi gửi lại thông báo.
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
            var notify = scope.ServiceProvider.GetRequiredService<NotificationService>();
            var audit = scope.ServiceProvider.GetRequiredService<AuditService>();

            DateTime today = DateTime.Today;
            DateTime now = DateTime.Now;

            // 1. Quét HĐLĐ sắp hết hạn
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

            // 2. Vô hiệu hóa tài khoản nhân sự nghỉ việc đã đến hạn 24:00
            var dueAccounts = await db.UserAccounts
                .Where(u => u.AccountStatus == "Active" && u.ScheduledLockAt.HasValue && u.ScheduledLockAt.Value <= now)
                .ToListAsync();

            foreach (var acc in dueAccounts)
            {
                acc.AccountStatus = "Inactive";
            }

            // 3. Chuyển cấp đơn từ chờ duyệt quá 48 giờ lên Giám đốc Nhân sự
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

            int retried = notify.ProcessRetryQueue();
            string summary = $"Quét HĐ sắp hết hạn: {expiringCount}; Khóa tài khoản nghỉ việc đến hạn: {dueAccounts.Count}; Chuyển cấp đơn quá 48h: {escalatedCount}; Gửi lại thông báo hàng đợi: {retried}.";

            await audit.LogAsync("SCHEDULED_JOBS_RUN", "SystemJobs", today.ToString("yyyy-MM-dd"), null, summary);
            return summary;
        }
    }
}
