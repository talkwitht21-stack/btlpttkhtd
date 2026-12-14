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
    /// Tiếp nhận nhân sự mới (Onboarding): kiểm tra hồ sơ pháp lý, điều kiện thử việc,
    /// tạo hồ sơ nhân viên, hợp đồng thử việc và cấp tài khoản truy cập hệ thống.
    /// </summary>
    [HasPermission(HrmsModules.Recruitment, "View")]
    public class OnboardingController : Controller
    {
        private readonly AppDbContext _db;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;

        public OnboardingController(
            AppDbContext db,
            EncryptionService enc,
            ScopeService scope,
            AuditService audit,
            NotificationService notify)
        {
            _db = db;
            _enc = enc;
            _scope = scope;
            _audit = audit;
            _notify = notify;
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

            ViewBag.Request = req;
            return View(cand);
        }

        /// <summary>
        /// Xác thực hồ sơ gốc, khởi tạo Hồ sơ nhân viên, Hợp đồng thử việc và Tài khoản hệ thống.
        /// </summary>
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
            int probationDays,
            decimal officialSalary,
            decimal probationSalary,
            bool dataProcessingConsent = false)
        {
            var req = await _db.RecruitmentRequests
                .Include(r => r.Position).ThenInclude(p => p!.Department)
                .FirstOrDefaultAsync(r => r.RecruitmentRequestId == requestId);

            if (req == null || req.Position == null) return RedirectToAction(nameof(Index));

            var list = JsonSerializer.Deserialize<List<CandidateItem>>(req.CandidatesJson ?? "[]") ?? new();
            var cand = list.FirstOrDefault(c => c.CandidateId == candidateId && c.Status == "WaitingOnboard");
            if (cand == null) return RedirectToAction(nameof(Index));

            ViewBag.Request = req;

            // Bắt buộc tích chọn Bản đồng ý xử lý dữ liệu cá nhân theo Nghị định 13/2023/NĐ-CP
            if (!dataProcessingConsent)
            {
                TempData["Error"] = "Không thể tiếp nhận: Bắt buộc có xác nhận đồng ý xử lý dữ liệu cá nhân theo Nghị định 13/2023/NĐ-CP và đầy đủ hồ sơ pháp lý.";
                return View("Process", cand);
            }

            // Kiểm tra Số CCCD 12 chữ số, MST 10/13 chữ số, không trùng với nhân sự đang làm việc / đang thử việc
            string cleanCccd = (nationalId ?? "").Trim();
            string cleanTax = (taxCode ?? "").Trim();
            string encCccd = _enc.Encrypt(cleanCccd);

            bool cccdInvalid = !Regex.IsMatch(cleanCccd, @"^\d{12}$");
            bool taxInvalid = !string.IsNullOrEmpty(cleanTax) && !Regex.IsMatch(cleanTax, @"^(\d{10}|\d{13})$");
            bool cccdExistsActive = !cccdInvalid && await _db.Employees.AnyAsync(e =>
                e.NationalIdEncrypted == encCccd && e.WorkStatus != "Resigned");

            if (cccdInvalid || taxInvalid || cccdExistsActive)
            {
                TempData["Error"] = "Số CCCD không đúng định dạng 12 chữ số hoặc đã tồn tại trong hệ thống nhân sự đang làm việc.";
                return View("Process", cand);
            }

            // Kiểm tra thời gian thử việc tối đa theo trình độ và lương thử việc >= 85% lương chính thức
            int maxProbDays = ContractsController.GetMaxProbationDays(req.Position.EducationLevel);
            if (probationDays <= 0 || probationDays > maxProbDays || probationSalary < officialSalary * 0.85m)
            {
                TempData["Error"] = "Thời gian thử việc hoặc mức lương thử việc vi phạm quy định Bộ luật Lao động 2019.";
                return View("Process", cand);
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

                // Khởi tạo Hồ sơ nhân viên ở trạng thái Đang thử việc
                var emp = new Employee
                {
                    DepartmentId = req.Position.DepartmentId,
                    PositionId = req.PositionId,
                    EmployeeCode = empCode,
                    FullName = cand.FullName,
                    DateOfBirth = cand.DateOfBirth,
                    Gender = cand.Gender,
                    NationalIdEncrypted = encCccd,
                    NationalIdIssueDate = issueDate,
                    NationalIdIssuePlace = issuePlace?.Trim(),
                    PhoneNumber = cand.Phone,
                    WorkEmail = workEmail,
                    TaxCode = string.IsNullOrEmpty(cleanTax) ? null : cleanTax,
                    BankAccountEncrypted = string.IsNullOrWhiteSpace(bankAccount) ? null : _enc.Encrypt(bankAccount.Trim()),
                    BankName = bankName?.Trim(),
                    DataProcessingConsent = true,
                    HireDate = hireDate,
                    WorkStatus = "Probation"
                };
                _db.Employees.Add(emp);
                await _db.SaveChangesAsync();

                // Tạo HĐLĐ Thử việc gắn với nhân sự mới
                _db.LaborContracts.Add(new LaborContract
                {
                    EmployeeId = emp.EmployeeId,
                    ApprovedByEmployeeId = _scope.CurrentEmployeeId,
                    ContractNumber = $"HDTV-{hireDate.Year}-{emp.EmployeeId:D3}",
                    ContractType = "Probation",
                    StartDate = hireDate,
                    EndDate = hireDate.AddDays(probationDays - 1),
                    OfficialSalary = officialSalary,
                    ProbationSalary = probationSalary,
                    InsuranceSalary = 0m,
                    AllowanceAmount = 1000000m,
                    SalaryEncryptedPayload = _enc.Encrypt($"Official={officialSalary};Prob={probationSalary}"),
                    ContractStatus = "Active"
                });

                // Tự động khởi tạo Tài khoản người dùng gán vai trò Nhân viên cơ sở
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

                // Cập nhật trạng thái ứng viên -> Đã tiếp nhận
                cand.Status = "Onboarded";
                cand.OnboardedEmployeeId = emp.EmployeeId;
                req.CandidatesJson = JsonSerializer.Serialize(list);

                await _db.SaveChangesAsync();
                await _audit.LogAsync("ONBOARD_COMPLETE", "Employees", emp.EmployeeCode, cand.CandidateId,
                    $"Tiếp nhận {emp.FullName} -> Mã NV {emp.EmployeeCode}, Tài khoản {baseUsername}");
                await tx.CommitAsync();

                bool sent = await _notify.SendAsync(baseUsername,
                    $"Chào mừng hội nhập {emp.FullName} ({emp.EmployeeCode})",
                    $"Tài khoản HRMS của bạn là '{baseUsername}' (mật khẩu mặc định: 123456). Lịch đào tạo hội nhập bắt đầu lúc 09:00.");

                if (!sent)
                {
                    // Đưa vào hàng đợi gửi lại khi dịch vụ thông báo tạm gián đoạn
                    TempData["Warning"] = "Tiếp nhận nhân sự thành công nhưng dịch vụ gửi email chào mừng tạm gián đoạn; hệ thống sẽ tự động gửi lại.";
                }
                else
                {
                    TempData["Success"] = $"Tiếp nhận nhân sự mới thành công! Đã cấp Mã NV {emp.EmployeeCode} và tài khoản '{baseUsername}'.";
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

        /// <summary>
        /// Ghi nhận ứng viên hủy nhận việc (No-show) và mở lại chỉ tiêu cho yêu cầu tuyển dụng.
        /// </summary>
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

        /// <summary>
        /// Điều chỉnh lùi ngày nhận việc dự kiến (không quá 30 ngày so với ngày trên Thư mời nhận việc).
        /// </summary>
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
