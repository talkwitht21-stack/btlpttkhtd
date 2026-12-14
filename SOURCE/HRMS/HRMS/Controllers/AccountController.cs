using HRMS.Data;
using HRMS.Models;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Bộ điều phối Đăng nhập hệ thống, Cảnh báo đăng nhập bất thường, Quên mật khẩu OTP 6 số và Đăng xuất.
    /// </summary>
    public class AccountController : Controller
    {
        private readonly AppDbContext _db;
        private readonly PermissionStampService _stampService;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly AppJsonStore _store;

        public AccountController(
            AppDbContext db,
            PermissionStampService stampService,
            AuditService audit,
            NotificationService notify,
            AppJsonStore store)
        {
            _db = db;
            _stampService = stampService;
            _audit = audit;
            _notify = notify;
            _store = store;
        }

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Home");
            }
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password, string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            ViewBag.Username = username;

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            {
                ViewBag.Error = "Vui lòng nhập đầy đủ Tên đăng nhập và Mật khẩu.";
                return View();
            }

            string cleanUser = username.Trim();
            UserAccount? acc = await _db.UserAccounts
                .Include(u => u.Employee)
                .FirstOrDefaultAsync(u => u.Username == cleanUser);

            if (acc == null)
            {
                await _audit.LogAsync("LOGIN_FAILED", "UserAccounts", cleanUser, null, "Tài khoản không tồn tại");
                ViewBag.Error = "Tên đăng nhập hoặc mật khẩu không chính xác.";
                return View();
            }

            if (acc.ScheduledLockAt.HasValue && acc.ScheduledLockAt.Value <= DateTime.Now && acc.AccountStatus == "Active")
            {
                acc.AccountStatus = "Inactive";
                await _db.SaveChangesAsync();
            }

            if (acc.AccountStatus == "Locked")
            {
                await _audit.LogAsync("LOGIN_BLOCKED_LOCKED", "UserAccounts", acc.Username, null, "Đăng nhập vào tài khoản đang bị khóa", acc.AccountId);
                ViewBag.Error = "Tài khoản đã bị tạm khóa do nhập sai mật khẩu quá 5 lần. Vui lòng liên hệ Quản trị viên hoặc dùng Quên mật khẩu.";
                return View();
            }

            if (acc.AccountStatus != "Active")
            {
                await _audit.LogAsync("LOGIN_BLOCKED_INACTIVE", "UserAccounts", acc.Username, null, "Tài khoản đã ngừng hoạt động", acc.AccountId);
                ViewBag.Error = "Tài khoản đã bị vô hiệu hóa hoặc nhân sự đã nghỉ việc.";
                return View();
            }

            string hashed = EncryptionService.HashPasswordSha256(password);
            if (acc.PasswordHash != hashed)
            {
                acc.FailedAttempts += 1;
                string ipAddr = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";

                if (acc.FailedAttempts >= 5)
                {
                    acc.AccountStatus = "Locked";
                    await _db.SaveChangesAsync();
                    await _notify.SendAsync(acc.Username, "Cảnh báo khóa tài khoản bảo mật", $"Tài khoản {acc.Username} đã bị khóa tự động sau 5 lần đăng nhập sai liên tiếp từ địa chỉ IP {ipAddr}.");
                    await _notify.SendAsync("admin", "Cảnh báo bảo mật: Khóa tài khoản đăng nhập sai 5 lần", $"Tài khoản {acc.Username} vừa bị khóa tự động do nhập sai mật khẩu 5 lần liên tiếp từ IP {ipAddr}.");
                    await _audit.LogAsync("ACCOUNT_AUTO_LOCKED", "UserAccounts", acc.Username, "Active", $"Locked (5 lần sai mật khẩu từ {ipAddr})", acc.AccountId);
                    ViewBag.Error = "Bạn đã nhập sai mật khẩu 5 lần liên tiếp. Tài khoản đã bị khóa để bảo mật.";
                    return View();
                }

                await _db.SaveChangesAsync();
                if (acc.FailedAttempts >= 3)
                {
                    await _notify.SendAsync(acc.Username, "Cảnh báo hoạt động đăng nhập bất thường", $"Hệ thống ghi nhận {acc.FailedAttempts} lần nhập sai mật khẩu liên tiếp vào tài khoản {acc.Username} từ IP {ipAddr}.");
                    await _notify.SendAsync("admin", "Cảnh báo đăng nhập bất thường", $"Tài khoản {acc.Username} đã nhập sai mật khẩu {acc.FailedAttempts}/5 lần từ IP {ipAddr}.");
                }

                await _audit.LogAsync("LOGIN_WRONG_PASSWORD", "UserAccounts", acc.Username, null, $"Sai mật khẩu lần {acc.FailedAttempts}/5", acc.AccountId);
                ViewBag.Error = $"Tên đăng nhập hoặc mật khẩu không chính xác (Còn {5 - acc.FailedAttempts} lần thử).";
                return View();
            }

            acc.FailedAttempts = 0;
            acc.LastLoginAt = DateTime.Now;
            await _db.SaveChangesAsync();

            var principal = await _stampService.BuildPrincipalAsync(_db, acc.AccountId);
            if (principal == null)
            {
                ViewBag.Error = "Không thể khởi tạo phiên làm việc cho tài khoản này.";
                return View();
            }

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
            await _audit.LogAsync("LOGIN_SUCCESS", "UserAccounts", acc.Username, null, "Đăng nhập thành công", acc.AccountId);

            string welcomeName = acc.Employee?.FullName ?? "Quản trị viên Hệ thống";
            TempData["Success"] = $"Đăng nhập thành công. Xin chào {welcomeName}!";

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(string workEmail)
        {
            if (string.IsNullOrWhiteSpace(workEmail))
            {
                ViewBag.Error = "Vui lòng nhập Email công việc đã đăng ký.";
                return View();
            }

            string cleanEmail = workEmail.Trim();
            UserAccount? acc = await _db.UserAccounts
                .Include(u => u.Employee)
                .FirstOrDefaultAsync(u => u.Employee != null && u.Employee.WorkEmail == cleanEmail);

            if (acc == null)
            {
                ViewBag.Error = "Không tìm thấy tài khoản nào gắn với Email công việc này.";
                return View();
            }

            string otp = Random.Shared.Next(100000, 999999).ToString();
            _store.Update(data =>
            {
                data.OtpTokens.RemoveAll(t => t.Username == acc.Username);
                data.OtpTokens.Add(new OtpResetItem
                {
                    Username = acc.Username,
                    Email = cleanEmail,
                    OtpCode = otp,
                    ExpiresAt = DateTime.Now.AddMinutes(10)
                });
            });

            await _notify.SendAsync(acc.Username, "Mã OTP khôi phục mật khẩu HRMS", $"Mã xác thực OTP (6 số) của bạn là: {otp} (hiệu lực 10 phút).");
            await _audit.LogAsync("FORGOT_PASSWORD_OTP", "UserAccounts", acc.Username, null, $"Đã phát hành OTP tới {cleanEmail}", acc.AccountId);

            TempData["Success"] = $"Hệ thống đã gửi mã OTP 6 số tới {cleanEmail} (Mã OTP xác thực: {otp}).";
            return RedirectToAction(nameof(ResetPassword), new { username = acc.Username });
        }

        [HttpGet]
        public IActionResult ResetPassword(string? username)
        {
            ViewBag.Username = username;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(string username, string otpCode, string newPassword)
        {
            ViewBag.Username = username;
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(otpCode) || string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            {
                ViewBag.Error = "Vui lòng nhập đủ tài khoản, mã OTP 6 số và mật khẩu mới tối thiểu 6 ký tự.";
                return View();
            }

            var token = _store.Read().OtpTokens
                .FirstOrDefault(t => t.Username == username.Trim() && t.OtpCode == otpCode.Trim() && t.ExpiresAt >= DateTime.Now);

            if (token == null)
            {
                ViewBag.Error = "Mã OTP không hợp lệ hoặc đã hết hạn 10 phút.";
                return View();
            }

            var acc = await _db.UserAccounts.FirstOrDefaultAsync(u => u.Username == username.Trim());
            if (acc == null)
            {
                ViewBag.Error = "Không tìm thấy tài khoản.";
                return View();
            }

            acc.PasswordHash = EncryptionService.HashPasswordSha256(newPassword);
            acc.FailedAttempts = 0;
            if (acc.AccountStatus == "Locked") acc.AccountStatus = "Active";
            await _db.SaveChangesAsync();

            _store.Update(data => data.OtpTokens.RemoveAll(t => t.Username == acc.Username));
            await _audit.LogAsync("RESET_PASSWORD_SUCCESS", "UserAccounts", acc.Username, null, "Đặt lại mật khẩu qua OTP thành công", acc.AccountId);

            TempData["Success"] = "Đặt lại mật khẩu thành công. Vui lòng đăng nhập bằng mật khẩu mới.";
            return RedirectToAction(nameof(Login));
        }

        [Authorize]
        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            await _audit.LogAsync("LOGOUT", "UserAccounts", User.Identity?.Name ?? "unknown", null, "Đăng xuất khỏi hệ thống");
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["Success"] = "Đã đăng xuất khỏi hệ thống an toàn.";
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            return View();
        }
    }
}
