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
    /// Cổng thông tin Tự phục vụ Nhân viên (7 màn hình chuyên biệt):
    /// Danh bạ nội bộ, Hồ sơ cá nhân 360°, Lịch phân ca, Bảng công cá nhân,
    /// Quỹ phép năm &amp; Nghỉ bù, Trạng thái đơn từ và Phiếu lương điện tử bảo mật.
    /// </summary>
    [HasPermission(HrmsModules.Ess, "View")]
    public class SelfServiceController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly EncryptionService _enc;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public SelfServiceController(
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

        // ==================== 1. DANH BẠ NỘI BỘ ====================
        [HttpGet]
        public async Task<IActionResult> Directory(string? search, int? departmentId, string? regionZone)
        {
            var q = _db.Employees
                .Include(e => e.Department)
                .Include(e => e.Position)
                .Where(e => e.WorkStatus != "Resigned")
                .AsQueryable();

            if (departmentId.HasValue)
            {
                q = q.Where(e => e.DepartmentId == departmentId.Value);
            }
            if (!string.IsNullOrWhiteSpace(regionZone))
            {
                q = q.Where(e => e.Department != null && e.Department.RegionZone == regionZone);
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                string kw = search.Trim();
                q = q.Where(e => e.FullName.Contains(kw) ||
                                 e.EmployeeCode.Contains(kw) ||
                                 e.WorkEmail.Contains(kw) ||
                                 (e.Department != null && e.Department.DepartmentName.Contains(kw)) ||
                                 (e.Position != null && e.Position.PositionTitle.Contains(kw)));
            }

            ViewBag.Search = search;
            ViewBag.DepartmentId = departmentId;
            ViewBag.RegionZone = regionZone;
            ViewBag.Departments = await _db.Departments.Where(d => d.DepartmentStatus == "Active").OrderBy(d => d.DepartmentName).ToListAsync();
            return View(await q.OrderBy(e => e.DepartmentId).ThenBy(e => e.FullName).ToListAsync());
        }

        // ==================== 2. HỒ SƠ CÁ NHÂN 360° & TỰ CẬP NHẬT ====================
        [HttpGet]
        public async Task<IActionResult> MyProfile(int? month, int? year)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Warning"] = "Tài khoản quản trị kỹ thuật độc lập không có hồ sơ nhân sự cá nhân.";
                return RedirectToAction("Index", "Home");
            }

            int m = month ?? DateTime.Today.Month;
            int y = year ?? DateTime.Today.Year;

            var emp = await _db.Employees
                .Include(e => e.Department)
                .Include(e => e.Position)
                .Include(e => e.InsuranceProfile)
                .Include(e => e.Dependents)
                .Include(e => e.LaborContracts)
                .Include(e => e.RewardDisciplines)
                .FirstAsync(e => e.EmployeeId == empId.Value);

            var attendance = await _db.AttendanceRecords.Include(a => a.Shift)
                .Where(a => a.EmployeeId == empId.Value && a.WorkDate.Month == m && a.WorkDate.Year == y)
                .OrderBy(a => a.WorkDate)
                .ToListAsync();

            var requests = await _db.LeaveRequests
                .Where(l => l.EmployeeId == empId.Value)
                .OrderByDescending(l => l.LeaveRequestId)
                .Take(10)
                .ToListAsync();

            var storeData = _store.Read();
            int seniorityYears = Math.Max(0, (int)((DateTime.Today - emp.HireDate).TotalDays / 365.25));
            decimal carryOver = DateTime.Today.Month <= 3 ? emp.CarryOverLeaveDays : 0m;
            decimal entitlement = 12m + seniorityYears / 5 + carryOver + emp.CompensatoryLeaveDays;
            decimal used = await _db.LeaveRequests
                .Where(l => l.EmployeeId == emp.EmployeeId && l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved" && l.FromDate.Year == DateTime.Today.Year)
                .SumAsync(l => (decimal?)l.TotalDays) ?? 0m;

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.Attendance = attendance;
            ViewBag.Requests = requests;
            ViewBag.LeaveEntitlement = entitlement;
            ViewBag.LeaveUsed = used;
            ViewBag.MaskedCccd = _enc.MaskValue(emp.NationalIdEncrypted, true);
            ViewBag.MaskedBank = _enc.MaskValue(emp.BankAccountEncrypted, true);
            ViewBag.Pending = string.IsNullOrEmpty(emp.PendingProfileJson) ? null : JsonSerializer.Deserialize<PendingProfileUpdateDto>(emp.PendingProfileJson);
            ViewBag.WorkHistory = storeData.EmployeeWorkHistory.Where(h => h.EmployeeId == emp.EmployeeId).OrderByDescending(h => h.EffectiveDate).ToList();
            ViewBag.Certificates = storeData.Certificates.Where(c => c.EmployeeId == emp.EmployeeId).OrderByDescending(c => c.IssuedDate).ToList();
            ViewBag.Schedule = await _db.AttendanceRecords.Include(a => a.Shift)
                .Where(a => a.EmployeeId == empId.Value && a.WorkDate >= DateTime.Today)
                .OrderBy(a => a.WorkDate).Take(7).ToListAsync();

            return View(emp);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Ess, "Edit")]
        public async Task<IActionResult> RequestProfileUpdate(
            string phoneNumber,
            string address,
            string maritalStatus,
            IFormFile? documentFile,
            string? note)
        {
            int? empId = _scope.CurrentEmployeeId;
            var emp = empId.HasValue ? await _db.Employees.FindAsync(empId.Value) : null;
            if (emp == null || string.IsNullOrWhiteSpace(phoneNumber))
            {
                TempData["Error"] = "Thông tin đề xuất cập nhật không hợp lệ.";
                return RedirectToAction(nameof(MyProfile));
            }

            string? savedDoc = null;
            if (documentFile != null && documentFile.Length > 0 && documentFile.Length <= 5 * 1024 * 1024)
            {
                string ext = Path.GetExtension(documentFile.FileName).ToLowerInvariant();
                if (new[] { ".pdf", ".png", ".jpg", ".jpeg" }.Contains(ext))
                {
                    string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "profiles");
                    System.IO.Directory.CreateDirectory(dir);
                    string fname = $"{Guid.NewGuid():N}{ext}";
                    using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
                    await documentFile.CopyToAsync(stream);
                    savedDoc = $"/uploads/profiles/{fname}";
                }
            }

            emp.PendingProfileJson = JsonSerializer.Serialize(new PendingProfileUpdateDto
            {
                PhoneNumber = phoneNumber.Trim(),
                Address = address?.Trim() ?? "",
                MaritalStatus = maritalStatus,
                NewDocumentPath = savedDoc,
                Note = note?.Trim(),
                RequestedAt = DateTime.Now
            });

            await _db.SaveChangesAsync();
            await _audit.LogAsync("EMPLOYEE_SELF_UPDATE_REQUEST", "Employees", emp.EmployeeCode, null, emp.PendingProfileJson);
            await _notify.SendAsync("nhansu", $"Đề xuất cập nhật hồ sơ từ {emp.FullName}", "Nhân viên gửi yêu cầu cập nhật thông tin cá nhân kèm chứng từ, chờ Nhân sự duyệt.");
            TempData["Success"] = "Đã gửi đề xuất cập nhật thông tin cá nhân, trạng thái: Chờ HR duyệt.";
            return RedirectToAction(nameof(MyProfile));
        }

        // ==================== 3. LỊCH PHÂN CA CÁ NHÂN ====================
        [HttpGet]
        public async Task<IActionResult> MyShifts(int? month, int? year)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Warning"] = "Tài khoản quản trị độc lập không có lịch phân ca.";
                return RedirectToAction("Index", "Home");
            }

            int m = month ?? DateTime.Today.Month;
            int y = year ?? DateTime.Today.Year;

            var records = await _db.AttendanceRecords
                .Include(a => a.Shift)
                .Where(a => a.EmployeeId == empId.Value && a.WorkDate.Month == m && a.WorkDate.Year == y)
                .OrderBy(a => a.WorkDate)
                .ToListAsync();

            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.AllShifts = await _db.Shifts.Where(s => s.IsActive).OrderBy(s => s.ShiftCode).ToListAsync();
            return View(records);
        }

        // ==================== 4. BẢNG CHẤM CÔNG CÁ NHÂN ====================
        [HttpGet]
        public async Task<IActionResult> MyAttendance(int? month, int? year)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Warning"] = "Tài khoản quản trị độc lập không có bảng công cá nhân.";
                return RedirectToAction("Index", "Home");
            }

            int m = month ?? DateTime.Today.Month;
            int y = year ?? DateTime.Today.Year;

            var emp = await _db.Employees.Include(e => e.Department).FirstAsync(e => e.EmployeeId == empId.Value);
            var records = await _db.AttendanceRecords
                .Include(a => a.Shift)
                .Include(a => a.TimesheetPeriod)
                .Where(a => a.EmployeeId == empId.Value && a.WorkDate.Month == m && a.WorkDate.Year == y)
                .OrderByDescending(a => a.WorkDate)
                .ToListAsync();

            var period = await _db.TimesheetPeriods.FirstOrDefaultAsync(t => t.PeriodMonth == m && t.PeriodYear == y);
            ViewBag.Month = m;
            ViewBag.Year = y;
            ViewBag.Department = emp.Department;
            ViewBag.PeriodStatus = period?.ClosingStatus ?? (period?.IsLocked == true ? "Locked" : "Open");
            ViewBag.TodayRecord = records.FirstOrDefault(r => r.WorkDate.Date == DateTime.Today);
            return View(records);
        }

        // ==================== 5. QUỸ PHÉP NĂM & PHÉP NGHỈ BÙ ====================
        [HttpGet]
        public async Task<IActionResult> MyLeaveBalance(int? year)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Warning"] = "Tài khoản quản trị độc lập không có quỹ phép năm.";
                return RedirectToAction("Index", "Home");
            }

            int y = year ?? DateTime.Today.Year;
            var emp = await _db.Employees.Include(e => e.Department).FirstAsync(e => e.EmployeeId == empId.Value);

            int seniorityYears = Math.Max(0, (int)((DateTime.Today - emp.HireDate).TotalDays / 365.25));
            int seniorityBonus = seniorityYears / 5;
            decimal accruedMonthly = y < DateTime.Today.Year ? 12m : (y == DateTime.Today.Year ? DateTime.Today.Month : 0m);
            bool carryOverActive = y == DateTime.Today.Year && DateTime.Today.Month <= 3;
            decimal activeCarryOver = carryOverActive ? emp.CarryOverLeaveDays : 0m;

            var leaves = await _db.LeaveRequests
                .Where(l => l.EmployeeId == empId.Value && l.FromDate.Year == y && l.RequestType != "Resignation")
                .OrderByDescending(l => l.FromDate)
                .ToListAsync();

            decimal usedAnnual = leaves.Where(l => l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved").Sum(l => l.TotalDays);
            decimal pendingAnnual = leaves.Where(l => l.RequestType == "AnnualLeave" && (l.RequestStatus == "Pending" || l.RequestStatus == "PendingHrDirector")).Sum(l => l.TotalDays);
            decimal totalAvailable = accruedMonthly + seniorityBonus + activeCarryOver + emp.CompensatoryLeaveDays;

            ViewBag.Year = y;
            ViewBag.Employee = emp;
            ViewBag.SeniorityYears = seniorityYears;
            ViewBag.SeniorityBonus = seniorityBonus;
            ViewBag.AccruedMonthly = accruedMonthly;
            ViewBag.CarryOverActive = carryOverActive;
            ViewBag.ActiveCarryOver = activeCarryOver;
            ViewBag.UsedAnnual = usedAnnual;
            ViewBag.PendingAnnual = pendingAnnual;
            ViewBag.RemainingAnnual = Math.Max(0m, totalAvailable - usedAnnual);
            return View(leaves);
        }

        // ==================== 6. TRẠNG THÁI ĐƠN TỪ CÁ NHÂN ====================
        [HttpGet]
        public async Task<IActionResult> MyRequests(string? requestType, string? status)
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue)
            {
                TempData["Warning"] = "Tài khoản quản trị độc lập không có đơn từ cá nhân.";
                return RedirectToAction("Index", "Home");
            }

            var emp = await _db.Employees.Include(e => e.Department).FirstAsync(e => e.EmployeeId == empId.Value);
            var q = _db.LeaveRequests
                .Include(l => l.ApproverEmployee)
                .Where(l => l.EmployeeId == empId.Value && l.RequestType != "Resignation")
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(requestType)) q = q.Where(l => l.RequestType == requestType);
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(l => l.RequestStatus == status);

            var list = await q.OrderByDescending(l => l.LeaveRequestId).ToListAsync();

            var delegations = _store.Read().ApprovalDelegations
                .Where(d => d.IsActive && emp.Department?.ManagerEmployeeId == d.FromEmployeeId &&
                            d.FromDate.Date <= DateTime.Today && d.ToDate.Date >= DateTime.Today)
                .ToList();

            ViewBag.RequestType = requestType;
            ViewBag.Status = status;
            ViewBag.ManagerDelegation = delegations.FirstOrDefault();
            return View(list);
        }

        // ==================== 7. PHIẾU LƯƠNG ĐIỆN TỬ BẢO MẬT ====================
        [HttpGet]
        public async Task<IActionResult> MyPayslips()
        {
            int? empId = _scope.CurrentEmployeeId;
            if (!empId.HasValue) return RedirectToAction("Index", "Home");

            var list = await _db.PayrollDetails
                .Include(d => d.PayrollPeriod)
                .Where(d => d.EmployeeId == empId.Value && d.PayrollPeriod!.PayrollStatus == "Locked")
                .OrderByDescending(d => d.PayrollPeriod!.PeriodYear)
                .ThenByDescending(d => d.PayrollPeriod!.PeriodMonth)
                .ToListAsync();
            return View(list);
        }

        [HttpGet]
        public async Task<IActionResult> Payslip(int detailId)
        {
            var detail = await _db.PayrollDetails
                .Include(d => d.PayrollPeriod)
                .Include(d => d.Employee).ThenInclude(e => e!.Department)
                .Include(d => d.Employee).ThenInclude(e => e!.Position)
                .Include(d => d.TaxCalculationDetail)
                .FirstOrDefaultAsync(d => d.PayrollDetailId == detailId &&
                                          d.EmployeeId == _scope.CurrentEmployeeId &&
                                          d.PayrollPeriod!.PayrollStatus == "Locked");

            if (detail == null)
            {
                TempData["Error"] = "Không tìm thấy phiếu lương hoặc phiếu lương chưa được phát hành.";
                return RedirectToAction(nameof(MyPayslips));
            }
            ViewBag.BankMasked = _enc.MaskValue(detail.Employee?.BankAccountEncrypted, true);
            return View("~/Views/Payroll/Payslip.cshtml", detail);
        }
    }
}
