using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Controllers
{
    /// <summary>Hướng dẫn sử dụng, nội quy quy chế, gửi và theo dõi yêu cầu hỗ trợ kỹ thuật.</summary>
    [HasPermission(HrmsModules.Help, "View")]
    public class HelpController : Controller
    {
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public HelpController(AppJsonStore store, ScopeService scope, AuditService audit, NotificationService notify)
        {
            _store = store;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        public IActionResult Guide() => View();

        public IActionResult Tickets()
        {
            var all = _store.Read().Tickets;
            bool isAdmin = _scope.IsSysAdmin;
            ViewBag.IsAdmin = isAdmin;
            return View(isAdmin ? all : all.Where(t => t.CreatedByUsername == _scope.CurrentUsername).ToList());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Help, "Create")]
        public async Task<IActionResult> CreateTicket(string category, string subject, string content)
        {
            if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(content))
            {
                TempData["Error"] = "Vui lòng nhập tiêu đề và nội dung yêu cầu hỗ trợ.";
                return RedirectToAction(nameof(Tickets));
            }

            string code = "";
            _store.Update(d =>
            {
                int id = d.Tickets.Count == 0 ? 1 : d.Tickets.Max(t => t.Id) + 1;
                code = $"TK-{DateTime.Today.Year}-{id:D3}";
                d.Tickets.Insert(0, new SupportTicketItem
                {
                    Id = id, TicketCode = code,
                    CreatedByUsername = _scope.CurrentUsername,
                    CreatedByName = User.FindFirst("FullName")?.Value ?? _scope.CurrentUsername,
                    Category = category, Subject = subject.Trim(), Content = content.Trim()
                });
            });
            await _audit.LogAsync("TICKET_CREATE", "SupportTickets", code, null, subject);
            await _notify.SendAsync("admin", $"Yêu cầu hỗ trợ mới {code}", subject);
            TempData["Success"] = $"Đã gửi yêu cầu hỗ trợ {code}.";
            return RedirectToAction(nameof(Tickets));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Help, "Edit")]
        public async Task<IActionResult> ReplyTicket(int id, string status, string? reply)
        {
            _store.Update(d =>
            {
                var t = d.Tickets.FirstOrDefault(x => x.Id == id);
                if (t != null) { t.Status = status; t.AdminReply = reply; t.UpdatedAt = DateTime.Now; }
            });
            await _audit.LogAsync("TICKET_REPLY", "SupportTickets", id.ToString(), null, status);
            TempData["Success"] = "Đã cập nhật tiến độ xử lý yêu cầu hỗ trợ.";
            return RedirectToAction(nameof(Tickets));
        }
    }
}
