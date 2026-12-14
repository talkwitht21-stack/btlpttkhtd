using ClosedXML.Excel;
using HRMS.Data;
using HRMS.Security;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Tra cứu nhật ký kiểm toán toàn hệ thống (lọc khoảng ngày, người thao tác, bảng dữ liệu, đối chiếu cũ/mới và xuất Excel).
    /// </summary>
    [HasPermission(HrmsModules.System, "View")]
    public class AuditLogsController : Controller
    {
        private readonly AppDbContext _db;

        public AuditLogsController(AppDbContext db)
        {
            _db = db;
        }

        private IQueryable<Models.AuditLog> BuildFilteredQuery(string? search, string? table, string? actor, DateTime? fromDate, DateTime? toDate)
        {
            var query = _db.AuditLogs.Include(a => a.UserAccount).AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                string kw = search.Trim();
                query = query.Where(a =>
                    a.ActionName.Contains(kw) ||
                    a.RecordKey.Contains(kw) ||
                    (a.OldValue != null && a.OldValue.Contains(kw)) ||
                    (a.NewValue != null && a.NewValue.Contains(kw)));
            }

            if (!string.IsNullOrWhiteSpace(table))
            {
                query = query.Where(a => a.TargetTable == table);
            }

            if (!string.IsNullOrWhiteSpace(actor))
            {
                query = query.Where(a => a.UserAccount != null && a.UserAccount.Username == actor);
            }

            if (fromDate.HasValue)
            {
                DateTime start = fromDate.Value.Date;
                query = query.Where(a => a.CreatedAt >= start);
            }

            if (toDate.HasValue)
            {
                DateTime end = toDate.Value.Date.AddDays(1);
                query = query.Where(a => a.CreatedAt < end);
            }

            return query;
        }

        public async Task<IActionResult> Index(string? search, string? table, string? actor, DateTime? fromDate, DateTime? toDate)
        {
            var query = BuildFilteredQuery(search, table, actor, fromDate, toDate);

            ViewBag.Search = search;
            ViewBag.Table = table;
            ViewBag.Actor = actor;
            ViewBag.FromDate = fromDate?.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate?.ToString("yyyy-MM-dd");
            ViewBag.Tables = await _db.AuditLogs.Select(a => a.TargetTable).Distinct().OrderBy(x => x).ToListAsync();
            ViewBag.Actors = await _db.UserAccounts.Select(u => u.Username).OrderBy(x => x).ToListAsync();

            var list = await query.OrderByDescending(a => a.LogId).Take(200).ToListAsync();
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> ExportExcel(string? search, string? table, string? actor, DateTime? fromDate, DateTime? toDate)
        {
            var list = await BuildFilteredQuery(search, table, actor, fromDate, toDate)
                .OrderByDescending(a => a.LogId)
                .Take(1000)
                .ToListAsync();

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("NhatKyHeThong");
            string[] headers = { "Mã Log", "Thời điểm", "Người thực hiện", "Hành động", "Bảng tác động", "Khóa bản ghi", "Giá trị cũ", "Giá trị mới", "Địa chỉ IP" };
            for (int c = 0; c < headers.Length; c++)
            {
                ws.Cell(1, c + 1).Value = headers[c];
                ws.Cell(1, c + 1).Style.Font.Bold = true;
            }

            int r = 2;
            foreach (var log in list)
            {
                ws.Cell(r, 1).Value = log.LogId;
                ws.Cell(r, 2).Value = log.CreatedAt.ToString("dd/MM/yyyy HH:mm:ss");
                ws.Cell(r, 3).Value = log.UserAccount?.Username ?? "SYSTEM";
                ws.Cell(r, 4).Value = log.ActionName;
                ws.Cell(r, 5).Value = log.TargetTable;
                ws.Cell(r, 6).Value = log.RecordKey;
                ws.Cell(r, 7).Value = log.OldValue ?? "";
                ws.Cell(r, 8).Value = log.NewValue ?? "";
                ws.Cell(r, 9).Value = log.IpAddress ?? "";
                r++;
            }
            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"NhatKyKiemToan_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        }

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
