using System.Text.Json;
using System.Text.RegularExpressions;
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
    /// Tiếp nhận nhân sự mới (Onboarding): tải tệp scan hồ sơ pháp lý/sức khỏe, danh mục kiểm tra tiếp nhận (Onboarding Checklist),
    /// tạo Hồ sơ nhân viên 360°, Hợp đồng thử việc, Sổ BHXH (nếu đã có mã 10 số), Tài khoản hệ thống, ghi danh khóa đào tạo hội nhập
    /// và tự động đóng phiếu tuyển dụng khi tuyển đủ chỉ tiêu.
    /// </summary>
    [HasPermission(HrmsModules.Recruitment, "View")]
    public class OnboardingController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public OnboardingController(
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

        public class WaitingCandidateRow
        {
            public RecruitmentRequest Request { get; set; } = null!;
            public CandidateItem Candidate { get; set; } = null!;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var reqs = await _db.RecruitmentRequests
                .Include(r => r.Position).ThenInclude(p => p!.Department)
                .Where(r => r.CandidatesJson != null)
                .ToListAsync();

            var rows = new List<WaitingCandidateRow>();
            foreach (var r in reqs)
            {
                var list = JsonSerializer.Deserialize<List<CandidateItem>>(r.CandidatesJson!) ?? new();
                foreach (var c in list.Where(x => x.Status == "WaitingOnboard" || x.Status == "Onboarded" || x.Status == "NoShow"))
                {
                    if (c.OnboardingChecklist.Count == 0)
                    {
                        c.OnboardingChecklist = CandidatesController.CreateDefaultOnboardingChecklist();
                    }
                    rows.Add(new WaitingCandidateRow { Request = r, Candidate = c });
                }
            }

            return View(rows);
        }

        [HttpGet]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> Process(int requestId, string candidateId)
        {
            var req = await _db.RecruitmentRequests
                .Include(r => r.Position).ThenInclude(p => p!.Department)
                .FirstOrDefaultAsync(r => r.RecruitmentRequestId == requestId);

            if (req == null) return RedirectToAction(nameof(Index));
            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId && c.Status == "WaitingOnboard");
            if (cand == null) return RedirectToAction(nameof(Index));

            if (cand.OnboardingChecklist.Count == 0)
            {
                cand.OnboardingChecklist = CandidatesController.CreateDefaultOnboardingChecklist();
            }

            ViewBag.Request = req;
            return View(cand);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> CompleteOnboarding(
            int requestId,
            string candidateId,
            string? nationalId,
            DateTime? issueDate,
            string? issuePlace,
            string? taxCode,
            string? bankAccount,
            string? bankName,
            string? socialInsuranceNumber,
            int probationDays,
            decimal officialSalary,
            decimal probationSalary,
            List<string>? completedChecklistCodes,
            IFormFile? scanFile,
            bool dataProcessingConsent = false)
        {
            var req = await _db.RecruitmentRequests
                .Include(r => r.Position).ThenInclude(p => p!.Department)
                .FirstOrDefaultAsync(r => r.RecruitmentRequestId == requestId);

            if (req == null || req.Position == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId && c.Status == "WaitingOnboard");
            if (cand == null) return RedirectToAction(nameof(Index));

            if (cand.OnboardingChecklist.Count == 0)
            {
                cand.OnboardingChecklist = CandidatesController.CreateDefaultOnboardingChecklist();
            }

            ViewBag.Request = req;

            if (!dataProcessingConsent)
            {
                TempData["Error"] = "Không thể tiếp nhận: Bắt buộc có xác nhận đồng ý xử lý dữ liệu cá nhân theo Nghị định 13/2023/NĐ-CP và đầy đủ hồ sơ pháp lý.";
                return View("Process", cand);
            }

            string cleanCccd = (nationalId ?? "").Trim();
            string cleanTax = (taxCode ?? "").Trim();
            string cleanBhxh = (socialInsuranceNumber ?? "").Trim();
            string encCccd = _enc.Encrypt(cleanCccd);

            bool cccdInvalid = !Regex.IsMatch(cleanCccd, @"^\d{12}$");
            bool taxInvalid = !string.IsNullOrEmpty(cleanTax) && !Regex.IsMatch(cleanTax, @"^(\d{10}|\d{13})$");
            bool bhxhInvalid = !string.IsNullOrEmpty(cleanBhxh) && !Regex.IsMatch(cleanBhxh, @"^\d{10}$");
            bool cccdExistsActive = !cccdInvalid && await _db.Employees.AnyAsync(e =>
                e.NationalIdEncrypted == encCccd && e.WorkStatus != "Resigned");

            if (cccdInvalid || taxInvalid || bhxhInvalid || cccdExistsActive)
            {
                TempData["Error"] = "Số CCCD (12 số), Mã số thuế (10/13 số) hoặc Mã BHXH (10 số) không hợp lệ, hoặc CCCD đã tồn tại trong hệ thống nhân sự đang làm việc.";
                return View("Process", cand);
            }

            int maxProbDays = ContractsController.GetMaxProbationDays(req.Position.EducationLevel);
            if (probationDays <= 0 || probationDays > maxProbDays || probationSalary < officialSalary * 0.85m)
            {
                TempData["Error"] = "Thời gian thử việc hoặc mức lương thử việc vi phạm quy định Bộ luật Lao động 2019.";
                return View("Process", cand);
            }

            string? savedScanPath = null;
            if (scanFile != null && scanFile.Length > 0)
            {
                string ext = Path.GetExtension(scanFile.FileName).ToLowerInvariant();
                string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png" };
                if (scanFile.Length <= 5 * 1024 * 1024 && allowed.Contains(ext))
                {
                    string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "onboarding");
                    Directory.CreateDirectory(dir);
                    string fname = $"{Guid.NewGuid():N}{ext}";
                    using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                    await scanFile.CopyToAsync(stream);
                    savedScanPath = $"/uploads/onboarding/{fname}";
                }
            }

            using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                DateTime hireDate = cand.ExpectedOnboardDate ?? DateTime.Today;
                int nextSeq = await _db.Employees.CountAsync() + 1;
                string empCode = $"NV-{hireDate.Year}-{nextSeq:D4}";
                while (await _db.Employees.AnyAsync(e => e.EmployeeCode == empCode))
                {
                    nextSeq++;
                    empCode = $"NV-{hireDate.Year}-{nextSeq:D4}";
                }

                string workEmail = cand.Email;
                if (await _db.Employees.AnyAsync(e => e.WorkEmail == workEmail))
                {
                    workEmail = $"{empCode.ToLowerInvariant().Replace("-", "")}@thanglongtech.vn";
                }

                var emp = new Employee
                {
                    DepartmentId = req.Position.DepartmentId,
                    PositionId = req.PositionId,
                    EmployeeCode = empCode,
                    FullName = cand.FullName,
                    DateOfBirth = cand.DateOfBirth,
                    Gender = cand.Gender,
                    EducationDegree = string.IsNullOrWhiteSpace(cand.Education) ? "Đại học" : cand.Education,
                    SalaryGradeCode = req.Position.DefaultSalaryGrade,
                    SalaryStepNumber = 1,
                    NationalIdEncrypted = encCccd,
                    NationalIdIssueDate = issueDate,
                    NationalIdIssuePlace = issuePlace?.Trim(),
                    PhoneNumber = cand.Phone,
                    WorkEmail = workEmail,
                    TaxCode = string.IsNullOrEmpty(cleanTax) ? null : cleanTax,
                    BankAccountEncrypted = string.IsNullOrWhiteSpace(bankAccount) ? null : _enc.Encrypt(bankAccount.Trim()),
                    BankName = bankName?.Trim(),
                    DocumentPath = savedScanPath,
                    DataProcessingConsent = true,
                    HireDate = hireDate,
                    WorkStatus = "Probation"
                };
                _db.Employees.Add(emp);
                await _db.SaveChangesAsync();

                string contractNo = $"HDTV-{hireDate.Year}-{emp.EmployeeId:D3}";
                _db.LaborContracts.Add(new LaborContract
                {
                    EmployeeId = emp.EmployeeId,
                    ApprovedByEmployeeId = _scope.CurrentEmployeeId,
                    ContractNumber = contractNo,
                    ContractType = "Probation",
                    StartDate = hireDate,
                    EndDate = hireDate.AddDays(probationDays - 1),
                    OfficialSalary = officialSalary,
                    ProbationSalary = probationSalary,
                    InsuranceSalary = 0m,
                    AllowanceAmount = 1000000m,
                    ScanFilePath = savedScanPath,
                    SalaryEncryptedPayload = _enc.Encrypt($"Official={officialSalary};Prob={probationSalary}"),
                    ContractStatus = "Active"
                });

                if (!string.IsNullOrEmpty(cleanBhxh) && !await _db.InsuranceProfiles.AnyAsync(i => i.SocialInsuranceNumber == cleanBhxh))
                {
                    _db.InsuranceProfiles.Add(new InsuranceProfile
                    {
                        EmployeeId = emp.EmployeeId,
                        SocialInsuranceNumber = cleanBhxh,
                        SocialInsuranceEncrypted = _enc.Encrypt(cleanBhxh),
                        HospitalCode = "01-015",
                        HospitalName = "Bệnh viện Đa khoa Xanh Pôn - Hà Nội",
                        CardExpiryDate = DateTime.Today.AddYears(1)
                    });
                }

                string baseUsername = $"nv{emp.EmployeeId:D3}";
                var userAcc = new UserAccount
                {
                    EmployeeId = emp.EmployeeId,
                    Username = baseUsername,
                    PasswordHash = EncryptionService.HashPasswordSha256("123456"),
                    AccountStatus = "Active"
                };
                _db.UserAccounts.Add(userAcc);
                await _db.SaveChangesAsync();

                var empRole = await _db.Roles.FirstOrDefaultAsync(r => r.DataScope == "Self");
                if (empRole != null)
                {
                    _db.UserRoles.Add(new UserRole { AccountId = userAcc.AccountId, RoleId = empRole.RoleId });
                }

                completedChecklistCodes ??= new List<string>();
                foreach (var item in cand.OnboardingChecklist)
                {
                    item.IsCompleted = completedChecklistCodes.Contains(item.Code) || item.Code == "OB-03" || item.Code == "OB-04";
                }
                cand.OnboardingScanFilePath = savedScanPath;
                cand.ExistingSocialInsuranceNumber = cleanBhxh;
                cand.Status = "Onboarded";
                cand.OnboardedEmployeeId = emp.EmployeeId;

                int onboardedCount = list.Count(c => c.Status == "Onboarded");
                if (onboardedCount >= req.Quantity)
                {
                    req.RequestStatus = "Closed";
                }
                req.CandidatesJson = JsonSerializer.Serialize(list);

                await _db.SaveChangesAsync();

                _store.Update(d =>
                {
                    int nextHistId = d.EmployeeWorkHistory.Count == 0 ? 1 : d.EmployeeWorkHistory.Max(x => x.Id) + 1;
                    d.EmployeeWorkHistory.Add(new EmployeeWorkHistoryItem
                    {
                        Id = nextHistId,
                        EmployeeId = emp.EmployeeId,
                        EffectiveDate = hireDate,
                        EventType = "Tiếp nhận thử việc (Onboarding)",
                        DepartmentName = req.Position.Department?.DepartmentName ?? "",
                        PositionTitle = req.Position.PositionTitle,
                        SalaryGradeStep = $"{emp.SalaryGradeCode} - Bậc 1",
                        OfficialSalary = officialSalary,
                        ReferenceCode = contractNo,
                        Note = $"Tuyển từ phiếu {req.RequestCode}"
                    });

                    var orientationCourse = d.Trainings.FirstOrDefault(t => t.CourseCode == "DT-2026-01") ?? d.Trainings.FirstOrDefault();
                    if (orientationCourse != null && !orientationCourse.Enrollments.Any(e => e.EmployeeId == emp.EmployeeId))
                    {
                        orientationCourse.Enrollments.Add(new TrainingEnrollmentItem
                        {
                            EmployeeId = emp.EmployeeId,
                            EmployeeName = emp.FullName,
                            AttendancePercent = 0m,
                            CompletionStatus = "Đang học"
                        });
                    }
                });

                await _audit.LogAsync("ONBOARD_COMPLETE", "Employees", emp.EmployeeCode, cand.CandidateId,
                    $"Tiếp nhận {emp.FullName} -> Mã NV {emp.EmployeeCode}, Tài khoản {baseUsername}");
                await tx.CommitAsync();

                bool sent = await _notify.SendAsync(baseUsername,
                    $"Chào mừng hội nhập {emp.FullName} ({emp.EmployeeCode})",
                    $"Tài khoản HRMS của bạn là '{baseUsername}' (mật khẩu mặc định: 123456). Đã tự động ghi danh khóa Đào tạo Hội nhập.");

                if (!sent)
                {
                    TempData["Warning"] = "Tiếp nhận nhân sự thành công nhưng dịch vụ gửi email chào mừng tạm gián đoạn; hệ thống sẽ tự động gửi lại.";
                }
                else
                {
                    TempData["Success"] = $"Tiếp nhận nhân sự mới thành công! Đã cấp Mã NV {emp.EmployeeCode}, tài khoản '{baseUsername}' và ghi danh Đào tạo hội nhập.";
                }

                return RedirectToAction("Details", "Employees", new { id = emp.EmployeeId });
            }
            catch
            {
                await tx.RollbackAsync();
                TempData["Error"] = "Lỗi giao dịch khi tiếp nhận nhân sự, hệ thống đã hoàn tác dữ liệu.";
                return View("Process", cand);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> CancelOnboarding(int requestId, string candidateId, string reason)
        {
            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand != null)
            {
                cand.Status = "NoShow";
                cand.StatusNote = string.IsNullOrWhiteSpace(reason) ? "Ứng viên rút lui / không đến nhận việc" : reason.Trim();
                if (req.RequestStatus == "Closed") req.RequestStatus = "Approved";

                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();

                await _audit.LogAsync("ONBOARD_NOSHOW", "RecruitmentRequests", candidateId, "WaitingOnboard", $"NoShow: {cand.StatusNote}");
                await _notify.SendAsync("truongphong", $"Ứng viên {cand.FullName} hủy nhận việc", $"Đã mở lại chỉ tiêu tuyển dụng cho phiếu {req.RequestCode}.");
                TempData["Warning"] = $"Đã ghi nhận ứng viên {cand.FullName} hủy nhận việc và mở lại chỉ tiêu cho {req.RequestCode}.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Recruitment, "Edit")]
        public async Task<IActionResult> PostponeDate(int requestId, string candidateId, DateTime newDate, string reason)
        {
            var req = await _db.RecruitmentRequests.FindAsync(requestId);
            if (req == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId);
            if (cand != null)
            {
                DateTime baseOfferDate = cand.OriginalOfferOnboardDate ?? cand.ExpectedOnboardDate ?? DateTime.Today;
                if ((newDate.Date - baseOfferDate.Date).TotalDays > 30 || newDate.Date < baseOfferDate.Date)
                {
                    TempData["Error"] = "Ngày nhận việc mới không được lùi quá 30 ngày so với ngày trên Thư mời nhận việc.";
                    return RedirectToAction(nameof(Index));
                }

                cand.ExpectedOnboardDate = newDate.Date;
                cand.StatusNote = reason;
                req.CandidatesJson = JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();

                await _audit.LogAsync("ONBOARD_RESCHEDULE", "RecruitmentRequests", candidateId, baseOfferDate.ToString("yyyy-MM-dd"), newDate.ToString("yyyy-MM-dd"));
                await _notify.SendAsync("truongphong", $"Điều chỉnh ngày nhận việc của {cand.FullName}", $"Ngày mới: {newDate:dd/MM/yyyy}.");
                TempData["Success"] = $"Đã cập nhật ngày nhận việc mới {newDate:dd/MM/yyyy} cho ứng viên {cand.FullName}.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
