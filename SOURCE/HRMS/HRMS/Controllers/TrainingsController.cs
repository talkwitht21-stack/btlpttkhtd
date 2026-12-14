using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>Quản lý kế hoạch đào tạo và cập nhật chứng chỉ đào tạo vào hồ sơ nhân sự.</summary>
    [HasPermission(HrmsModules.Training, "View")]
    public class TrainingsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly AuditService _audit;

        public TrainingsController(AppDbContext db, AppJsonStore store, AuditService audit)
        {
            _db = db;
            _store = store;
            _audit = audit;
        }

        public async Task<IActionResult> Index()
        {
            var data = _store.Read();
            ViewBag.Certificates = data.Certificates;
            ViewBag.Employees = await _db.Employees.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.FullName).ToListAsync();
            return View(data.Trainings);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Create")]
        public async Task<IActionResult> AddCourse(string courseCode, string courseName, string trainer, DateTime startDate, DateTime endDate)
        {
            if (string.IsNullOrWhiteSpace(courseCode) || string.IsNullOrWhiteSpace(courseName) || endDate < startDate)
            {
                TempData["Error"] = "Thông tin khóa đào tạo không hợp lệ (ngày kết thúc phải sau ngày bắt đầu).";
                return RedirectToAction(nameof(Index));
            }
            _store.Update(d =>
            {
                int id = d.Trainings.Count == 0 ? 1 : d.Trainings.Max(t => t.Id) + 1;
                d.Trainings.Add(new TrainingCourseItem { Id = id, CourseCode = courseCode.Trim().ToUpper(), CourseName = courseName.Trim(), Trainer = trainer ?? "", StartDate = startDate, EndDate = endDate, Status = "Đang lên kế hoạch" });
            });
            await _audit.LogAsync("TRAINING_PLAN", "TrainingCourses", courseCode, null, courseName);
            TempData["Success"] = "Đã lập kế hoạch đào tạo.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Create")]
        public async Task<IActionResult> AddCertificate(int employeeId, string certificateName, string issuedBy, DateTime issuedDate)
        {
            var emp = await _db.Employees.FindAsync(employeeId);
            if (emp == null || string.IsNullOrWhiteSpace(certificateName)) { TempData["Error"] = "Thiếu thông tin chứng chỉ."; return RedirectToAction(nameof(Index)); }
            _store.Update(d =>
            {
                int id = d.Certificates.Count == 0 ? 1 : d.Certificates.Max(c => c.Id) + 1;
                d.Certificates.Add(new CertificateItem { Id = id, EmployeeId = emp.EmployeeId, EmployeeName = emp.FullName, CertificateName = certificateName.Trim(), IssuedBy = issuedBy ?? "", IssuedDate = issuedDate });
            });
            await _audit.LogAsync("CERTIFICATE_ADD", "EmployeeCertificates", emp.EmployeeCode, null, certificateName);
            TempData["Success"] = "Đã cập nhật chứng chỉ vào hồ sơ nhân sự.";
            return RedirectToAction(nameof(Index));
        }
    }
}
