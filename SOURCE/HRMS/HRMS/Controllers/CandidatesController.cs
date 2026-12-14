using System.Text.Json;
using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Quản lý hồ sơ ứng viên, tổ chức phỏng vấn ứng viên (kiểm tra trùng lịch và chấm điểm)
    /// và phát hành, xác nhận thư mời nhận việc (Offer).
    /// </summary>
    [HasPermission(HrmsModules.Recruitment, "View")]
    public class CandidatesController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public CandidatesController(AppDbContext db, AuditService audit, NotificationService notify)
        {
            _db = db;
            _audit = audit;
            _notify = notify;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? requestId)
        {
            var approvedReqs = await _db.RecruitmentRequests
                .Include(r => r.Position).ThenInclude(p => p!.Department)
                .Where(r => r.RequestStatus == "Approved")
                .OrderByDescending(r => r.RecruitmentRequestId)
                .ToListAsync();

            var selectedReq = requestId.HasValue
                ? approvedReqs.FirstOrDefault(r => r.RecruitmentRequestId == requestId.Value)
                : approvedReqs.FirstOrDefault();

            var candidates = selectedReq != null && !string.IsNullOrEmpty(selectedReq.CandidatesJson)
                ? (JsonSerializer.Deserialize<List<CandidateItem>>(selectedReq.CandidatesJson) ?? new())
                : new List<CandidateItem>();

            ViewBag.ApprovedRequests = approvedReqs;
            ViewBag.SelectedRequest = selectedReq;
            ViewBag.Interviewers = await _db.Employees.Where(e => e.WorkStatus == "Active").OrderBy(e => e.FullName).ToListAsync();

            return View(candidates);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Create")]
        public async Task<IActionResult> AddCandidate(int requestId, string fullName, DateTime dob, string gender, string email, string phone, string education, string? cvNote)
        {
            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = new CandidateItem
            {
                FullName = (fullName ?? "").Trim(),
                DateOfBirth = dob,
                Gender = gender,
                Email = (email ?? "").Trim(),
                Phone = (phone ?? "").Trim(),
                Education = education,
                CvNote = cvNote,
                Status = "Applied"
            };
            list.Add(cand);

            req.CandidatesJson = JsonSerializer.Serialize(list);
            await _db.SaveChangesAsync();
            await _audit.LogAsync("CANDIDATE_ADD", "RecruitmentRequests", req.RequestCode, null, $"Thêm ứng viên {cand.FullName}");
            TempData["Success"] = $"Đã thêm hồ sơ ứng viên {cand.FullName}.";
            return RedirectToAction(nameof(Index), new { requestId });
        }

        /// <summary>
        /// Lên lịch phỏng vấn, kiểm tra trùng khung giờ của người phỏng vấn và gửi thông báo hội đồng.
        /// </summary>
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

            // Kiểm tra trùng lịch phỏng vấn của người phỏng vấn trên toàn bộ các phiếu tuyển dụng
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
                    RoundName = roundName,
                    InterviewerEmployeeId = interviewerId,
                    InterviewerName = interviewer?.FullName ?? "Hội đồng PV",
                    StartTime = startTime,
                    EndTime = endTime,
                    Location = location,
                    Result = "Scheduled"
                });
                cand.Status = "InterviewScheduled";

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();

                await _audit.LogAsync("INTERVIEW_SCHEDULE", "RecruitmentRequests", candidateId, null, $"{roundName} lúc {startTime:dd/MM HH:mm}");
                await _notify.SendAsync("truongphong", $"Thư mời Hội đồng phỏng vấn ({cand.FullName})", $"Thời gian: {startTime:dd/MM/yyyy HH:mm} tại {location}.");
                TempData["Success"] = $"Đã lên lịch phỏng vấn cho {cand.FullName} và gửi thông báo hội đồng.";
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }

        /// <summary>
        /// Nhập phiếu điểm đánh giá phỏng vấn (0..100) và kết luận Đạt / Vòng tiếp / Không đạt.
        /// </summary>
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
                cand.Status = outcome == "Passed" ? "InterviewPassed" : (outcome == "NextRound" ? "Applied" : "InterviewFailed");

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();
                await _audit.LogAsync("INTERVIEW_EVALUATE", "RecruitmentRequests", candidateId, null, $"Score={score}; Result={outcome}");
                TempData["Success"] = $"Đã lưu kết quả phỏng vấn ứng viên {cand.FullName}: {outcome} ({score} điểm).";
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }

        /// <summary>
        /// Phát hành Thư mời nhận việc (Offer Letter) và xác nhận ứng viên đồng ý nhận việc để chuyển sang Chờ tiếp nhận.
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
                cand.Status = "WaitingOnboard";

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();

                await _audit.LogAsync("OFFER_ACCEPTED", "RecruitmentRequests", candidateId, null,
                    $"Offer {cand.FullName}: Lương CT={officialSalary:N0}, TV={probationSalary:N0}, Ngày nhận={onboardDate:yyyy-MM-dd}");
                await _notify.SendAsync("nhansu", $"Ứng viên {cand.FullName} đã xác nhận Offer", "Đã chuyển sang Danh sách chờ tiếp nhận.");

                TempData["Success"] = $"Đã phát hành Offer và chuyển {cand.FullName} sang Danh sách chờ tiếp nhận.";
            }

            return RedirectToAction(nameof(Index), new { requestId });
        }
    }
}
