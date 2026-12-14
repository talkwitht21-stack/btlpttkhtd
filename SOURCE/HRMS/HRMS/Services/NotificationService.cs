using HRMS.Data;
using HRMS.ViewModels;

namespace HRMS.Services
{
    /// <summary>
    /// Dịch vụ Thư điện tử &amp; Thông báo đẩy nội bộ.
    /// Hỗ trợ cơ chế Hàng đợi gửi lại (Retry Queue) khi dịch vụ tạm gián đoạn để giao dịch chính vẫn hoàn tất an toàn.
    /// </summary>
    public class NotificationService
    {
        private readonly AppJsonStore _store;
        private readonly AuditService _audit;

        public NotificationService(AppJsonStore store, AuditService audit)
        {
            _store = store;
            _audit = audit;
        }

        /// <summary>
        /// Gửi thông báo tới người dùng hoặc vai trò. Trả về true nếu gửi tức thời, false nếu đưa vào Retry Queue.
        /// </summary>
        public async Task<bool> SendAsync(string recipientRoleOrUsername, string subject, string message)
        {
            bool simulatedOutage = _store.Read().Parameters.SimulateNotificationFailure;
            string deliveryStatus = simulatedOutage ? "RetryQueue" : "Sent";

            _store.Update(data =>
            {
                int nextId = data.Notifications.Count == 0 ? 1 : data.Notifications.Max(n => n.Id) + 1;
                data.Notifications.Insert(0, new NotificationItem
                {
                    Id = nextId,
                    RecipientRoleOrUsername = recipientRoleOrUsername,
                    Channel = "Email & Push",
                    Subject = subject,
                    Message = message,
                    DeliveryStatus = deliveryStatus,
                    IsRead = false,
                    CreatedAt = DateTime.Now
                });
            });

            if (simulatedOutage)
            {
                await _audit.LogAsync(
                    "NOTIFICATION_RETRY_QUEUE",
                    "NotificationService",
                    recipientRoleOrUsername,
                    null,
                    $"Dịch vụ gửi thông báo tạm gián đoạn; đã xếp hàng đợi gửi lại: {subject}");
                return false;
            }

            return true;
        }

        public int ProcessRetryQueue()
        {
            int retried = 0;
            _store.Update(data =>
            {
                foreach (var item in data.Notifications.Where(n => n.DeliveryStatus == "RetryQueue"))
                {
                    item.DeliveryStatus = "Sent";
                    retried++;
                }
            });
            return retried;
        }
    }
}
