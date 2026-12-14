using System.Text;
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
    /// Kho ứng viên tập trung (sàng lọc phễu ứng tuyển, tải CV), tổ chức phỏng vấn đa vòng kèm xuất tệp lịch hẹn .ics,
    /// và quy trình 3 bước Thư mời nhận việc: Dự thảo Offer -> Giám đốc Nhân sự phê duyệt -> In Thư mời A4 & Ghi nhận phản hồi ứng viên.
    /// </summary>
    [HasPermission(HrmsModules.Recruitment, "View")]
    public class CandidatesController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public class CandidatePoolRow
        {
            public RecruitmentRequest Request { get; set; } = null!;
            public CandidateItem Candidate { get; set; } = null!;
        }

        public CandidatesController(
            AppDbContext db,
            AppJsonStore store,
            ScopeService scope,
            AuditService audit,
            NotificationService notify,
            IWebHostEnvironment env)
        {
            _db = db;
            _store = store;
            _scope = scope;
            _audit = audit;
            _notify = notify;
            _env = env;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? requestId, string? search, string? stage)
        {
            var approvedReqs = await _db.RecruitmentRequests
                .Include(r => r.Position).ThenInclude(p => p!.Department)
                .Where(r => r.RequestStatus == "Approved" || r.RequestStatus == "Closed")
                .OrderByDescending(r => r.RecruitmentRequestId)
                .ToListAsync();

            var selectedReq = requestId.HasValue
                ? approvedReqs.FirstOrDefault(r => r.RecruitmentRequestId == requestId.Value)
                : approvedReqs.FirstOrDefault();

            var poolRows = new List<CandidatePoolRow>();
            var targetReqs = requestId == 0 ? approvedReqs : (selectedReq != null ? new List<RecruitmentRequest> { selectedReq } : approvedReqs);

            foreach (var r in targetReqs)
            {
                var cList = string.IsNullOrEmpty(r.CandidatesJson)
                    ? new List<CandidateItem>()
                    : (JsonSerializer.Deserialize<List<CandidateItem>>(r.CandidatesJson) ?? new());

                foreach (var c in cList)
                {
                    if (!string.IsNullOrWhiteSpace(search))
                    {
                        string kw = search.Trim();
                        bool match = c.FullName.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                                     c.Email.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                                     c.Phone.Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                                     c.CandidateId.Contains(kw, StringComparison.OrdinalIgnoreCase);
                        if (!match) continue;
                    }
                    if (!string.IsNullOrWhiteSpace(stage) && c.Status != stage) continue;

                    poolRows.Add(new CandidatePoolRow { Request = r, Candidate = c });
                }
            }

            ViewBag.ApprovedRequests = approvedReqs;
            ViewBag.SelectedRequest = requestId == 0 ? null : selectedReq;
            ViewBag.RequestIdFilter = requestId;
            ViewBag.Search = search;
            ViewBag.Stage = stage;
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.Interviewers = await _db.Employees.Where(e => e.WorkStatus == "Active").OrderBy(e => e.FullName).ToListAsync();

            return View(poolRows);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Create")]
        public async Task<IActionResult> AddCandidate(
            int requestId,
            string fullName,
            DateTime dob,
            string gender,
            string email,
            string phone,
            string education,
            string? sourceChannel,
            string? cvNote,
            IFormFile? cvFile)
        {
            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            string? savedCvPath = null;
            if (cvFile != null && cvFile.Length > 0)
            {
                string ext = Path.GetExtension(cvFile.FileName).ToLowerInvariant();
                string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png", ".docx" };
                if (cvFile.Length <= 5 * 1024 * 1024 && allowed.Contains(ext))
                {
                    string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "cvs");
                    Directory.CreateDirectory(dir);
                    string fname = $"{Guid.NewGuid():N}{ext}";
                    using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                    await cvFile.CopyToAsync(stream);
                    savedCvPath = $"/uploads/cvs/{fname}";
                }
            }

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = new CandidateItem
            {
                FullName = (fullName ?? "").Trim(),
                DateOfBirth = dob,
                Gender = gender,
                Email = (email ?? "").Trim(),
                Phone = (phone ?? "").Trim(),
                Education = string.IsNullOrWhiteSpace(education) ? "Đại học" : education.Trim(),
                SourceChannel = string.IsNullOrWhiteSpace(sourceChannel) ? "Website tuyển dụng" : sourceChannel.Trim(),
                CvNote = cvNote,
                CvFilePath = savedCvPath,
                Status = "Applied"
            };
            list.Add(cand);

            req.CandidatesJson = JsonSerializer.Serialize(list);
            await _db.SaveChangesAsync();
            await _audit.LogAsync("CANDIDATE_ADD", "RecruitmentRequests", req.RequestCode, null, $"Thêm ứng viên {cand.FullName}");
            TempData["Success"] = $"Đã thêm hồ sơ ứng viên {cand.FullName} vào kho tuyển dụng.";
            return RedirectToAction(nameof(Index), new { requestId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> UpdateStage(int requestId, string candidateId, string newStage, string? note)
        {
            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand != null)
            {
                string oldStage = cand.Status;
                cand.Status = newStage;
                if (!string.IsNullOrWhiteSpace(note)) cand.StatusNote = note.Trim();
                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();
                await _audit.LogAsync("CANDIDATE_STAGE_UPDATE", "RecruitmentRequests", candidateId, oldStage, newStage);
                TempData["Success"] = $"Đã chuyển trạng thái sàng lọc của {cand.FullName} sang {newStage}.";
            }
            return RedirectToAction(nameof(Index), new { requestId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> ScheduleInterview(int requestId, string candidateId, string roundName, int interviewerId, DateTime startTime, int durationMinutes = 60, string location = "Phòng họp A2")
        {
            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            DateTime endTime = startTime.AddMinutes(Math.Max(15, durationMinutes));
            if (endTime <= startTime)
            {
                TempData["Error"] = "Khung giờ phỏng vấn không hợp lệ.";
                return RedirectToAction(nameof(Index), new { requestId });
            }

            var allReqs = await _db.RecruitmentRequests.Where(r => r.CandidatesJson != null).ToListAsync();
            foreach (var r in allReqs)
            {
                var cList = JsonSerializer.Deserialize<List<CandidateItem>>(r.CandidatesJson!) ?? new();
                bool conflict = cList.SelectMany(c => c.Interviews).Any(iv =>
                    iv.InterviewerEmployeeId == interviewerId &&
                    iv.Result == "Scheduled" &&
                    startTime < iv.EndTime &&
                    endTime > iv.StartTime);

                if (conflict)
                {
                    TempData["Error"] = "Trùng lịch phỏng vấn: Người phỏng vấn đã có lịch phỏng vấn ứng viên khác trong khung giờ này.";
                    return RedirectToAction(nameof(Index), new { requestId });
                }
            }

            var interviewer = await _db.Employees.FindAsync(interviewerId);
            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand != null)
            {
                cand.Interviews.Add(new InterviewItem
                {
                    RoundNumber = cand.Interviews.Count + 1,
                    RoundName = string.IsNullOrWhiteSpace(roundName) ? "Phỏng vấn chuyên môn" : roundName.Trim(),
                    InterviewerEmployeeId = interviewerId,
                    InterviewerName = interviewer?.FullName ?? "Hội đồng PV",
                    StartTime = startTime,
                    EndTime = endTime,
                    Location = string.IsNullOrWhiteSpace(location) ? "Phòng họp A2" : location.Trim(),
                    Result = "Scheduled"
                });
                cand.Status = "InterviewScheduled";

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();

                await _audit.LogAsync("INTERVIEW_SCHEDULE", "RecruitmentRequests", candidateId, null, $"{roundName} lúc {startTime:dd/MM HH:mm}");
                await _notify.SendAsync("truongphong", $"Thư mời Hội đồng phỏng vấn ({cand.FullName})", $"Thời gian: {startTime:dd/MM/yyyy HH:mm} tại {location}. Tải tệp lịch hẹn .ics trên hệ thống.");
                TempData["Success"] = $"Đã lên lịch phỏng vấn vòng {cand.Interviews.Count} cho {cand.FullName} (Hỗ trợ tải tệp lịch hẹn .ics).";
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }

        /// <summary>
        /// Sinh tệp lịch hẹn chuẩn iCalendar (.ics) cho vòng phỏng vấn để đồng bộ Outlook / Google Calendar.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> DownloadIcs(int requestId, string candidateId, int roundNumber = 1)
        {
            var req = await _db.RecruitmentRequests.Include(r => r.Position).FirstOrDefaultAsync(r => r.RecruitmentRequestId == requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            var iv = cand?.Interviews.FirstOrDefault(x => x.RoundNumber == roundNumber) ?? cand?.Interviews.LastOrDefault();
            if (cand == null || iv == null) return RedirectToAction(nameof(Index), new { requestId });

            string uid = $"{cand.CandidateId}-R{iv.RoundNumber}@thanglongtech.vn";
            var sb = new StringBuilder();
            sb.AppendLine("BEGIN:VCALENDAR");
            sb.AppendLine("VERSION:2.0");
            sb.AppendLine("PRODID:-//Thang Long HRMS//Interview Calendar//VI");
            sb.AppendLine("BEGIN:VEVENT");
            sb.AppendLine($"UID:{uid}");
            sb.AppendLine($"DTSTAMP:{DateTime.UtcNow:yyyyMMddTHHmmssZ}");
            sb.AppendLine($"DTSTART:{iv.StartTime.ToUniversalTime():yyyyMMddTHHmmssZ}");
            sb.AppendLine($"DTEND:{iv.EndTime.ToUniversalTime():yyyyMMddTHHmmssZ}");
            sb.AppendLine($"SUMMARY:Phong van Vong {iv.RoundNumber} ({iv.RoundName}) - {cand.FullName}");
            sb.AppendLine($"LOCATION:{iv.Location}");
            sb.AppendLine($"DESCRIPTION:Vi tri: {req.Position?.PositionTitle} | Nguoi phong van: {iv.InterviewerName} | Ung vien: {cand.FullName} ({cand.Phone})");
            sb.AppendLine("END:VEVENT");
            sb.AppendLine("END:VCALENDAR");

            byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
            return File(bytes, "text/calendar", $"LichPhongVan_{cand.CandidateId}_V{iv.RoundNumber}.ics");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EvaluateInterview(int requestId, string candidateId, decimal score, string evaluationNote, string outcome)
        {
            if (score < 0 || score > 100 || string.IsNullOrWhiteSpace(evaluationNote))
            {
                TempData["Error"] = "Điểm phỏng vấn phải nằm trong khoảng 0 - 100 và bắt buộc có nhận xét chuyên môn.";
                return RedirectToAction(nameof(Index), new { requestId });
            }

            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            var latestIv = cand?.Interviews.LastOrDefault();
            if (cand != null && latestIv != null)
            {
                latestIv.Score = score;
                latestIv.EvaluationNote = evaluationNote.Trim();
                latestIv.Result = outcome;
                cand.Status = outcome == "Passed" ? "InterviewPassed" : (outcome == "NextRound" ? "Screening" : "InterviewFailed");

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();
                await _audit.LogAsync("INTERVIEW_EVALUATE", "RecruitmentRequests", candidateId, null, $"Score={score}; Result={outcome}");
                TempData["Success"] = $"Đã lưu kết quả phỏng vấn ứng viên {cand.FullName}: {outcome} ({score} điểm).";
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }

        /// <summary>
        /// Bước 1 quy trình Offer: Chuyên viên Nhân sự lập dự thảo Thư mời nhận việc trình Giám đốc Nhân sự phê duyệt.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> DraftOffer(int requestId, string candidateId, decimal officialSalary, decimal probationSalary, int probationDays, DateTime onboardDate)
        {
            if (probationSalary < officialSalary * 0.85m)
            {
                TempData["Error"] = "Lương thử việc trên Thư mời nhận việc phải tối thiểu bằng 85% mức lương chính thức.";
                return RedirectToAction(nameof(Index), new { requestId });
            }

            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand != null)
            {
                cand.OfferOfficialSalary = officialSalary;
                cand.OfferProbationSalary = probationSalary;
                cand.ProbationDays = probationDays;
                cand.ExpectedOnboardDate = onboardDate;
                cand.OriginalOfferOnboardDate = onboardDate;
                cand.OfferApprovalStatus = "PendingHrDirector";
                cand.Status = "OfferPendingApproval";

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();

                await _notify.SendAsync("gdnhansu", $"Phê duyệt Thư mời nhận việc: {cand.FullName}", $"Lương chính thức đề xuất: {officialSalary:N0} VND, Ngày nhận việc: {onboardDate:dd/MM/yyyy}.");
                await _audit.LogAsync("OFFER_DRAFT_SUBMIT", "RecruitmentRequests", candidateId, null, $"Trình GĐNS duyệt Offer {officialSalary:N0} VND");
                TempData["Success"] = $"Đã lập dự thảo Thư mời nhận việc cho {cand.FullName} và trình Giám đốc Nhân sự phê duyệt.";
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }

        /// <summary>
        /// Bước 2 quy trình Offer: Giám đốc Nhân sự phê duyệt hoặc từ chối Thư mời nhận việc.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Approve")]
        public async Task<IActionResult> DecideOffer(int requestId, string candidateId, bool approve, string? rejectReason)
        {
            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand != null)
            {
                if (approve)
                {
                    cand.OfferApprovalStatus = "Approved";
                    cand.OfferApprovedBy = _scope.CurrentUsername;
                    cand.OfferApprovedAt = DateTime.Now;
                    cand.Status = "OfferApproved";
                    await _notify.SendAsync("nhansu", $"GĐ Nhân sự đã duyệt Offer của {cand.FullName}", "Chuyên viên Nhân sự có thể in/gửi Thư mời nhận việc và xác nhận phản hồi của ứng viên.");
                    TempData["Success"] = $"Giám đốc Nhân sự đã phê duyệt Thư mời nhận việc cho {cand.FullName}.";
                }
                else
                {
                    cand.OfferApprovalStatus = "Rejected";
                    cand.OfferRejectReason = string.IsNullOrWhiteSpace(rejectReason) ? "Cần điều chỉnh lại mức lương đề xuất" : rejectReason.Trim();
                    cand.Status = "InterviewPassed";
                    TempData["Warning"] = $"Đã yêu cầu điều chỉnh lại dự thảo Offer của {cand.FullName}.";
                }

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();
                await _audit.LogAsync(approve ? "OFFER_HRDIR_APPROVE" : "OFFER_HRDIR_REJECT", "RecruitmentRequests", candidateId, null, cand.OfferApprovalStatus);
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }

        /// <summary>
        /// Bước 3 quy trình Offer: Ghi nhận phản hồi của ứng viên (Đồng ý nhận việc -> Chờ tiếp nhận; Từ chối -> Lưu kho tiềm năng).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> RecordOfferResponse(int requestId, string candidateId, bool accepted, string? note)
        {
            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand != null)
            {
                cand.CandidateOfferResponse = accepted ? "Accepted" : "Declined";
                cand.Status = accepted ? "WaitingOnboard" : "OfferDeclined";
                if (!string.IsNullOrWhiteSpace(note)) cand.StatusNote = note.Trim();

                if (accepted && cand.OnboardingChecklist.Count == 0)
                {
                    cand.OnboardingChecklist = CreateDefaultOnboardingChecklist();
                }

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();

                await _audit.LogAsync(accepted ? "OFFER_CANDIDATE_ACCEPTED" : "OFFER_CANDIDATE_DECLINED", "RecruitmentRequests", candidateId, null, cand.Status);
                TempData["Success"] = accepted
                    ? $"Ứng viên {cand.FullName} đã đồng ý nhận việc! Hồ sơ đã chuyển sang Danh sách chờ tiếp nhận."
                    : $"Đã ghi nhận ứng viên {cand.FullName} từ chối Thư mời nhận việc.";
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }

        /// <summary>
        /// Luồng phát hành nhanh (tương thích khi Giám đốc NS trực tiếp phát hành và xác nhận Offer).
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> SendAndAcceptOffer(int requestId, string candidateId, decimal officialSalary, decimal probationSalary, int probationDays, DateTime onboardDate)
        {
            if (probationSalary < officialSalary * 0.85m)
            {
                TempData["Error"] = "Lương thử việc trên Thư mời nhận việc phải tối thiểu bằng 85% mức lương chính thức.";
                return RedirectToAction(nameof(Index), new { requestId });
            }

            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand != null)
            {
                cand.OfferOfficialSalary = officialSalary;
                cand.OfferProbationSalary = probationSalary;
                cand.ProbationDays = probationDays;
                cand.ExpectedOnboardDate = onboardDate;
                cand.OriginalOfferOnboardDate = onboardDate;
                cand.OfferApprovalStatus = "Approved";
                cand.CandidateOfferResponse = "Accepted";
                cand.Status = "WaitingOnboard";
                if (cand.OnboardingChecklist.Count == 0)
                {
                    cand.OnboardingChecklist = CreateDefaultOnboardingChecklist();
                }

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();

                await _audit.LogAsync("OFFER_ACCEPTED", "RecruitmentRequests", candidateId, null,
                    $"Offer {cand.FullName}: Lương CT={officialSalary:N0}, TV={probationSalary:N0}, Ngày nhận={onboardDate:yyyy-MM-dd}");
                await _notify.SendAsync("nhansu", $"Ứng viên {cand.FullName} đã xác nhận Offer", "Đã chuyển sang Danh sách chờ tiếp nhận.");

                TempData["Success"] = $"Đã phát hành Offer và chuyển {cand.FullName} sang Danh sách chờ tiếp nhận.";
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }

        [HttpGet]
        public async Task<IActionResult> PrintOffer(int requestId, string candidateId)
        {
            var req = await _db.RecruitmentRequests
                .Include(r => r.Position).ThenInclude(p => p!.Department)
                .FirstOrDefaultAsync(r => r.RecruitmentRequestId == requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand == null) return RedirectToAction(nameof(Index), new { requestId });

            ViewBag.Request = req;
            ViewBag.Template = _store.Read().PrintTemplates.FirstOrDefault(t => t.TemplateCode == "OFFER") ?? new PrintTemplateItem();
            return View(cand);
        }

        public static List<OnboardingChecklistItem> CreateDefaultOnboardingChecklist() => new()
        {
            new() { Code = "OB-01", TaskName = "Thu nhận bản sao công chứng CCCD, Bằng cấp, Giấy khám sức khỏe", OwnerUnit = "Phòng Nhân sự", IsCompleted = true },
            new() { Code = "OB-02", TaskName = "Cấp phát máy tính làm việc và thẻ từ ra vào văn phòng", OwnerUnit = "Hành chính - IT", IsCompleted = true },
            new() { Code = "OB-03", TaskName = "Khởi tạo tài khoản hệ thống và Email doanh nghiệp", OwnerUnit = "Quản trị hệ thống", IsCompleted = false },
            new() { Code = "OB-04", TaskName = "Ghi danh khóa Đào tạo Hội nhập Nhân sự mới", OwnerUnit = "Bộ phận Đào tạo", IsCompleted = false }
        };
    }
}
