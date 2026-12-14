using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace HRMS.Controllers
{
    /// <summary>
    /// Phân hệ Trợ giúp người dùng:
    /// Tra cứu Hướng dẫn sử dụng theo vai trò, Tra cứu Kho văn bản Nội quy &amp; Quy chế,
    /// và Gửi / Trao đổi hai chiều / Đóng Yêu cầu hỗ trợ kỹ thuật.
    /// </summary>
    [HasPermission(HrmsModules.Help, "View")]
    public class HelpController : Controller
    {
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public HelpController(
            AppJsonStore store,
            ScopeService scope,
            AuditService audit,
            NotificationService notify,
            IWebHostEnvironment env)
        {
            _store = store;
            _scope = scope;
            _audit = audit;
            _notify = notify;
            _env = env;
        }

        public IActionResult Guide(string? search, string? roleFilter)
        {
            ViewBag.Search = search?.Trim() ?? "";
            ViewBag.RoleFilter = roleFilter?.Trim() ?? "";
            return View();
        }

        [HttpGet]
        public IActionResult Policies(string? search, string? category)
        {
            var all = _store.Read().Policies.OrderByDescending(p => p.EffectiveDate).AsEnumerable();
            if (!string.IsNullOrWhiteSpace(category))
            {
                all = all.Where(p => p.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                string kw = search.Trim();
                all = all.Where(p => p.Title.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                                     p.DocCode.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                                     p.Summary.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                                     p.FullContent.Contains(kw, StringComparison.OrdinalIgnoreCase));
            }

            ViewBag.Search = search;
            ViewBag.Category = category;
            ViewBag.CanManagePolicies = _scope.IsHrRole || _scope.IsSysAdmin;
            return View(all.ToList());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Help, "Edit")]
        public async Task<IActionResult> SavePolicy(string docCode, string title, string category, DateTime effectiveDate, string summary, string fullContent)
        {
            if (!_scope.IsHrRole && !_scope.IsSysAdmin)
            {
                TempData["Error"] = "Chỉ Nhân sự hoặc Quản trị hệ thống mới được ban hành / cập nhật văn bản quy chế.";
                return RedirectToAction(nameof(Policies));
            }
            if (string.IsNullOrWhiteSpace(docCode) || string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(fullContent))
            {
                TempData["Error"] = "Vui lòng nhập đủ Số hiệu văn bản, Tiêu đề và Nội dung quy chế.";
                return RedirectToAction(nameof(Policies));
            }

            string cleanCode = docCode.Trim().ToUpperInvariant();
            _store.Update(d =>
            {
                var existing = d.Policies.FirstOrDefault(p => p.DocCode == cleanCode);
                if (existing != null)
                {
                    existing.Title = title.Trim();
                    existing.Category = category;
                    existing.EffectiveDate = effectiveDate;
                    existing.Summary = summary?.Trim() ?? "";
                    existing.FullContent = fullContent.Trim();
                    existing.UpdatedBy = User.FindFirst("FullName")?.Value ?? _scope.CurrentUsername;
                }
                else
                {
                    int nextId = d.Policies.Count == 0 ? 1 : d.Policies.Max(p => p.Id) + 1;
                    d.Policies.Insert(0, new CompanyPolicyDocumentItem
                    {
                        Id = nextId,
                        DocCode = cleanCode,
                        Title = title.Trim(),
                        Category = category,
                        EffectiveDate = effectiveDate,
                        Summary = summary?.Trim() ?? "",
                        FullContent = fullContent.Trim(),
                        UpdatedBy = User.FindFirst("FullName")?.Value ?? _scope.CurrentUsername
                    });
                }
            });

            await _audit.LogAsync("POLICY_SAVE", "CompanyPolicies", cleanCode, null, title.Trim());
            await _notify.SendAsync("ALL", $"Ban hành / cập nhật quy chế {cleanCode}", title.Trim());
            TempData["Success"] = $"Đã lưu và công bố văn bản quy chế {cleanCode} trên toàn hệ thống.";
            return RedirectToAction(nameof(Policies));
        }

        [HttpGet]
        public IActionResult Tickets(string? status)
        {
            var all = _store.Read().Tickets;
            bool isAdmin = _scope.IsSysAdmin;
            var scoped = (isAdmin ? all : all.Where(t => t.CreatedByUsername == _scope.CurrentUsername)).AsEnumerable();
            if (!string.IsNullOrWhiteSpace(status))
            {
                scoped = scoped.Where(t => t.Status == status);
            }
            ViewBag.IsAdmin = isAdmin;
            ViewBag.Status = status;
            ViewBag.CurrentUsername = _scope.CurrentUsername;
            return View(scoped.ToList());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Help, "Create")]
        public async Task<IActionResult> CreateTicket(string category, string subject, string content, string priority = "Bình thường", IFormFile? attachmentFile = null)
        {
            if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(content))
            {
                TempData["Error"] = "Vui lòng nhập tiêu đề và nội dung yêu cầu hỗ trợ.";
                return RedirectToAction(nameof(Tickets));
            }

            string? savedPath = null;
            if (attachmentFile != null && attachmentFile.Length > 0 && attachmentFile.Length <= 5 * 1024 * 1024)
            {
                string ext = Path.GetExtension(attachmentFile.FileName).ToLowerInvariant();
                if (new[] { ".pdf", ".png", ".jpg", ".jpeg", ".txt" }.Contains(ext))
                {
                    string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "tickets");
                    Directory.CreateDirectory(dir);
                    string fname = $"{Guid.NewGuid():N}{ext}";
                    using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                    await attachmentFile.CopyToAsync(stream);
                    savedPath = $"/uploads/tickets/{fname}";
                }
            }

            string senderName = User.FindFirst("FullName")?.Value ?? _scope.CurrentUsername;
            string code = "";
            _store.Update(d =>
            {
                int id = d.Tickets.Count == 0 ? 1 : d.Tickets.Max(t => t.Id) + 1;
                code = $"TK-{DateTime.Today.Year}-{id:D3}";
                d.Tickets.Insert(0, new SupportTicketItem
                {
                    Id = id,
                    TicketCode = code,
                    CreatedByUsername = _scope.CurrentUsername,
                    CreatedByName = senderName,
                    Category = category,
                    Priority = string.IsNullOrWhiteSpace(priority) ? "Bình thường" : priority,
                    Subject = subject.Trim(),
                    Content = content.Trim(),
                    AttachmentPath = savedPath,
                    Status = "Mới gửi",
                    Messages = new List<SupportTicketMessageItem>
                    {
                        new()
                        {
                            SenderName = senderName,
                            SenderRole = "Người yêu cầu",
                            MessageText = content.Trim(),
                            SentAt = DateTime.Now
                        }
                    }
                });
            });

            await _audit.LogAsync("TICKET_CREATE", "SupportTickets", code, null, $"[{priority}] {subject}");
            await _notify.SendAsync("admin", $"Yêu cầu hỗ trợ mới {code} ({priority})", subject);
            TempData["Success"] = $"Đã gửi yêu cầu hỗ trợ {code}.";
            return RedirectToAction(nameof(Tickets));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ReplyTicket(int id, string status, string? reply)
        {
            bool isAdmin = _scope.IsSysAdmin;
            string senderName = User.FindFirst("FullName")?.Value ?? _scope.CurrentUsername;
            string? targetUser = null;
            string ticketCode = "";

            _store.Update(d =>
            {
                var t = d.Tickets.FirstOrDefault(x => x.Id == id);
                if (t == null) return;
                if (!isAdmin && !t.CreatedByUsername.Equals(_scope.CurrentUsername, StringComparison.OrdinalIgnoreCase)) return;

                ticketCode = t.TicketCode;
                targetUser = t.CreatedByUsername;
                if (isAdmin && !string.IsNullOrWhiteSpace(status))
                {
                    t.Status = status;
                }
                if (!string.IsNullOrWhiteSpace(reply))
                {
                    if (isAdmin) t.AdminReply = reply.Trim();
                    t.Messages.Add(new SupportTicketMessageItem
                    {
                        SenderName = senderName,
                        SenderRole = isAdmin ? "Quản trị kỹ thuật" : "Người yêu cầu",
                        MessageText = reply.Trim(),
                        SentAt = DateTime.Now
                    });
                }
                t.UpdatedAt = DateTime.Now;
            });

            if (string.IsNullOrEmpty(ticketCode))
            {
                TempData["Error"] = "Không tìm thấy yêu cầu hỗ trợ hoặc bạn không có quyền thao tác.";
                return RedirectToAction(nameof(Tickets));
            }

            if (isAdmin && !string.IsNullOrEmpty(targetUser))
            {
                await _notify.SendAsync(targetUser, $"Phản hồi yêu cầu hỗ trợ {ticketCode}", reply ?? $"Trạng thái mới: {status}");
            }
            else if (!isAdmin)
            {
                await _notify.SendAsync("admin", $"Phản hồi bổ sung trên phiếu {ticketCode}", reply ?? "Người dùng cập nhật thêm thông tin");
            }

            await _audit.LogAsync("TICKET_REPLY", "SupportTickets", ticketCode, null, status);
            TempData["Success"] = "Đã cập nhật trao đổi và tiến độ xử lý yêu cầu hỗ trợ.";
            return RedirectToAction(nameof(Tickets));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CloseTicket(int id)
        {
            string ticketCode = "";
            _store.Update(d =>
            {
                var t = d.Tickets.FirstOrDefault(x => x.Id == id);
                if (t == null) return;
                if (!_scope.IsSysAdmin && !t.CreatedByUsername.Equals(_scope.CurrentUsername, StringComparison.OrdinalIgnoreCase)) return;
                ticketCode = t.TicketCode;
                t.Status = "Đã đóng";
                t.UpdatedAt = DateTime.Now;
                t.Messages.Add(new SupportTicketMessageItem
                {
                    SenderName = User.FindFirst("FullName")?.Value ?? _scope.CurrentUsername,
                    SenderRole = "Xác nhận hoàn tất",
                    MessageText = "Đã kiểm tra và xác nhận đóng yêu cầu hỗ trợ.",
                    SentAt = DateTime.Now
                });
            });

            if (!string.IsNullOrEmpty(ticketCode))
            {
                await _audit.LogAsync("TICKET_CLOSE", "SupportTickets", ticketCode, null, "Closed");
                TempData["Success"] = $"Đã xác nhận đóng phiếu hỗ trợ {ticketCode}.";
            }
            return RedirectToAction(nameof(Tickets));
        }
    }
}
