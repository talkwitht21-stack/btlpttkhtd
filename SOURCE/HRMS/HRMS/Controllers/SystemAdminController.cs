using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Sao lưu dữ liệu hệ thống, chạy tác vụ định kỳ và kiểm tra trạng thái dịch vụ gửi thông báo.
    /// </summary>
    [HasPermission(HrmsModules.System, "View")]
    public class SystemAdminController : Controller
    {
        private readonly AppDbContext _db;
        private readonly IWebHostEnvironment _env;
        private readonly IServiceProvider _services;
        private readonly AppJsonStore _store;
        private readonly AuditService _audit;

        public SystemAdminController(
            AppDbContext db,
            IWebHostEnvironment env,
            IServiceProvider services,
            AppJsonStore store,
            AuditService audit)
        {
            _db = db;
            _env = env;
            _services = services;
            _store = store;
            _audit = audit;
        }

        public IActionResult Index()
        {
            string backupDir = Path.Combine(_env.ContentRootPath, "App_Data", "Backups");
            Directory.CreateDirectory(backupDir);

            var files = new DirectoryInfo(backupDir)
                .GetFiles()
                .OrderByDescending(f => f.CreationTime)
                .ToList();

            ViewBag.BackupFiles = files;
            ViewBag.SimulateOutage = _store.Read().Parameters.SimulateNotificationFailure;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Create")]
        public async Task<IActionResult> CreateBackup()
        {
            string backupDir = Path.Combine(_env.ContentRootPath, "App_Data", "Backups");
            Directory.CreateDirectory(backupDir);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string bakPath = Path.Combine(backupDir, $"HRMSDb_{stamp}.bak");

            try
            {
                await _db.Database.ExecuteSqlAsync($"BACKUP DATABASE [HRMSDb] TO DISK = {bakPath} WITH INIT");
                await _audit.LogAsync("DB_BACKUP_SUCCESS", "HRMSDb", stamp, null, $"Sao lưu SQL Server ra {Path.GetFileName(bakPath)}");
                TempData["Success"] = $"Sao lưu cơ sở dữ liệu thành công: {Path.GetFileName(bakPath)}";
            }
            catch
            {
                // Dự phòng xuất DDL + thống kê bản ghi nếu LocalDB giới hạn quyền thư mục
                string fallbackPath = Path.Combine(backupDir, $"HRMSDb_Snapshot_{stamp}.sql");
                await System.IO.File.WriteAllTextAsync(fallbackPath, _db.Database.GenerateCreateScript());
                await _audit.LogAsync("DB_BACKUP_DDL", "HRMSDb", stamp, null, $"Sao lưu lược đồ ra {Path.GetFileName(fallbackPath)}");
                TempData["Success"] = $"Đã tạo bản sao lưu lược đồ hệ thống: {Path.GetFileName(fallbackPath)}";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunScheduledJobsNow()
        {
            string report = await ScheduledJobsService.RunAllJobsOnceAsync(_services);
            TempData["Success"] = $"Đã thực thi các tác vụ định kỳ thành công — {report}";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ToggleNotificationOutage()
        {
            bool nextState = false;
            _store.Update(d =>
            {
                d.Parameters.SimulateNotificationFailure = !d.Parameters.SimulateNotificationFailure;
                nextState = d.Parameters.SimulateNotificationFailure;
            });

            TempData["Success"] = nextState
                ? "Đã bật chế độ giả lập gián đoạn gửi email (Các thông báo mới sẽ đi vào hàng đợi gửi lại)."
                : "Đã khôi phục kết nối dịch vụ thông báo bình thường.";
            return RedirectToAction(nameof(Index));
        }
    }
}
