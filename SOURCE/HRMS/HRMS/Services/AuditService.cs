using System.Security.Claims;
using HRMS.Data;
using HRMS.Models;

namespace HRMS.Services
{
    /// <summary>
    /// Dịch vụ ghi nhật ký kiểm toán bất biến toàn hệ thống (Append-only).
    /// Tự động thu thập AccountId từ phiên đăng nhập và địa chỉ IP của máy trạm.
    /// </summary>
    public class AuditService
    {
        private readonly AppDbContext _db;
        private readonly IHttpContextAccessor _http;

        public AuditService(AppDbContext db, IHttpContextAccessor http)
        {
            _db = db;
            _http = http;
        }

        public async Task LogAsync(
            string actionName,
            string targetTable,
            string recordKey,
            string? oldValue = null,
            string? newValue = null,
            int? explicitAccountId = null)
        {
            int? accId = explicitAccountId;
            if (!accId.HasValue)
            {
                string? idClaim = _http.HttpContext?.User?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (int.TryParse(idClaim, out int parsed))
                {
                    accId = parsed;
                }
            }

            string ip = _http.HttpContext?.Connection?.RemoteIpAddress?.ToString() ?? "127.0.0.1";

            _db.AuditLogs.Add(new AuditLog
            {
                AccountId = accId,
                ActionName = actionName,
                TargetTable = targetTable,
                RecordKey = recordKey,
                OldValue = oldValue,
                NewValue = newValue,
                IpAddress = ip,
                CreatedAt = DateTime.Now
            });

            await _db.SaveChangesAsync();
        }
    }
}
