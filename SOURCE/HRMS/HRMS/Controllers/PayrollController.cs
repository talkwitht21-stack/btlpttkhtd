using System.Text;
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
    /// Quản lý kỳ lương: tính toán tiền lương, giải trình thực lĩnh <= 0, phân tích biến động quỹ lương so với kỳ trước,
    /// đối soát Thuế TNCN độc lập, quy trình phê duyệt 3 cấp (KTT -> GĐNS -> BGĐ), phát hành/gửi lại phiếu lương
    /// và kết xuất lệnh chi ngân hàng (.xlsx và .csv).
    /// </summary>
    [HasPermission(HrmsModules.Payroll, "View")]
    public class PayrollController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly PayrollEngineService _engine;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public PayrollController(
            AppDbContext db,
            AppJsonStore store,
            PayrollEngineService engine,
            EncryptionService enc,
            ScopeService scope,
            AuditService audit,
            NotificationService notify)
        {
            _db = db;
            _store = store;
            _engine = engine;
            _enc = enc;
            _scope = scope;
            _audit = audit;
            _notify = notify;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? month, int? year, int? departmentId)
        {
            int m = month ?? 11;
            int y = year ?? 2026;

            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails)
                    .ThenInclude(d => d.Employee).ThenInclude(e => e!.Department)
                .Include(p => p.PayrollDetails)
                    .ThenInclude(d => d.TaxCalculationDetail)
                .FirstOrDefaultAsync(p => p.PeriodMonth == m && p.PeriodYear == y);

            DateTime prevDate = new DateTime(y, m, 1).AddMonths(-1);
            var prevPeriod = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails)
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.PeriodMonth == prevDate.Month && p.PeriodYear == prevDate.Year);

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.DepartmentId = departmentId;
            ViewBag.PreviousPeriod = prevPeriod;
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").ToListAsync();
            ViewBag.Timesheet = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == m && t.PeriodYear == y);
            ViewBag.QueuedPayslipsCount = _store.Read().Notifications.Count(n => n.DeliveryStatus == "RetryQueue");

            ViewBag.IsCb = _scope.IsCbRole;
            ViewBag.IsAccountant = _scope.IsAccountant;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsBoard = _scope.IsBoard;

            return View(period);
        }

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

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Edit")]
        public async Task<IActionResult> SaveExplanationNote(int detailId, string? explanationNote)
        {
            var detail = await _db.PayrollDetails.Include(d => d.PayrollPeriod).FirstOrDefaultAsync(d => d.PayrollDetailId == detailId);
            if (detail == null || detail.PayrollPeriod == null || detail.PayrollPeriod.PayrollStatus == "Locked")
            {
                return RedirectToAction(nameof(Index));
            }

            detail.ExplanationNote = explanationNote?.Trim();
            await _db.SaveChangesAsync();
            await _audit.LogAsync("PAYROLL_EXPLAIN_ROW", "PayrollDetails", detailId.ToString(), null, detail.ExplanationNote);
            TempData["Success"] = "Đã lưu ghi chú giải trình dòng bảng lương.";
            return RedirectToAction(nameof(Index), new { month = detail.PayrollPeriod.PeriodMonth, year = detail.PayrollPeriod.PeriodYear });
        }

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

            int invalidCount = period.PayrollDetails.Count(d =>
                (d.NetSalary < 0 && string.IsNullOrWhiteSpace(d.ExplanationNote)) ||
                string.IsNullOrWhiteSpace(d.Employee?.BankAccountEncrypted));

            if (invalidCount > 0)
            {
                TempData["Error"] = $"Không thể trình duyệt: Còn {invalidCount} bản ghi có lương thực lĩnh âm chưa giải trình hoặc thiếu thông tin tài khoản nhận lương";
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

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Payroll, "Approve")]
        public async Task<IActionResult> ApproveStep(int payrollPeriodId, string? rowVersionBase64)
        {
            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails).ThenInclude(d => d.Employee).ThenInclude(e => e!.UserAccount)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == payrollPeriodId);

            if (period == null) return RedirectToAction(nameof(Index));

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

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendQueuedPayslips(int month, int year)
        {
            int retried = _notify.ProcessRetryQueue();
            await _audit.LogAsync("PAYSLIP_RETRY_QUEUE", "Notifications", $"{month:D2}/{year}", null, $"Đã gửi lại {retried} thông báo phiếu lương");
            TempData["Success"] = retried > 0
                ? $"Đã kích hoạt gửi lại thành công {retried} thông báo phiếu lương trong hàng đợi."
                : "Hàng đợi gửi lại hiện không còn phiếu lương tồn đọng (hoặc dịch vụ email vẫn đang ở chế độ tạm gián đoạn).";
            return RedirectToAction(nameof(Index), new { month, year });
        }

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
        /// Màn hình chuyên biệt Đối soát &amp; Tổng hợp Thuế TNCN toàn kỳ (3 phương pháp tính thuế, cảnh báo thiếu MST và xuất Excel).
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> TaxReconciliation(int? month, int? year, string? method)
        {
            int m = month ?? 11;
            int y = year ?? 2026;

            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails)
                    .ThenInclude(d => d.Employee).ThenInclude(e => e!.Department)
                .Include(p => p.PayrollDetails)
                    .ThenInclude(d => d.TaxCalculationDetail)
                .FirstOrDefaultAsync(p => p.PeriodMonth == m && p.PeriodYear == y);

            var missingTaxEmps = await _db.Employees
                .Include(e => e.Department)
                .Where(e => e.WorkStatus != "Resigned" && (e.TaxCode == null || e.TaxCode == ""))
                .OrderBy(e => e.EmployeeCode)
                .ToListAsync();

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.Method = method;
            ViewBag.MissingTaxEmployees = missingTaxEmps;
            ViewBag.TaxBrackets = _store.Read().TaxBrackets.OrderBy(b => b.BracketNumber).ToList();

            return View(period);
        }

        [HttpGet]
        [HasPermission(HrmsModules.Payroll, "Export")]
        public async Task<IActionResult> ExportPitExcel(int month, int year)
        {
            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails).ThenInclude(d => d.Employee).ThenInclude(e => e!.Department)
                .Include(p => p.PayrollDetails).ThenInclude(d => d.TaxCalculationDetail)
                .FirstOrDefaultAsync(p => p.PeriodMonth == month && p.PeriodYear == year);

            if (period == null)
            {
                TempData["Error"] = "Chưa có dữ liệu tính lương/thuế cho kỳ được chọn.";
                return RedirectToAction(nameof(TaxReconciliation), new { month, year });
            }

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add($"ThueTNCN_{month:D2}_{year}");
            string[] headers = { "Mã NV", "Họ và tên", "Mã số thuế", "Phòng ban", "Phương pháp thuế", "Tổng Gross", "Thu nhập miễn thuế", "Thu nhập chịu thuế", "GT Bản thân", "Số NPT", "GT Người phụ thuộc", "GT Bảo hiểm", "Thu nhập tính thuế", "Thuế TNCN khấu trừ" };
            for (int c = 0; c < headers.Length; c++)
            {
                ws.Cell(1, c + 1).Value = headers[c];
                ws.Cell(1, c + 1).Style.Font.Bold = true;
            }

            int r = 2;
            foreach (var d in period.PayrollDetails.OrderBy(x => x.Employee?.EmployeeCode))
            {
                var t = d.TaxCalculationDetail;
                ws.Cell(r, 1).Value = d.Employee?.EmployeeCode;
                ws.Cell(r, 2).Value = d.Employee?.FullName;
                ws.Cell(r, 3).Value = d.Employee?.TaxCode ?? "Chưa cấp";
                ws.Cell(r, 4).Value = d.Employee?.Department?.DepartmentName;
                ws.Cell(r, 5).Value = t?.TaxMethod ?? "Progressive5";
                ws.Cell(r, 6).Value = d.GrossSalary;
                ws.Cell(r, 7).Value = t?.ExemptIncome ?? 0m;
                ws.Cell(r, 8).Value = t?.TaxableIncome ?? 0m;
                ws.Cell(r, 9).Value = t?.PersonalDeduction ?? 0m;
                ws.Cell(r, 10).Value = t?.DependentCount ?? 0;
                ws.Cell(r, 11).Value = t?.DependentDeduction ?? 0m;
                ws.Cell(r, 12).Value = t?.InsuranceDeduction ?? 0m;
                ws.Cell(r, 13).Value = t?.AssessableIncome ?? 0m;
                ws.Cell(r, 14).Value = d.PersonalIncomeTaxAmount;
                r++;
            }
            ws.Columns().AdjustToContents();

            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            return File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BangKeThueTNCN_T{month:D2}_{year}.xlsx");
        }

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

        /// <summary>
        /// Kết xuất định dạng lô thanh toán ngân hàng chuẩn .csv (UTF-8 BOM) bên cạnh tệp .xlsx.
        /// </summary>
        [HttpGet]
        [HasPermission(HrmsModules.Payroll, "Export")]
        public async Task<IActionResult> ExportBankCsv(int payrollPeriodId)
        {
            var period = await _db.PayrollPeriods
                .Include(p => p.PayrollDetails).ThenInclude(d => d.Employee).ThenInclude(e => e!.Department)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == payrollPeriodId);

            if (period == null || period.PayrollStatus != "Locked")
            {
                TempData["Error"] = "Chỉ được phép xuất lô ngân hàng CSV cho kỳ bảng lương Đã khóa sổ.";
                return RedirectToAction(nameof(Index));
            }

            period.IsBankExported = true;
            await _db.SaveChangesAsync();
            await _audit.LogAsync("PAYROLL_EXPORT_BANK_CSV", "PayrollPeriods", $"{period.PeriodMonth:D2}/{period.PeriodYear}", null, "Xuất tệp lô ngân hàng .csv");

            var sb = new StringBuilder();
            sb.AppendLine("STT,MaNV,HoTen,NganHang,SoTaiKhoan,SoTienNetVND,NoiDungChuyenKhoan");
            int stt = 1;
            foreach (var d in period.PayrollDetails.Where(x => x.NetSalary > 0).OrderBy(x => x.Employee?.EmployeeCode))
            {
                string accNo = _enc.Decrypt(d.Employee?.BankAccountEncrypted) ?? "";
                sb.AppendLine($"{stt++},{d.Employee?.EmployeeCode},\"{d.Employee?.FullName}\",\"{d.Employee?.BankName ?? "Vietcombank"}\",{accNo},{d.NetSalary:0},\"Thanh toan luong T{period.PeriodMonth:D2}/{period.PeriodYear} {d.Employee?.EmployeeCode}\"");
            }

            byte[] preamble = Encoding.UTF8.GetPreamble();
            byte[] body = Encoding.UTF8.GetBytes(sb.ToString());
            byte[] combined = preamble.Concat(body).ToArray();
            return File(combined, "text/csv", $"BatchChiLuong_T{period.PeriodMonth:D2}_{period.PeriodYear}.csv");
        }
    }
}
