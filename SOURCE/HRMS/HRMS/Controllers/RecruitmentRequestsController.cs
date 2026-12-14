using System.Text.Json;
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
    /// Lập và phê duyệt yêu cầu tuyển dụng, đính kèm tờ trình vượt định biên, chọn nhân sự thay thế,
    /// gửi lại bản nháp và theo dõi tiến độ tuyển thực tế so với chỉ tiêu.
    /// </summary>
    [HasPermission(HrmsModules.Recruitment, "View")]
    public class RecruitmentRequestsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public RecruitmentRequestsController(
            AppDbContext db,
            AppJsonStore store,
            EncryptionService enc,
            ScopeService scope,
            AuditService audit,
            NotificationService notify,
            IWebHostEnvironment env)
        {
            _db = db;
            _store = store;
            _enc = enc;
            _scope = scope;
            _audit = audit;
            _notify = notify;
            _env = env;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? status, int? departmentId)
        {
            var query = _db.RecruitmentRequests
                .Include(r => r.Position).ThenInclude(p => p!.Department)
                .Include(r => r.RequestedByEmployee)
                .Include(r => r.ApprovedByEmployee)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(r => r.RequestStatus == status);
            }

            if (departmentId.HasValue)
            {
                query = query.Where(r => r.Position != null && r.Position.DepartmentId == departmentId.Value);
            }

            var list = await query.OrderByDescending(r => r.RecruitmentRequestId).ToListAsync();

            var positions = await _db.Positions
                .Include(p => p.Department)
                .Include(p => p.Employees)
                .OrderBy(p => p.PositionTitle)
                .ToListAsync();

            ViewBag.Status = status;
            ViewBag.DepartmentId = departmentId;
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").OrderBy(d => d.DepartmentName).ToListAsync();
            ViewBag.Positions = positions;
            ViewBag.ResignedOrLeavingEmployees = await _db.Employees
                .Where(e => e.WorkStatus == "Resigned" || e.LeaveRequests.Any(l => l.RequestType == "Resignation" && l.RequestStatus != "Rejected"))
                .OrderBy(e => e.FullName)
                .ToListAsync();
            ViewBag.MinRegionalWage = _store.Read().Parameters.RegionalMinWage;
            ViewBag.IsHr = _scope.IsHrRole;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsBoard = _scope.IsBoard;

            return View(list);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Create")]
        public async Task<IActionResult> Create(RecruitmentRequest input, IFormFile? proposalFile, string submitMode = "Submit")
        {
            int requesterId = _scope.CurrentEmployeeId
                ?? (await _db.Employees.Select(e => e.EmployeeId).FirstAsync());

            string nextCode = $"YCTD-{DateTime.Today.Year}-{(await _db.RecruitmentRequests.CountAsync() + 1):D3}";

            if (proposalFile != null && proposalFile.Length > 0)
            {
                string ext = Path.GetExtension(proposalFile.FileName).ToLowerInvariant();
                string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png", ".docx" };
                if (proposalFile.Length <= 5 * 1024 * 1024 && allowed.Contains(ext))
                {
                    string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "recruitment");
                    Directory.CreateDirectory(dir);
                    string fname = $"{Guid.NewGuid():N}{ext}";
                    using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                    await proposalFile.CopyToAsync(stream);
                    input.ProposalFilePath = $"/uploads/recruitment/{fname}";
                }
            }

            if (submitMode == "Draft")
            {
                input.RequestCode = nextCode;
                input.RequestedByEmployeeId = requesterId;
                input.JobDescription = string.IsNullOrWhiteSpace(input.JobDescription) ? "(Bản nháp mô tả công việc)" : input.JobDescription;
                input.CandidateCriteria = string.IsNullOrWhiteSpace(input.CandidateCriteria) ? "(Bản nháp tiêu chuẩn ứng viên)" : input.CandidateCriteria;
                input.SalaryRangeEncrypted = _enc.Encrypt($"{input.SalaryMin}-{input.SalaryMax}");
                input.RequestStatus = "Draft";
                input.CreatedAt = DateTime.Now;

                _db.RecruitmentRequests.Add(input);
                await _db.SaveChangesAsync();
                await _audit.LogAsync("RECRUIT_SAVE_DRAFT", "RecruitmentRequests", nextCode, null, "Lưu bản nháp YCTD");
                TempData["Success"] = $"Đã lưu bản nháp yêu cầu tuyển dụng {nextCode}.";
                return RedirectToAction(nameof(Index));
            }

            decimal minWage = _store.Read().Parameters.RegionalMinWage;
            if (input.PositionId <= 0 ||
                input.Quantity < 1 ||
                string.IsNullOrWhiteSpace(input.JobDescription) ||
                string.IsNullOrWhiteSpace(input.CandidateCriteria) ||
                input.SalaryMax < input.SalaryMin ||
                input.SalaryMin < minWage)
            {
                TempData["Error"] = "Vui lòng nhập đầy đủ thông tin bắt buộc và đảm bảo khung lương hợp lệ, không thấp hơn lương tối thiểu vùng.";
                return RedirectToAction(nameof(Index));
            }

            if (input.ExpectedStartDate.Date < DateTime.Today.AddDays(15) && !input.IsUrgentConfirmed)
            {
                TempData["Error"] = "Thời gian chuẩn bị tuyển dụng tối thiểu phải từ 15 ngày trở lên. Trường hợp tuyển khẩn cấp cần có xác nhận của bộ phận Nhân sự.";
                return RedirectToAction(nameof(Index));
            }

            var position = await _db.Positions.FirstOrDefaultAsync(p => p.PositionId == input.PositionId);
            if (position == null)
            {
                TempData["Error"] = "Không tìm thấy vị trí chức danh.";
                return RedirectToAction(nameof(Index));
            }

            int currentHeadcount = await _db.Employees.CountAsync(e => e.PositionId == position.PositionId && e.WorkStatus != "Resigned");
            int openRecruitingQty = await _db.RecruitmentRequests
                .Where(r => r.PositionId == position.PositionId &&
                            (r.RequestStatus == "PendingHrDirector" || r.RequestStatus == "PendingBoard" || r.RequestStatus == "Approved"))
                .SumAsync(r => (int?)r.Quantity) ?? 0;

            int projectedHeadcount = currentHeadcount + openRecruitingQty + input.Quantity;
            bool isOverQuota = projectedHeadcount > position.HeadcountLimit;

            if (isOverQuota)
            {
                if (string.IsNullOrWhiteSpace(input.OverHeadcountReason) || input.OverHeadcountReason.Trim().Length < 50)
                {
                    TempData["Error"] = $"Số lượng tuyển dụng vượt định biên đã phê duyệt của vị trí {position.PositionTitle} (Dự kiến {projectedHeadcount} / Định biên {position.HeadcountLimit}). Yêu cầu này bắt buộc phải nhập 'Giải trình lý do tuyển vượt định biên' tối thiểu 50 ký tự để trình Ban Giám đốc phê duyệt.";
                    return RedirectToAction(nameof(Index));
                }
            }

            input.RequestCode = nextCode;
            input.RequestedByEmployeeId = requesterId;
            input.DeadlineDate = input.ExpectedStartDate.AddDays(-2);
            input.IsOverHeadcount = isOverQuota;
            input.SalaryRangeEncrypted = _enc.Encrypt($"{input.SalaryMin}-{input.SalaryMax}");
            input.CreatedAt = DateTime.Now;
            input.RequestStatus = isOverQuota ? "PendingBoard" : "PendingHrDirector";

            _db.RecruitmentRequests.Add(input);
            await _db.SaveChangesAsync();

            await _audit.LogAsync("RECRUIT_SUBMIT", "RecruitmentRequests", nextCode, null,
                $"Pos={position.PositionCode}; Qty={input.Quantity}; OverQuota={isOverQuota}; Status={input.RequestStatus}");

            string targetApprover = isOverQuota ? "giamdoc" : "gdnhansu";
            bool sent = await _notify.SendAsync(targetApprover,
                $"Phê duyệt Yêu cầu tuyển dụng {nextCode}" + (isOverQuota ? " [Vượt định biên]" : ""),
                $"Vị trí: {position.PositionTitle}, Số lượng: {input.Quantity}.");

            if (!sent)
            {
                TempData["Warning"] = "Yêu cầu tuyển dụng đã được lưu thành công; thông báo duyệt đang trong hàng đợi gửi lại.";
            }
            else
            {
                TempData["Success"] = isOverQuota
                    ? "Đã gửi đề xuất tuyển dụng vượt định biên chờ Ban Giám đốc phê duyệt."
                    : "Tạo yêu cầu tuyển dụng thành công";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Create")]
        public async Task<IActionResult> SubmitDraft(int id)
        {
            var req = await _db.RecruitmentRequests.Include(r => r.Position).FirstOrDefaultAsync(r => r.RecruitmentRequestId == id);
            if (req == null || req.RequestStatus != "Draft" || req.Position == null)
            {
                return RedirectToAction(nameof(Index));
            }

            int currentHeadcount = await _db.Employees.CountAsync(e => e.PositionId == req.PositionId && e.WorkStatus != "Resigned");
            int openRecruitingQty = await _db.RecruitmentRequests
                .Where(r => r.PositionId == req.PositionId && r.RecruitmentRequestId != req.RecruitmentRequestId &&
                            (r.RequestStatus == "PendingHrDirector" || r.RequestStatus == "PendingBoard" || r.RequestStatus == "Approved"))
                .SumAsync(r => (int?)r.Quantity) ?? 0;

            bool isOverQuota = (currentHeadcount + openRecruitingQty + req.Quantity) > req.Position.HeadcountLimit;
            if (isOverQuota && (string.IsNullOrWhiteSpace(req.OverHeadcountReason) || req.OverHeadcountReason.Trim().Length < 50))
            {
                TempData["Error"] = "Phiếu vượt định biên cần bổ sung giải trình từ 50 ký tự trở lên trước khi gửi trình duyệt.";
                return RedirectToAction(nameof(Index));
            }

            req.IsOverHeadcount = isOverQuota;
            req.RequestStatus = isOverQuota ? "PendingBoard" : "PendingHrDirector";
            await _db.SaveChangesAsync();
            await _notify.SendAsync(isOverQuota ? "giamdoc" : "gdnhansu", $"Trình duyệt YCTD {req.RequestCode}", $"Vị trí {req.Position.PositionTitle} ({req.Quantity} chỉ tiêu).");
            TempData["Success"] = $"Đã trình duyệt yêu cầu tuyển dụng {req.RequestCode}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Approve")]
        public async Task<IActionResult> Decide(int id, bool approve, string? rejectReason)
        {
            var req = await _db.RecruitmentRequests.Include(r => r.Position).FirstOrDefaultAsync(r => r.RecruitmentRequestId == id);
            if (req == null) return RedirectToAction(nameof(Index));

            if (req.IsOverHeadcount && !_scope.IsBoard)
            {
                TempData["Error"] = "Yêu cầu tuyển dụng vượt định biên bắt buộc phải do Ban Giám đốc phê duyệt.";
                return RedirectToAction(nameof(Index));
            }

            req.ApprovedByEmployeeId = _scope.CurrentEmployeeId;
            if (approve)
            {
                req.RequestStatus = "Approved";
                await _db.SaveChangesAsync();
                await _audit.LogAsync("RECRUIT_APPROVE", "RecruitmentRequests", req.RequestCode, null, "Approved");
                await _notify.SendAsync("nhansu", $"YCTD {req.RequestCode} đã được phê duyệt", "Bộ phận Tuyển dụng có thể tiếp nhận hồ sơ ứng viên.");
                TempData["Success"] = $"Đã phê duyệt yêu cầu tuyển dụng {req.RequestCode}.";
            }
            else
            {
                req.RequestStatus = "Rejected";
                req.RejectReason = string.IsNullOrWhiteSpace(rejectReason) ? "Không phê duyệt kế hoạch định biên" : rejectReason.Trim();
                await _db.SaveChangesAsync();
                await _audit.LogAsync("RECRUIT_REJECT", "RecruitmentRequests", req.RequestCode, null, req.RejectReason);
                TempData["Warning"] = $"Đã từ chối yêu cầu tuyển dụng {req.RequestCode}.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
