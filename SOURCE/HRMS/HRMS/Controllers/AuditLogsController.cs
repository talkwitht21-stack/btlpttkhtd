using HRMS.Data;
using HRMS.Security;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Tra cứu nhật ký kiểm toán toàn hệ thống (AuditLog Append-only) và kiểm chứng cơ chế bảo vệ chống sửa/xóa.
    /// </summary>
    [HasPermission(HrmsModules.System, "View")]
    public class AuditLogsController : Controller
    {
        private readonly AppDbContext _db;

        public AuditLogsController(AppDbContext db)
        {
            _db = db;
        }

        public async Task<IActionResult> Index(string? search, string? table)
        {
            var query = _db.AuditLogs.Include(a => a.UserAccount).AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                string kw = search.Trim();
                query = query.Where(a =>
                    a.ActionName.Contains(kw) ||
                    a.RecordKey.Contains(kw) ||
                    (a.NewValue != null && a.NewValue.Contains(kw)));
            }

            if (!string.IsNullOrWhiteSpace(table))
            {
                query = query.Where(a => a.TargetTable == table);
            }

            ViewBag.Search = search;
            ViewBag.Table = table;
            ViewBag.Tables = await _db.AuditLogs.Select(a => a.TargetTable).Distinct().OrderBy(x => x).ToListAsync();

            var list = await query.OrderByDescending(a => a.LogId).Take(150).ToListAsync();
            return View(list);
        }

        /// <summary>
        /// Thử thực thi lệnh DELETE trực tiếp lên AuditLogs để minh chứng Trigger TR_AuditLogs_AppendOnly chặn tuyệt đối.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyImmutability()
        {
            try
            {
                await _db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.AuditLogs WHERE LogId = 1;");
                TempData["Warning"] = "Lệnh xóa đã thực thi.";
            }
            catch (Exception ex)
            {
                TempData["Success"] = $"Kiểm chứng bảo mật thành công! Trigger SQL đã chặn thao tác xóa nhật ký: {ex.Message}";
            }
            return RedirectToAction(nameof(Index));
        }
    }
}
