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
    /// Quản lý hồ sơ nhân viên 360 độ (hành chính, học vấn, ngạch bậc lương, chứng chỉ, quá trình công tác),
    /// phân quyền chỉnh sửa theo nhóm dữ liệu, đối chiếu đề xuất tự cập nhật và mã hóa dữ liệu nhạy cảm AES-256.
    /// </summary>
    [HasPermission(HrmsModules.Profile, "View")]
    public class EmployeesController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".pdf" };
        private const long MaxUploadSize = 5 * 1024 * 1024;

        public EmployeesController(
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
        public async Task<IActionResult> Index(string? search, int? departmentId, string? status, int page = 1)
        {
            var baseQuery = _db.Employees
                .Include(e => e.Department)
                .Include(e => e.Position)
                .AsQueryable();

            var query = await _scope.ApplyEmployeeScopeAsync(baseQuery);

            if (!string.IsNullOrWhiteSpace(search))
            {
                string kw = search.Trim();
                string encKw = _enc.Encrypt(kw);
                query = query.Where(e =>
                    e.EmployeeCode.Contains(kw) ||
                    e.FullName.Contains(kw) ||
                    e.PhoneNumber.Contains(kw) ||
                    e.WorkEmail.Contains(kw) ||
                    e.NationalIdEncrypted == encKw);
            }

            if (departmentId.HasValue)
            {
                query = query.Where(e => e.DepartmentId == departmentId.Value);
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(e => e.WorkStatus == status);
            }

            int pageSize = 8;
            int total = await query.CountAsync();
            int totalPages = Math.Max(1, (int)Math.Ceiling((double)total / pageSize));
            page = Math.Clamp(page, 1, totalPages);

            var list = await query
                .OrderBy(e => e.EmployeeCode)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            ViewBag.Search = search;
            ViewBag.DepartmentId = departmentId;
            ViewBag.Status = status;
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = totalPages;
            ViewBag.TotalItems = total;
            ViewBag.Departments = await _db.Departments.OrderBy(d => d.DepartmentCode).ToListAsync();
            ViewBag.CanViewSensitive = _scope.IsHrRole || _scope.IsCbRole;
            ViewBag.PendingSelfUpdates = await _db.Employees.Where(e => e.PendingProfileJson != null).ToListAsync();

            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var scopedQuery = await _scope.ApplyEmployeeScopeAsync(_db.Employees.AsQueryable());
            var emp = await scopedQuery
                .Include(e => e.Department)
                .Include(e => e.Position)
                .Include(e => e.InsuranceProfile)
                .Include(e => e.Dependents)
                .Include(e => e.LaborContracts.OrderByDescending(c => c.StartDate))
                .Include(e => e.RewardDisciplines.OrderByDescending(r => r.EffectiveDate))
                .Include(e => e.PerformanceReviews.OrderByDescending(p => p.ReviewId))
                .FirstOrDefaultAsync(e => e.EmployeeId == id);

            if (emp == null)
            {
                TempData["Error"] = "Không tìm thấy hồ sơ nhân viên hoặc ngoài phạm vi truy cập.";
                return RedirectToAction(nameof(Index));
            }

            bool canViewFull = _scope.IsHrRole || _scope.IsCbRole || _scope.CurrentEmployeeId == emp.EmployeeId;
            if (canViewFull)
            {
                await _audit.LogAsync("EMPLOYEE_VIEW_SENSITIVE", "Employees", emp.EmployeeCode, null, "Xem chi tiết trường dữ liệu nhạy cảm");
            }

            var storeData = _store.Read();
            ViewBag.WorkHistory = storeData.EmployeeWorkHistory
                .Where(h => h.EmployeeId == emp.EmployeeId)
                .OrderByDescending(h => h.EffectiveDate)
                .ToList();
            ViewBag.Certificates = storeData.Certificates
                .Where(c => c.EmployeeId == emp.EmployeeId)
                .OrderByDescending(c => c.IssuedDate)
                .ToList();
            ViewBag.CanViewSensitive = canViewFull;
            ViewBag.MaskedCccd = _enc.MaskValue(emp.NationalIdEncrypted, canViewFull);
            ViewBag.MaskedBank = _enc.MaskValue(emp.BankAccountEncrypted, canViewFull);
            return View(emp);
        }

        [HttpGet]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> Create()
        {
            await LoadDropdownsAsync();
            ViewBag.GeneratedCode = await GenerateEmployeeCodeAsync(DateTime.Today.Year);
            return View(new Employee { HireDate = DateTime.Today, DateOfBirth = new DateTime(1999, 1, 1) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Create")]
        public async Task<IActionResult> Create(
            Employee input,
            string? plainNationalId,
            string? plainBankAccount,
            string? socialInsuranceNumber,
            IFormFile? avatarFile,
            IFormFile? documentFile)
        {
            await LoadDropdownsAsync();
            int year = input.HireDate == default ? DateTime.Today.Year : input.HireDate.Year;
            string generatedCode = await GenerateEmployeeCodeAsync(year);
            ViewBag.GeneratedCode = generatedCode;
            ViewBag.PlainNationalId = plainNationalId;
            ViewBag.PlainBankAccount = plainBankAccount;
            ViewBag.SocialInsuranceNumber = socialInsuranceNumber;

            if (string.IsNullOrWhiteSpace(input.FullName) ||
                string.IsNullOrWhiteSpace(plainNationalId) ||
                input.DepartmentId <= 0 ||
                input.PositionId <= 0 ||
                input.HireDate == default)
            {
                TempData["Error"] = "Vui lòng điền đầy đủ các thông tin bắt buộc";
                return View(input);
            }

            string cleanCccd = plainNationalId.Trim();
            string encCccd = _enc.Encrypt(cleanCccd);
            if (!Regex.IsMatch(cleanCccd, @"^\d{12}$") || await _db.Employees.AnyAsync(e => e.NationalIdEncrypted == encCccd))
            {
                TempData["Error"] = "Số CCCD không đúng định dạng 12 chữ số hoặc đã tồn tại trên hệ thống";
                return View(input);
            }

            int age = CalculateAge(input.DateOfBirth, input.HireDate);
            bool invalidTax = !string.IsNullOrWhiteSpace(input.TaxCode) && !Regex.IsMatch(input.TaxCode.Trim(), @"^(\d{10}|\d{13})$");
            if (age < 18 || invalidTax)
            {
                TempData["Error"] = "Dữ liệu không hợp lệ: Người lao động chưa đủ 18 tuổi / Mã số thuế phải gồm 10 hoặc 13 chữ số";
                return View(input);
            }

            if (string.IsNullOrWhiteSpace(input.WorkEmail) || await _db.Employees.AnyAsync(e => e.WorkEmail == input.WorkEmail.Trim()))
            {
                TempData["Error"] = "Email công việc không hợp lệ hoặc đã được sử dụng.";
                return View(input);
            }

            var (avatarOk, avatarSavedPath) = await ValidateAndSaveUploadAsync(avatarFile, "avatars");
            var (docOk, docSavedPath) = await ValidateAndSaveUploadAsync(documentFile, "documents");
            if (!avatarOk || !docOk)
            {
                TempData["Error"] = "Tệp đính kèm phải có định dạng JPG/PNG/PDF và dung lượng tối đa 5 MB";
                return View(input);
            }

            using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                var emp = new Employee
                {
                    EmployeeCode = generatedCode,
                    FullName = input.FullName.Trim(),
                    DateOfBirth = input.DateOfBirth,
                    Gender = input.Gender,
                    EducationDegree = string.IsNullOrWhiteSpace(input.EducationDegree) ? "Đại học" : input.EducationDegree.Trim(),
                    MajorName = input.MajorName?.Trim(),
                    SalaryGradeCode = string.IsNullOrWhiteSpace(input.SalaryGradeCode) ? "Ngạch D" : input.SalaryGradeCode.Trim(),
                    SalaryStepNumber = input.SalaryStepNumber <= 0 ? 1 : input.SalaryStepNumber,
                    NationalIdEncrypted = encCccd,
                    NationalIdIssueDate = input.NationalIdIssueDate,
                    NationalIdIssuePlace = input.NationalIdIssuePlace?.Trim(),
                    PhoneNumber = (input.PhoneNumber ?? "").Trim(),
                    WorkEmail = input.WorkEmail.Trim(),
                    Address = input.Address?.Trim(),
                    MaritalStatus = input.MaritalStatus,
                    DepartmentId = input.DepartmentId,
                    PositionId = input.PositionId,
                    HireDate = input.HireDate,
                    TaxCode = input.TaxCode?.Trim(),
                    BankAccountEncrypted = string.IsNullOrWhiteSpace(plainBankAccount) ? null : _enc.Encrypt(plainBankAccount.Trim()),
                    BankName = input.BankName?.Trim(),
                    AvatarPath = avatarSavedPath,
                    DocumentPath = docSavedPath,
                    DataProcessingConsent = true,
                    WorkStatus = "Active"
                };

                _db.Employees.Add(emp);
                await _db.SaveChangesAsync();

                if (!string.IsNullOrWhiteSpace(socialInsuranceNumber) && Regex.IsMatch(socialInsuranceNumber.Trim(), @"^\d{10}$"))
                {
                    _db.InsuranceProfiles.Add(new InsuranceProfile
                    {
                        EmployeeId = emp.EmployeeId,
                        SocialInsuranceNumber = socialInsuranceNumber.Trim(),
                        SocialInsuranceEncrypted = _enc.Encrypt(socialInsuranceNumber.Trim()),
                        HospitalCode = "01-015",
                        HospitalName = "Bệnh viện Đa khoa Xanh Pôn - Hà Nội",
                        CardExpiryDate = DateTime.Today.AddYears(1)
                    });
                    await _db.SaveChangesAsync();
                }

                var dept = await _db.Departments.FindAsync(emp.DepartmentId);
                var pos = await _db.Positions.FindAsync(emp.PositionId);
                _store.Update(d =>
                {
                    int nextId = d.EmployeeWorkHistory.Count == 0 ? 1 : d.EmployeeWorkHistory.Max(x => x.Id) + 1;
                    d.EmployeeWorkHistory.Add(new EmployeeWorkHistoryItem
                    {
                        Id = nextId,
                        EmployeeId = emp.EmployeeId,
                        EffectiveDate = emp.HireDate,
                        EventType = "Tiếp nhận mới",
                        DepartmentName = dept?.DepartmentName ?? "",
                        PositionTitle = pos?.PositionTitle ?? "",
                        SalaryGradeStep = $"{emp.SalaryGradeCode} - Bậc {emp.SalaryStepNumber}",
                        OfficialSalary = 0m,
                        ReferenceCode = emp.EmployeeCode,
                        Note = "Khởi tạo hồ sơ nhân sự gốc trên hệ thống"
                    });
                });

                await _audit.LogAsync("EMPLOYEE_CREATE", "Employees", emp.EmployeeCode, null,
                    $"Tạo hồ sơ {emp.FullName}, DeptId={emp.DepartmentId}, PosId={emp.PositionId}, {emp.SalaryGradeCode}-Bậc {emp.SalaryStepNumber}");
                await tx.CommitAsync();

                TempData["Success"] = "Thêm mới hồ sơ nhân viên thành công";
                return RedirectToAction(nameof(Details), new { id = emp.EmployeeId });
            }
            catch
            {
                await tx.RollbackAsync();
                TempData["Error"] = "Không thể lưu hồ sơ nhân viên do lỗi giao dịch.";
                return View(input);
            }
        }

        [HttpGet]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> Edit(int id)
        {
            var emp = await _db.Employees.Include(e => e.InsuranceProfile).FirstOrDefaultAsync(e => e.EmployeeId == id);
            if (emp == null) return RedirectToAction(nameof(Index));

            await LoadDropdownsAsync();
            ViewBag.CanEditAdmin = _scope.IsHrRole;
            ViewBag.CanEditFinance = _scope.IsCbRole || _scope.IsHrDirector;
            ViewBag.PlainNationalId = _enc.Decrypt(emp.NationalIdEncrypted);
            ViewBag.PlainBankAccount = _enc.Decrypt(emp.BankAccountEncrypted);
            ViewBag.SocialInsuranceNumber = emp.InsuranceProfile?.SocialInsuranceNumber;

            return View(emp);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> Edit(
            int id,
            Employee input,
            string? plainNationalId,
            string? plainBankAccount,
            string? socialInsuranceNumber,
            IFormFile? documentFile)
        {
            var existing = await _db.Employees.Include(e => e.InsuranceProfile).FirstOrDefaultAsync(e => e.EmployeeId == id);
            if (existing == null) return RedirectToAction(nameof(Index));

            await LoadDropdownsAsync();
            bool canEditAdmin = _scope.IsHrRole;
            bool canEditFinance = _scope.IsCbRole || _scope.IsHrDirector;
            ViewBag.CanEditAdmin = canEditAdmin;
            ViewBag.CanEditFinance = canEditFinance;

            var (docOk, docSavedPath) = await ValidateAndSaveUploadAsync(documentFile, "documents");
            if (!docOk)
            {
                TempData["Error"] = "Tệp đính kèm phải có định dạng JPG/PNG/PDF và dung lượng tối đa 5 MB";
                return View(existing);
            }

            string oldSnapshot = $"Name={existing.FullName}; Dept={existing.DepartmentId}; Pos={existing.PositionId}; Grade={existing.SalaryGradeCode}-{existing.SalaryStepNumber}; Tax={existing.TaxCode}";
            bool orgOrGradeChanged = false;

            if (canEditAdmin)
            {
                if (string.IsNullOrWhiteSpace(input.FullName) || string.IsNullOrWhiteSpace(plainNationalId))
                {
                    TempData["Error"] = "Vui lòng điền đầy đủ các thông tin bắt buộc";
                    return View(existing);
                }

                string cleanCccd = plainNationalId.Trim();
                string encCccd = _enc.Encrypt(cleanCccd);
                if (!Regex.IsMatch(cleanCccd, @"^\d{12}$") ||
                    await _db.Employees.AnyAsync(e => e.EmployeeId != id && e.NationalIdEncrypted == encCccd))
                {
                    TempData["Error"] = "Số CCCD không đúng định dạng 12 chữ số hoặc đã tồn tại trên hệ thống";
                    return View(existing);
                }

                if (CalculateAge(input.DateOfBirth, input.HireDate) < 18)
                {
                    TempData["Error"] = "Dữ liệu không hợp lệ: Người lao động chưa đủ 18 tuổi / Mã số thuế phải gồm 10 hoặc 13 chữ số";
                    return View(existing);
                }

                orgOrGradeChanged = existing.DepartmentId != input.DepartmentId ||
                                    existing.PositionId != input.PositionId ||
                                    existing.SalaryGradeCode != input.SalaryGradeCode ||
                                    existing.SalaryStepNumber != input.SalaryStepNumber;

                existing.FullName = input.FullName.Trim();
                existing.DateOfBirth = input.DateOfBirth;
                existing.Gender = input.Gender;
                if (!string.IsNullOrWhiteSpace(input.EducationDegree)) existing.EducationDegree = input.EducationDegree.Trim();
                existing.MajorName = input.MajorName?.Trim();
                if (!string.IsNullOrWhiteSpace(input.SalaryGradeCode)) existing.SalaryGradeCode = input.SalaryGradeCode.Trim();
                if (input.SalaryStepNumber > 0) existing.SalaryStepNumber = input.SalaryStepNumber;
                existing.NationalIdEncrypted = encCccd;
                existing.PhoneNumber = (input.PhoneNumber ?? "").Trim();
                existing.WorkEmail = input.WorkEmail.Trim();
                existing.Address = input.Address?.Trim();
                existing.MaritalStatus = input.MaritalStatus;
                existing.DepartmentId = input.DepartmentId;
                existing.PositionId = input.PositionId;
                existing.HireDate = input.HireDate;
                if (docSavedPath != null) existing.DocumentPath = docSavedPath;
            }

            if (canEditFinance)
            {
                if (!string.IsNullOrWhiteSpace(input.TaxCode) && !Regex.IsMatch(input.TaxCode.Trim(), @"^(\d{10}|\d{13})$"))
                {
                    TempData["Error"] = "Dữ liệu không hợp lệ: Người lao động chưa đủ 18 tuổi / Mã số thuế phải gồm 10 hoặc 13 chữ số";
                    return View(existing);
                }

                existing.TaxCode = input.TaxCode?.Trim();
                existing.IsNonResident = input.IsNonResident;
                existing.BankName = input.BankName?.Trim();
                existing.BankAccountEncrypted = string.IsNullOrWhiteSpace(plainBankAccount) ? null : _enc.Encrypt(plainBankAccount.Trim());

                if (!string.IsNullOrWhiteSpace(socialInsuranceNumber))
                {
                    string cleanBhxh = socialInsuranceNumber.Trim();
                    if (!Regex.IsMatch(cleanBhxh, @"^\d{10}$"))
                    {
                        TempData["Error"] = "Mã số sổ BHXH phải gồm đúng 10 chữ số.";
                        return View(existing);
                    }

                    if (existing.InsuranceProfile == null)
                    {
                        _db.InsuranceProfiles.Add(new InsuranceProfile
                        {
                            EmployeeId = existing.EmployeeId,
                            SocialInsuranceNumber = cleanBhxh,
                            SocialInsuranceEncrypted = _enc.Encrypt(cleanBhxh),
                            HospitalCode = "01-015",
                            HospitalName = "Bệnh viện Đa khoa Xanh Pôn",
                            CardExpiryDate = DateTime.Today.AddYears(1)
                        });
                    }
                    else
                    {
                        existing.InsuranceProfile.SocialInsuranceNumber = cleanBhxh;
                        existing.InsuranceProfile.SocialInsuranceEncrypted = _enc.Encrypt(cleanBhxh);
                    }
                }
            }

            await _db.SaveChangesAsync();

            if (orgOrGradeChanged)
            {
                var dept = await _db.Departments.FindAsync(existing.DepartmentId);
                var pos = await _db.Positions.FindAsync(existing.PositionId);
                _store.Update(d =>
                {
                    int nextId = d.EmployeeWorkHistory.Count == 0 ? 1 : d.EmployeeWorkHistory.Max(x => x.Id) + 1;
                    d.EmployeeWorkHistory.Add(new EmployeeWorkHistoryItem
                    {
                        Id = nextId,
                        EmployeeId = existing.EmployeeId,
                        EffectiveDate = DateTime.Today,
                        EventType = "Cập nhật công tác / Ngạch bậc",
                        DepartmentName = dept?.DepartmentName ?? "",
                        PositionTitle = pos?.PositionTitle ?? "",
                        SalaryGradeStep = $"{existing.SalaryGradeCode} - Bậc {existing.SalaryStepNumber}",
                        OfficialSalary = 0m,
                        ReferenceCode = "HS-EDIT",
                        Note = $"Cập nhật bởi {_scope.CurrentUsername}"
                    });
                });
            }

            string newSnapshot = $"Name={existing.FullName}; Dept={existing.DepartmentId}; Pos={existing.PositionId}; Grade={existing.SalaryGradeCode}-{existing.SalaryStepNumber}; Tax={existing.TaxCode}";
            await _audit.LogAsync("EMPLOYEE_UPDATE", "Employees", existing.EmployeeCode, oldSnapshot, newSnapshot);

            TempData["Success"] = "Cập nhật hồ sơ nhân viên thành công.";
            return RedirectToAction(nameof(Details), new { id = existing.EmployeeId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Edit")]
        public async Task<IActionResult> ApproveSelfUpdate(int employeeId, bool approve)
        {
            var emp = await _db.Employees.Include(e => e.UserAccount).FirstOrDefaultAsync(e => e.EmployeeId == employeeId);
            if (emp == null || string.IsNullOrEmpty(emp.PendingProfileJson))
            {
                return RedirectToAction(nameof(Index));
            }

            var dto = JsonSerializer.Deserialize<PendingProfileUpdateDto>(emp.PendingProfileJson);
            if (approve && dto != null)
            {
                string oldVal = $"Phone={emp.PhoneNumber}; Addr={emp.Address}; Marital={emp.MaritalStatus}";
                emp.PhoneNumber = dto.PhoneNumber;
                emp.Address = dto.Address;
                emp.MaritalStatus = dto.MaritalStatus;
                if (!string.IsNullOrEmpty(dto.NewDocumentPath)) emp.DocumentPath = dto.NewDocumentPath;
                emp.PendingProfileJson = null;
                await _db.SaveChangesAsync();

                if (emp.UserAccount != null)
                {
                    await _notify.SendAsync(emp.UserAccount.Username, "Phê duyệt cập nhật thông tin cá nhân", "Bộ phận Nhân sự đã xác nhận và cập nhật đề xuất thay đổi thông tin liên hệ của bạn.");
                }
                await _audit.LogAsync("EMPLOYEE_APPROVE_SELF_UPDATE", "Employees", emp.EmployeeCode, oldVal,
                    $"Phone={emp.PhoneNumber}; Addr={emp.Address}; Marital={emp.MaritalStatus}");
                TempData["Success"] = $"Đã phê duyệt và cập nhật thông tin cá nhân cho {emp.FullName}.";
            }
            else
            {
                emp.PendingProfileJson = null;
                await _db.SaveChangesAsync();
                if (emp.UserAccount != null)
                {
                    await _notify.SendAsync(emp.UserAccount.Username, "Từ chối cập nhật thông tin cá nhân", "Đề xuất thay đổi thông tin liên hệ chưa đủ chứng từ xác thực.");
                }
                TempData["Warning"] = $"Đã từ chối đề xuất cập nhật thông tin cá nhân của {emp.FullName}.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Profile, "Delete")]
        public async Task<IActionResult> Delete(int id)
        {
            var emp = await _db.Employees.FindAsync(id);
            if (emp == null) return RedirectToAction(nameof(Index));

            bool hasData =
                await _db.LaborContracts.AnyAsync(c => c.EmployeeId == id) ||
                await _db.AttendanceRecords.AnyAsync(a => a.EmployeeId == id) ||
                await _db.PayrollDetails.AnyAsync(p => p.EmployeeId == id);

            if (hasData)
            {
                TempData["Error"] = "Hồ sơ nhân viên đã phát sinh hợp đồng/chấm công/bảng lương không được xóa vật lý. Vui lòng thực hiện Thủ tục nghỉ việc.";
                return RedirectToAction(nameof(Index));
            }

            _db.Employees.Remove(emp);
            await _db.SaveChangesAsync();
            await _audit.LogAsync("EMPLOYEE_DELETE_DRAFT", "Employees", emp.EmployeeCode, emp.FullName, "Xóa hồ sơ chưa phát sinh dữ liệu");
            TempData["Success"] = "Đã xóa hồ sơ chưa phát sinh giao dịch.";
            return RedirectToAction(nameof(Index));
        }

        public async Task<string> GenerateEmployeeCodeAsync(int year)
        {
            string prefix = $"NV-{year}-";
            var existingCodes = await _db.Employees
                .Where(e => e.EmployeeCode.StartsWith(prefix))
                .Select(e => e.EmployeeCode)
                .ToListAsync();

            int maxSeq = 0;
            foreach (string code in existingCodes)
            {
                if (int.TryParse(code[prefix.Length..], out int seq) && seq > maxSeq)
                {
                    maxSeq = seq;
                }
            }
            int totalAll = await _db.Employees.CountAsync();
            int next = Math.Max(maxSeq + 1, totalAll + 1);
            return $"{prefix}{next:D4}";
        }

        private static int CalculateAge(DateTime dob, DateTime refDate)
        {
            int age = refDate.Year - dob.Year;
            if (dob.Date > refDate.AddYears(-age).Date) age--;
            return age;
        }

        private async Task<(bool Ok, string? SavedRelativePath)> ValidateAndSaveUploadAsync(IFormFile? file, string subFolder)
        {
            if (file == null || file.Length == 0) return (true, null);

            string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (file.Length > MaxUploadSize || !AllowedExtensions.Contains(ext))
            {
                return (false, null);
            }

            string uploadDir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", subFolder);
            Directory.CreateDirectory(uploadDir);
            string fileName = $"{Guid.NewGuid():N}{ext}";
            string fullPath = Path.Combine(uploadDir, fileName);

            using var stream = new FileStream(fullPath, FileMode.Create);
            await file.CopyToAsync(stream);

            return (true, $"/uploads/{subFolder}/{fileName}");
        }

        private async Task LoadDropdownsAsync()
        {
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").OrderBy(d => d.DepartmentCode).ToListAsync();
            ViewBag.Positions = await _db.Positions.OrderBy(p => p.PositionTitle).ToListAsync();
            ViewBag.SalaryGrades = _store.Read().SalaryGrades;
        }
    }
}
