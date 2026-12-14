using ClosedXML.Excel;
using HRMS.Data;
using HRMS.Models;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Quản lý kỳ lương: tính toán tiền lương, bảng diễn giải thuế TNCN 5 bậc,
    /// quy trình phê duyệt 3 cấp (KTT -> GĐNS -> BGĐ), khóa sổ, phát hành phiếu lương và xuất lệnh chi ngân hàng.
    /// </summary>
    [HasPermission(HrmsModules.Payroll, "View")]
    public class PayrollController : Controller
    {
        private readonly AppDbContext _db;
        private readonly PayrollEngineService _engine;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public PayrollController(
            AppDbContext db,
            PayrollEngineService engine,
            EncryptionService enc,
            ScopeService scope,
            AuditService audit,
            NotificationService notify)
        {
            _db = db;
            _engine = engine;
            _enc = enc;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? month, int? year, int? departmentId)
        {
            // Mặc định mở kỳ 11/2026 (đã khóa bảng công & chốt BHXH sẵn trong dữ liệu mẫu để chạy thử ngay)
            int m = month ?? 11;
            int y = year ?? 2026;

            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails)
                    .ThenInclude(d => d.Employee).ThenInclude(e => e!.Department)
                .Include(p => p.PayrollDetails)
                    .ThenInclude(d => d.TaxCalculationDetail)
                .FirstOrDefaultAsync(p => p.PeriodMonth == m && p.PeriodYear == y);

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.DepartmentId = departmentId;
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").ToListAsync();
            ViewBag.Timesheet = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == m && t.PeriodYear == y);

            ViewBag.IsCb = _scope.IsCbRole;
            ViewBag.IsAccountant = _scope.IsAccountant;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsBoard = _scope.IsBoard;

            return View(period);
        }

        /// <summary>
        /// Chạy tính toán tiền lương toàn kỳ hoặc phạm vi phòng ban.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Create")]
        public async Task<IActionResult> Calculate(int month, int year, int? departmentId)
        {
            var (ok, msg, redirectToFormula) = await _engine.CalculatePayrollAsync(month, year, departmentId);
            if (!ok)
            {
                TempData["Error"] = msg;
                if (redirectToFormula)
                {
                    return RedirectToAction("Index", "SalaryFormulas");
                }
            }
            else
            {
                TempData["Success"] = msg;
            }

            return RedirectToAction(nameof(Index), new { month, year, departmentId });
        }

        /// <summary>
        /// Tính lại lương cục bộ chỉ cho tập nhân sự được tích chọn trên bảng lương Bản nháp.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Edit")]
        public async Task<IActionResult> RecalculateSelected(int month, int year, List<int>? selectedEmployeeIds)
        {
            if (selectedEmployeeIds == null || selectedEmployeeIds.Count == 0)
            {
                TempData["Error"] = "Vui lòng tích chọn ít nhất 01 nhân sự để chạy tính lại lương cục bộ.";
                return RedirectToAction(nameof(Index), new { month, year });
            }

            var (ok, msg, _) = await _engine.CalculatePayrollAsync(month, year, null, selectedEmployeeIds);
            if (ok) TempData["Success"] = $"Đã tính lại lương cục bộ thành công: {msg}";
            else TempData["Error"] = msg;

            return RedirectToAction(nameof(Index), new { month, year });
        }

        /// <summary>
        /// Trình duyệt bảng lương Bản nháp lên Kế toán trưởng thẩm định.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Edit")]
        public async Task<IActionResult> SubmitForApproval(int payrollPeriodId)
        {
            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails).ThenInclude(d => d.Employee)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == payrollPeriodId);

            if (period == null || period.PayrollStatus != "Draft")
            {
                return RedirectToAction(nameof(Index));
            }

            // Kiểm tra còn nhân sự có Lương thực lĩnh < 0 chưa giải trình hoặc thiếu số tài khoản ngân hàng
            int invalidCount = period.PayrollDetails.Count(d =>
                (d.NetSalary < 0 && string.IsNullOrWhiteSpace(d.ExplanationNote)) ||
                string.IsNullOrWhiteSpace(d.Employee?.BankAccountEncrypted));

            if (invalidCount > 0)
            {
                TempData["Error"] = $"Không thể trình duyệt: Còn {invalidCount} bản ghi có lương thực lĩnh âm hoặc thiếu thông tin tài khoản nhận lương";
                return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
            }

            period.PayrollStatus = "PendingAccountant";
            period.ApprovalLevel = 0;
            period.RejectReason = null;
            await _db.SaveChangesAsync();

            await _audit.LogAsync("PAYROLL_SUBMIT", "PayrollPeriods", $"{period.PeriodMonth:D2}/{period.PeriodYear}", "Draft", "PendingAccountant (Cấp 1 KTT)");
            await _notify.SendAsync("ketoan", $"Trình thẩm định bảng lương kỳ {period.PeriodMonth:D2}/{period.PeriodYear}",
                $"Tổng quỹ lương Gross: {period.TotalGrossAmount:N0} VND. Đề nghị Kế toán trưởng kiểm soát hạch toán (Cấp 1/3).");

            TempData["Success"] = $"Đã trình duyệt bảng lương kỳ {period.PeriodMonth:D2}/{period.PeriodYear} lên Cấp 1: Kế toán trưởng.";
            return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
        }

        /// <summary>
        /// Phê duyệt tuần tự 03 cấp (Kế toán trưởng -> Giám đốc Nhân sự -> Ban Giám đốc)
        /// kèm kiểm soát xung đột đồng thời và phát hành phiếu lương điện tử.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Approve")]
        public async Task<IActionResult> ApproveStep(int payrollPeriodId, string? rowVersionBase64)
        {
            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails).ThenInclude(d => d.Employee).ThenInclude(e => e!.UserAccount)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == payrollPeriodId);

            if (period == null) return RedirectToAction(nameof(Index));

            // Kiểm tra xung đột thao tác đồng thời (Optimistic Locking)
            if (!string.IsNullOrEmpty(rowVersionBase64) && period.RowVersion != null)
            {
                string currentRv = Convert.ToBase64String(period.RowVersion);
                if (currentRv != rowVersionBase64)
                {
                    TempData["Error"] = "Xung đột cập nhật đồng thời: Bảng lương vừa được người dùng khác cập nhật. Vui lòng tải lại trang.";
                    return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
                }
            }

            string periodLabel = $"{period.PeriodMonth:D2}/{period.PeriodYear}";

            if (period.PayrollStatus == "PendingAccountant")
            {
                if (!_scope.IsAccountant)
                {
                    TempData["Error"] = "Bước duyệt Cấp 1 phải do Kế toán trưởng thực hiện.";
                    return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
                }

                period.ApprovalLevel = 1;
                period.PayrollStatus = "PendingHrDirector";
                await _db.SaveChangesAsync();

                await _audit.LogAsync("PAYROLL_APPROVE_STAGE1", "PayrollPeriods", periodLabel, "Level 0", "Level 1 (Kế toán trưởng đã duyệt)");
                await _notify.SendAsync("gdnhansu", $"Thẩm định bảng lương Cấp 2 kỳ {periodLabel}", "Kế toán trưởng đã đối soát xong, chờ Giám đốc Nhân sự duyệt chính sách.");
                TempData["Success"] = "Kế toán trưởng đã phê duyệt Cấp 1/3. Đã chuyển lên Giám đốc Nhân sự.";
            }
            else if (period.PayrollStatus == "PendingHrDirector")
            {
                if (!_scope.IsHrDirector)
                {
                    TempData["Error"] = "Bước duyệt Cấp 2 phải do Giám đốc Nhân sự thực hiện.";
                    return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
                }

                period.ApprovalLevel = 2;
                period.PayrollStatus = "PendingBoard";
                await _db.SaveChangesAsync();

                await _audit.LogAsync("PAYROLL_APPROVE_STAGE2", "PayrollPeriods", periodLabel, "Level 1", "Level 2 (Giám đốc Nhân sự đã duyệt)");
                await _notify.SendAsync("giamdoc", $"Phê duyệt khóa sổ chi lương Cấp 3 kỳ {periodLabel}", "Kế toán trưởng và GĐ Nhân sự đã duyệt, trình Ban Giám đốc phê duyệt cuối cùng.");
                TempData["Success"] = "Giám đốc Nhân sự đã phê duyệt Cấp 2/3. Đã chuyển lên Ban Giám đốc.";
            }
            else if (period.PayrollStatus == "PendingBoard")
            {
                if (!_scope.IsBoard)
                {
                    TempData["Error"] = "Bước phê duyệt chi trả cuối cùng (Cấp 3) phải do Ban Giám đốc thực hiện.";
                    return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
                }

                period.ApprovalLevel = 3;
                period.PayrollStatus = "Locked";
                period.LockedAt = DateTime.Now;
                period.PayslipsPublishedAt = DateTime.Now;
                await _db.SaveChangesAsync();

                await _audit.LogAsync("PAYROLL_LOCK_AND_PUBLISH", "PayrollPeriods", periodLabel, "Level 2", "Locked (Cấp 3 Ban Giám đốc khóa sổ & phát hành phiếu lương)");

                // Tự động phát hành phiếu lương điện tử và gửi thông báo tới từng nhân sự
                int retryCount = 0;
                foreach (var d in period.PayrollDetails)
                {
                    string recipient = d.Employee?.UserAccount?.Username ?? "ALL";
                    bool sent = await _notify.SendAsync(recipient,
                        $"Phiếu lương điện tử kỳ {periodLabel} ({d.Employee?.EmployeeCode})",
                        $"Lương thực lĩnh Net kỳ {periodLabel} của bạn đã được phát hành bảo mật trên Cổng tự phục vụ ESS.");
                    if (!sent) retryCount++;
                }

                if (retryCount > 0)
                {
                    TempData["Warning"] = $"Khóa sổ bảng lương thành công. Hệ thống đang tiếp tục xếp hàng gửi {retryCount} phiếu lương qua email";
                }
                else
                {
                    TempData["Success"] = $"Bảng lương kỳ {periodLabel} đã được phê duyệt và khóa sổ thành công";
                }
            }

            return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
        }

        /// <summary>
        /// Từ chối bảng lương ở bất kỳ cấp duyệt nào và trả về trạng thái Bản nháp.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Approve")]
        public async Task<IActionResult> RejectPayroll(int payrollPeriodId, string? rejectReason)
        {
            if (string.IsNullOrWhiteSpace(rejectReason))
            {
                TempData["Error"] = "Vui lòng nhập bắt buộc Lý do yêu cầu điều chỉnh / từ chối bảng lương.";
                return RedirectToAction(nameof(Index));
            }

            var period = await _db.PayrollPeriods.FindAsync(payrollPeriodId);
            if (period != null && period.PayrollStatus != "Locked")
            {
                string oldSt = period.PayrollStatus;
                period.PayrollStatus = "Draft";
                period.ApprovalLevel = 0;
                period.RejectReason = rejectReason.Trim();
                await _db.SaveChangesAsync();

                await _audit.LogAsync("PAYROLL_REJECT", "PayrollPeriods", $"{period.PeriodMonth:D2}/{period.PeriodYear}", oldSt, $"Draft (Lý do: {period.RejectReason})");
                await _notify.SendAsync("tienluong", $"Bảng lương kỳ {period.PeriodMonth:D2}/{period.PeriodYear} cần điều chỉnh", $"Lý do: {period.RejectReason}");
                TempData["Warning"] = "Đã trả bảng lương về trạng thái Bản nháp để chuyên viên C&B điều chỉnh.";
                return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Yêu cầu và đồng thuận Mở khóa sổ bảng lương khẩn cấp (cần đồng thuận của Giám đốc Nhân sự và Ban Giám đốc khi chưa xuất lệnh chi ngân hàng).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RequestEmergencyUnlock(int payrollPeriodId, string? unlockReason)
        {
            var period = await _db.PayrollPeriods.FindAsync(payrollPeriodId);
            if (period == null) return RedirectToAction(nameof(Index));

            if (period.IsBankExported)
            {
                TempData["Error"] = "Không cho phép mở khóa sổ bảng lương vì kỳ lương này đã xuất tệp lệnh chi ngân hàng chính thức.";
                return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
            }

            if (string.IsNullOrWhiteSpace(unlockReason))
            {
                TempData["Error"] = "Vui lòng nhập lý do chi tiết xin mở khóa sổ khẩn cấp.";
                return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
            }

            period.UnlockReason = unlockReason.Trim();
            period.UnlockApprovedByHr = false;
            period.UnlockApprovedByBoard = false;
            await _db.SaveChangesAsync();

            await _audit.LogAsync("PAYROLL_UNLOCK_REQUEST", "PayrollPeriods", $"{period.PeriodMonth:D2}/{period.PeriodYear}", "Locked", period.UnlockReason);
            TempData["Warning"] = "Đã gửi yêu cầu mở khóa sổ khẩn cấp. Cần sự đồng thuận của cả Giám đốc Nhân sự và Ban Giám đốc.";
            return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Approve")]
        public async Task<IActionResult> ApproveEmergencyUnlock(int payrollPeriodId)
        {
            var period = await _db.PayrollPeriods.FindAsync(payrollPeriodId);
            if (period == null) return RedirectToAction(nameof(Index));

            if (period.IsBankExported)
            {
                TempData["Error"] = "Kỳ lương đã xuất lệnh chi ngân hàng, không thể mở khóa.";
                return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
            }

            if (_scope.IsHrDirector) period.UnlockApprovedByHr = true;
            if (_scope.IsBoard) period.UnlockApprovedByBoard = true;

            if (period.UnlockApprovedByHr && period.UnlockApprovedByBoard)
            {
                period.PayrollStatus = "Draft";
                period.ApprovalLevel = 0;
                period.LockedAt = null;
                period.UnlockReason = null;
                await _db.SaveChangesAsync();

                await _audit.LogAsync("PAYROLL_EMERGENCY_UNLOCKED", "PayrollPeriods", $"{period.PeriodMonth:D2}/{period.PeriodYear}", "Locked", "Draft (GĐNS & BGĐ đồng thuận)");
                TempData["Success"] = "Đã mở khóa sổ khẩn cấp thành công sau khi cả GĐ Nhân sự và Ban Giám đốc đồng thuận.";
            }
            else
            {
                await _db.SaveChangesAsync();
                TempData["Success"] = "Đã ghi nhận chữ ký đồng thuận mở khóa. Đang chờ cấp lãnh đạo còn lại xác nhận.";
            }

            return RedirectToAction(nameof(Index), new { month = period.PeriodMonth, year = period.PeriodYear });
        }

        /// <summary>
        /// Xem phiếu lương điện tử và bảng diễn giải chi tiết thuế TNCN 5 bậc.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Payslip(int detailId)
        {
            var detail = await _db.PayrollDetails
                .Include(d => d.PayrollPeriod)
                .Include(d => d.Employee).ThenInclude(e => e!.Department)
                .Include(d => d.Employee).ThenInclude(e => e!.Position)
                .Include(d => d.TaxCalculationDetail)
                .FirstOrDefaultAsync(d => d.PayrollDetailId == detailId);

            if (detail == null) return RedirectToAction(nameof(Index));
            ViewBag.BankMasked = _enc.MaskValue(detail.Employee?.BankAccountEncrypted, true);
            return View(detail);
        }

        /// <summary>
        /// Kết xuất tệp Excel (.xlsx) Bảng kê chi lương qua ngân hàng (khóa vĩnh viễn thao tác mở khóa sổ).
        /// </summary>
        [HttpGet]
        [HasPermission(HrmsModules.Payroll, "Export")]
        public async Task<IActionResult> ExportBankOrder(int payrollPeriodId)
        {
            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails).ThenInclude(d => d.Employee).ThenInclude(e => e!.Department)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == payrollPeriodId);

            if (period == null || period.PayrollStatus != "Locked")
            {
                TempData["Error"] = "Chỉ được phép xuất lệnh chi ngân hàng cho kỳ bảng lương Đã khóa sổ.";
                return RedirectToAction(nameof(Index));
            }

            period.IsBankExported = true;
            await _db.SaveChangesAsync();
            await _audit.LogAsync("PAYROLL_EXPORT_BANK", "PayrollPeriods", $"{period.PeriodMonth:D2}/{period.PeriodYear}", null, "Xuất tệp Excel lệnh chi ngân hàng");

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add($"ChiLuong_{period.PeriodMonth:D2}_{period.PeriodYear}");
            ws.Cell(1, 1).Value = $"BẢNG KÊ CHI TRẢ LƯƠNG CHUYỂN KHOẢN NGÂN HÀNG - KỲ {period.PeriodMonth:D2}/{period.PeriodYear}";
            ws.Cell(1, 1).Style.Font.Bold = true;

            string[] headers = { "STT", "Mã NV", "Họ và tên", "Phòng ban", "Ngân hàng", "Số tài khoản", "Thực lĩnh Net (VND)", "Nội dung chuyển khoản" };
            for (int i = 0; i < headers.Length; i++)
            {
                ws.Cell(3, i + 1).Value = headers[i];
                ws.Cell(3, i + 1).Style.Font.Bold = true;
            }

            int row = 4;
            int stt = 1;
            foreach (var d in period.PayrollDetails.Where(x => x.NetSalary > 0))
            {
                ws.Cell(row, 1).Value = stt++;
                ws.Cell(row, 2).Value = d.Employee?.EmployeeCode;
                ws.Cell(row, 3).Value = d.Employee?.FullName;
                ws.Cell(row, 4).Value = d.Employee?.Department?.DepartmentName;
                ws.Cell(row, 5).Value = d.Employee?.BankName ?? "Vietcombank";
                ws.Cell(row, 6).Value = _enc.Decrypt(d.Employee?.BankAccountEncrypted);
                ws.Cell(row, 7).Value = d.NetSalary;
                ws.Cell(row, 7).Style.NumberFormat.Format = "#,##0";
                ws.Cell(row, 8).Value = $"Thanh toan luong T{period.PeriodMonth:D2}/{period.PeriodYear} {d.Employee?.EmployeeCode}";
                row++;
            }

            ws.Columns().AdjustToContents();
            using var stream = new MemoryStream();
            wb.SaveAs(stream);
            return File(stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"LenhChiLuong_NganHang_T{period.PeriodMonth:D2}_{period.PeriodYear}.xlsx");
        }
    }
}
