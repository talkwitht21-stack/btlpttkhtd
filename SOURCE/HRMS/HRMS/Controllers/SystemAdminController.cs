using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Quản trị sao lưu - phục hồi dữ liệu, tác vụ tự động, danh mục ngày nghỉ Lễ - Tết,
    /// quy tắc làm tròn công/lương, khóa API tích hợp mở và mẫu in chứng từ động.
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

        public IActionResult Index(string tab = "backup")
        {
            string backupDir = Path.Combine(_env.ContentRootPath, "App_Data", "Backups");
            Directory.CreateDirectory(backupDir);

            var files = new DirectoryInfo(backupDir)
                .GetFiles()
                .OrderByDescending(f => f.CreationTime)
                .ToList();

            var storeData = _store.Read();
            ViewBag.ActiveTab = tab;
            ViewBag.BackupFiles = files;
            ViewBag.SimulateOutage = storeData.Parameters.SimulateNotificationFailure;
            ViewBag.RoundingConfig = storeData.RoundingConfig;
            ViewBag.Holidays = storeData.Holidays.OrderBy(h => h.HolidayDate).ToList();
            ViewBag.PrintTemplates = storeData.PrintTemplates;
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
            string jsonSnapPath = Path.Combine(backupDir, $"HRMSConfig_{stamp}.json");

            if (System.IO.File.Exists(_store.FilePath))
            {
                System.IO.File.Copy(_store.FilePath, jsonSnapPath, true);
            }

            try
            {
                await _db.Database.ExecuteSqlAsync($"BACKUP DATABASE [HRMSDb] TO DISK = {bakPath} WITH INIT");
                await _audit.LogAsync("DB_BACKUP_SUCCESS", "HRMSDb", stamp, null, $"Sao lưu CSDL ra {Path.GetFileName(bakPath)} và cấu hình {Path.GetFileName(jsonSnapPath)}");
                TempData["Success"] = $"Sao lưu cơ sở dữ liệu và cấu hình thành công: {Path.GetFileName(bakPath)}";
            }
            catch
            {
                string fallbackPath = Path.Combine(backupDir, $"HRMSDb_Snapshot_{stamp}.sql");
                await System.IO.File.WriteAllTextAsync(fallbackPath, _db.Database.GenerateCreateScript());
                await _audit.LogAsync("DB_BACKUP_DDL", "HRMSDb", stamp, null, $"Sao lưu lược đồ ra {Path.GetFileName(fallbackPath)} và cấu hình {Path.GetFileName(jsonSnapPath)}");
                TempData["Success"] = $"Đã tạo bản sao lưu lược đồ và cấu hình hệ thống: {Path.GetFileName(fallbackPath)}";
            }

            _store.Update(d => d.RoundingConfig.LastAutoBackupAt = DateTime.Now);
            return RedirectToAction(nameof(Index), new { tab = "backup" });
        }

        [HttpGet]
        [HasPermission(HrmsModules.System, "View")]
        public IActionResult DownloadBackup(string fileName)
        {
            string cleanName = Path.GetFileName(fileName ?? "");
            if (string.IsNullOrWhiteSpace(cleanName)) return RedirectToAction(nameof(Index));

            string fullPath = Path.Combine(_env.ContentRootPath, "App_Data", "Backups", cleanName);
            if (!System.IO.File.Exists(fullPath))
            {
                TempData["Error"] = "Không tìm thấy tệp sao lưu yêu cầu.";
                return RedirectToAction(nameof(Index));
            }

            return PhysicalFile(fullPath, "application/octet-stream", cleanName);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> RestoreConfigSnapshot(string fileName)
        {
            string cleanName = Path.GetFileName(fileName ?? "");
            string fullPath = Path.Combine(_env.ContentRootPath, "App_Data", "Backups", cleanName);
            if (!cleanName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(fullPath))
            {
                TempData["Error"] = "Vui lòng chọn đúng tệp bản chụp cấu hình (.json) để phục hồi trực tuyến.";
                return RedirectToAction(nameof(Index), new { tab = "backup" });
            }

            string rawJson = await System.IO.File.ReadAllTextAsync(fullPath);
            _store.OverwriteRawJson(rawJson);
            await _audit.LogAsync("SYSTEM_RESTORE_CONFIG", "SystemStore", cleanName, null, $"Phục hồi cấu hình hệ thống từ tệp {cleanName}");
            TempData["Success"] = $"Đã phục hồi thành công toàn bộ tham số, danh mục ngày lễ và mẫu in từ bản sao lưu {cleanName}.";
            return RedirectToAction(nameof(Index), new { tab = "backup" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> UploadRestoreConfig(IFormFile? configFile)
        {
            if (configFile == null || configFile.Length == 0 || !configFile.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Vui lòng tải lên tệp cấu hình sao lưu định dạng .json hợp lệ.";
                return RedirectToAction(nameof(Index), new { tab = "backup" });
            }

            using var reader = new StreamReader(configFile.OpenReadStream());
            string rawJson = await reader.ReadToEndAsync();
            try
            {
                _store.OverwriteRawJson(rawJson);
                await _audit.LogAsync("SYSTEM_UPLOAD_RESTORE", "SystemStore", configFile.FileName, null, "Tải lên và phục hồi tệp cấu hình JSON");
                TempData["Success"] = $"Đã phục hồi cấu hình từ tệp tải lên '{configFile.FileName}' thành công.";
            }
            catch (Exception ex)
            {
                TempData["Error"] = $"Tệp cấu hình không đúng định dạng: {ex.Message}";
            }

            return RedirectToAction(nameof(Index), new { tab = "backup" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> SaveSystemRules(int workUnitDecimalPlaces, int lateGraceMinutes, int moneyRoundingUnit, bool autoBackupEnabled, string? autoBackupTime, string? integrationApiKey)
        {
            _store.Update(d =>
            {
                d.RoundingConfig.WorkUnitDecimalPlaces = Math.Clamp(workUnitDecimalPlaces, 0, 4);
                d.RoundingConfig.LateGraceMinutes = Math.Clamp(lateGraceMinutes, 0, 60);
                d.RoundingConfig.MoneyRoundingUnit = moneyRoundingUnit <= 1 ? 1 : moneyRoundingUnit;
                d.RoundingConfig.AutoBackupEnabled = autoBackupEnabled;
                d.RoundingConfig.AutoBackupTime = string.IsNullOrWhiteSpace(autoBackupTime) ? "23:30" : autoBackupTime.Trim();
                if (!string.IsNullOrWhiteSpace(integrationApiKey))
                {
                    d.RoundingConfig.IntegrationApiKey = integrationApiKey.Trim();
                }
            });

            await _audit.LogAsync("SYSTEM_UPDATE_RULES", "SystemStore", "RoundingConfig", null, $"Làm tròn công={workUnitDecimalPlaces} số lẻ, Ân hạn muộn={lateGraceMinutes} phút, Sao lưu tự động={autoBackupEnabled}");
            TempData["Success"] = "Đã lưu cấu hình quy tắc làm tròn công/lương, lịch sao lưu tự động và khóa API tích hợp.";
            return RedirectToAction(nameof(Index), new { tab = "rules" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> AddHoliday(DateTime holidayDate, string holidayName, bool isPaidHoliday = true, decimal otMultiplier = 3.0m)
        {
            if (string.IsNullOrWhiteSpace(holidayName))
            {
                TempData["Error"] = "Vui lòng nhập tên ngày nghỉ Lễ / Tết.";
                return RedirectToAction(nameof(Index), new { tab = "holidays" });
            }

            _store.Update(d =>
            {
                int nextId = d.Holidays.Count == 0 ? 1 : d.Holidays.Max(x => x.Id) + 1;
                d.Holidays.RemoveAll(x => x.HolidayDate.Date == holidayDate.Date);
                d.Holidays.Add(new HolidayCalendarItem
                {
                    Id = nextId,
                    HolidayDate = holidayDate.Date,
                    HolidayName = holidayName.Trim(),
                    IsPaidHoliday = isPaidHoliday,
                    OtMultiplier = otMultiplier <= 1m ? 3.0m : otMultiplier
                });
            });

            await _audit.LogAsync("HOLIDAY_UPSERT", "Holidays", holidayDate.ToString("yyyy-MM-dd"), null, holidayName.Trim());
            TempData["Success"] = $"Đã cập nhật ngày nghỉ lễ {holidayDate:dd/MM/yyyy} - {holidayName}.";
            return RedirectToAction(nameof(Index), new { tab = "holidays" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> DeleteHoliday(int id)
        {
            _store.Update(d => d.Holidays.RemoveAll(h => h.Id == id));
            await _audit.LogAsync("HOLIDAY_DELETE", "Holidays", id.ToString(), null, "Xóa ngày lễ khỏi danh mục");
            TempData["Success"] = "Đã xóa ngày lễ khỏi danh mục.";
            return RedirectToAction(nameof(Index), new { tab = "holidays" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.System, "Edit")]
        public async Task<IActionResult> SavePrintTemplate(string templateCode, string companyHeader, string legalBasisText, string footerLeftTitle, string footerRightTitle)
        {
            _store.Update(d =>
            {
                var tpl = d.PrintTemplates.FirstOrDefault(x => x.TemplateCode == templateCode);
                if (tpl != null)
                {
                    tpl.CompanyHeader = string.IsNullOrWhiteSpace(companyHeader) ? tpl.CompanyHeader : companyHeader.Trim();
                    tpl.LegalBasisText = string.IsNullOrWhiteSpace(legalBasisText) ? tpl.LegalBasisText : legalBasisText.Trim();
                    tpl.FooterLeftTitle = string.IsNullOrWhiteSpace(footerLeftTitle) ? tpl.FooterLeftTitle : footerLeftTitle.Trim();
                    tpl.FooterRightTitle = string.IsNullOrWhiteSpace(footerRightTitle) ? tpl.FooterRightTitle : footerRightTitle.Trim();
                    tpl.UpdatedAt = DateTime.Now;
                }
            });

            await _audit.LogAsync("PRINT_TEMPLATE_UPDATE", "PrintTemplates", templateCode, null, $"Cập nhật mẫu in {templateCode}");
            TempData["Success"] = $"Đã cập nhật mẫu in '{templateCode}' thành công.";
            return RedirectToAction(nameof(Index), new { tab = "templates" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunScheduledJobsNow()
        {
            string report = await ScheduledJobsService.RunAllJobsOnceAsync(_services);
            TempData["Success"] = $"Đã thực thi các tác vụ định kỳ thành công — {report}";
            return RedirectToAction(nameof(Index), new { tab = "backup" });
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
            return RedirectToAction(nameof(Index), new { tab = "backup" });
        }
    }
}
