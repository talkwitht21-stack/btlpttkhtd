using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using HRMS.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Quản lý Kế hoạch đào tạo (duyệt GĐ Nhân sự), ghi danh học viên, đánh giá hoàn thành khóa học
    /// với tính năng tự động cấp chứng chỉ và quy trình Nhân viên tự khai báo chứng chỉ chờ Nhân sự xác nhận.
    /// </summary>
    [HasPermission(HrmsModules.Training, "View")]
    public class TrainingsController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;
        private readonly AuditService _audit;
        private readonly NotificationService _notify;
        private readonly IWebHostEnvironment _env;

        public TrainingsController(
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

        public async Task<IActionResult> Index()
        {
            var data = _store.Read();
            ViewBag.Certificates = data.Certificates;
            ViewBag.Employees = await _db.Employees.Where(e => e.WorkStatus != "Resigned").OrderBy(e => e.FullName).ToListAsync();
            ViewBag.IsHrDirector = _scope.IsHrDirector;
            ViewBag.IsHrRole = _scope.IsHrRole;
            ViewBag.CanCreateCourse = _scope.IsHrRole || _scope.IsDeptManager;
            ViewBag.CanApprove = _scope.HasPermission(HrmsModules.Training, "Approve");
            ViewBag.CanEdit = _scope.HasPermission(HrmsModules.Training, "Edit");
            ViewBag.MyEmployeeId = _scope.CurrentEmployeeId;
            return View(data.Trainings);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Create")]
        public async Task<IActionResult> AddCourse(string courseCode, string courseName, string trainer, DateTime startDate, DateTime endDate, decimal budgetAmount = 15000000m)
        {
            if (string.IsNullOrWhiteSpace(courseCode) || string.IsNullOrWhiteSpace(courseName) || endDate < startDate)
            {
                TempData["Error"] = "Thông tin khóa đào tạo không hợp lệ (ngày kết thúc phải sau ngày bắt đầu).";
                return RedirectToAction(nameof(Index));
            }

            string cleanCode = courseCode.Trim().ToUpperInvariant();
            bool autoApprove = _scope.IsHrDirector;

            _store.Update(d =>
            {
                int id = d.Trainings.Count == 0 ? 1 : d.Trainings.Max(t => t.Id) + 1;
                d.Trainings.Add(new TrainingCourseItem
                {
                    Id = id,
                    CourseCode = cleanCode,
                    CourseName = courseName.Trim(),
                    Trainer = trainer?.Trim() ?? "",
                    BudgetAmount = Math.Max(0m, budgetAmount),
                    StartDate = startDate,
                    EndDate = endDate,
                    ApprovalStatus = autoApprove ? "Approved" : "PendingHrDirector",
                    Status = autoApprove ? "Đang triển khai" : "Chờ GĐNS duyệt kế hoạch"
                });
            });

            if (!autoApprove)
            {
                await _notify.SendAsync("gdnhansu", $"Phê duyệt kế hoạch đào tạo {cleanCode}", $"Khóa học: {courseName.Trim()} • Ngân sách dự kiến: {budgetAmount:N0} VND.");
            }

            await _audit.LogAsync("TRAINING_PLAN", "TrainingCourses", cleanCode, null, $"{courseName} (Budget={budgetAmount:N0})");
            TempData["Success"] = autoApprove ? "Đã lập và phê duyệt khóa đào tạo." : "Đã lập kế hoạch đào tạo và gửi Giám đốc Nhân sự phê duyệt.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Approve")]
        public async Task<IActionResult> ApproveCourse(int id, bool approve)
        {
            string? courseName = null;
            _store.Update(d =>
            {
                var c = d.Trainings.FirstOrDefault(t => t.Id == id);
                if (c == null) return;
                courseName = $"{c.CourseCode} - {c.CourseName}";
                c.ApprovalStatus = approve ? "Approved" : "Rejected";
                c.Status = approve ? "Đang triển khai" : "Từ chối kế hoạch";
            });

            if (courseName == null) return RedirectToAction(nameof(Index));
            await _audit.LogAsync("TRAINING_APPROVE", "TrainingCourses", id.ToString(), null, $"{courseName} -> {(approve ? "Approved" : "Rejected")}");
            TempData[approve ? "Success" : "Warning"] = approve
                ? $"Đã phê duyệt kế hoạch khóa đào tạo {courseName}."
                : $"Đã từ chối kế hoạch khóa đào tạo {courseName}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Edit")]
        public async Task<IActionResult> EnrollEmployee(int courseId, int employeeId)
        {
            var emp = await _db.Employees.FindAsync(employeeId);
            if (emp == null) return RedirectToAction(nameof(Index));

            bool ok = false;
            string msg = "";
            _store.Update(d =>
            {
                var course = d.Trainings.FirstOrDefault(t => t.Id == courseId);
                if (course == null) { msg = "Không tìm thấy khóa đào tạo."; return; }
                if (course.ApprovalStatus != "Approved") { msg = "Khóa đào tạo chưa được Giám đốc Nhân sự phê duyệt."; return; }
                if (course.Enrollments.Any(e => e.EmployeeId == employeeId)) { msg = "Nhân sự này đã được ghi danh vào khóa học."; return; }

                course.Enrollments.Add(new TrainingEnrollmentItem
                {
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = $"{emp.EmployeeCode} - {emp.FullName}",
                    AttendancePercent = 100m,
                    CompletionStatus = "Đang học"
                });
                ok = true;
            });

            if (!ok)
            {
                TempData["Error"] = msg;
                return RedirectToAction(nameof(Index));
            }

            await _audit.LogAsync("TRAINING_ENROLL", "TrainingCourses", courseId.ToString(), null, $"Ghi danh {emp.EmployeeCode}");
            TempData["Success"] = $"Đã ghi danh {emp.FullName} vào danh sách học viên.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Đánh giá kết quả hoàn thành khóa học; nếu Đạt sẽ tự động cấp chứng chỉ vào Hồ sơ 360°.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Edit")]
        public async Task<IActionResult> EvaluateEnrollment(int courseId, int employeeId, decimal examScore, bool passed, decimal attendancePercent = 100m)
        {
            string? empName = null;
            string? issuedCert = null;

            _store.Update(d =>
            {
                var course = d.Trainings.FirstOrDefault(t => t.Id == courseId);
                var enr = course?.Enrollments.FirstOrDefault(e => e.EmployeeId == employeeId);
                if (course == null || enr == null) return;

                enr.AttendancePercent = Math.Clamp(attendancePercent, 0m, 100m);
                enr.ExamScore = Math.Clamp(examScore, 0m, 100m);
                enr.CompletionStatus = passed ? "Đạt" : "Không đạt";
                empName = enr.EmployeeName;

                if (passed && !enr.CertificateIssued)
                {
                    enr.CertificateIssued = true;
                    int nextId = d.Certificates.Count == 0 ? 1 : d.Certificates.Max(x => x.Id) + 1;
                    issuedCert = $"Chứng nhận hoàn thành khóa {course.CourseName}";
                    d.Certificates.Insert(0, new CertificateItem
                    {
                        Id = nextId,
                        EmployeeId = employeeId,
                        EmployeeName = enr.EmployeeName,
                        CertificateName = issuedCert,
                        IssuedBy = string.IsNullOrWhiteSpace(course.Trainer) ? "Công ty CP Công nghệ Thăng Long" : course.Trainer,
                        IssuedDate = DateTime.Today,
                        CourseCode = course.CourseCode,
                        VerificationStatus = "Verified"
                    });
                }

                if (course.Enrollments.Count > 0 && course.Enrollments.All(e => e.CompletionStatus != "Đang học"))
                {
                    course.Status = "Đã hoàn thành";
                }
            });

            if (empName == null)
            {
                TempData["Error"] = "Không tìm thấy học viên trong khóa đào tạo.";
                return RedirectToAction(nameof(Index));
            }

            await _audit.LogAsync("TRAINING_EVALUATE", "TrainingCourses", courseId.ToString(), null, $"{empName} - Điểm {examScore} - {(passed ? "Đạt" : "Không đạt")}");
            TempData["Success"] = issuedCert != null
                ? $"Đã đánh giá Đạt ({examScore} điểm) cho {empName} và tự động cấp chứng chỉ vào Hồ sơ nhân sự."
                : $"Đã cập nhật kết quả học tập cho {empName}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Create")]
        public async Task<IActionResult> AddCertificate(int employeeId, string certificateName, string issuedBy, DateTime issuedDate, IFormFile? certFile = null)
        {
            var emp = await _db.Employees.FindAsync(employeeId);
            if (emp == null || string.IsNullOrWhiteSpace(certificateName))
            {
                TempData["Error"] = "Thiếu thông tin chứng chỉ.";
                return RedirectToAction(nameof(Index));
            }

            string? savedPath = await SaveCertificateFileAsync(certFile);
            string verifyStatus = _scope.IsHrRole ? "Verified" : "PendingVerification";

            _store.Update(d =>
            {
                int id = d.Certificates.Count == 0 ? 1 : d.Certificates.Max(c => c.Id) + 1;
                d.Certificates.Insert(0, new CertificateItem
                {
                    Id = id,
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = $"{emp.EmployeeCode} - {emp.FullName}",
                    CertificateName = certificateName.Trim(),
                    IssuedBy = issuedBy?.Trim() ?? "",
                    IssuedDate = issuedDate,
                    FilePath = savedPath,
                    VerificationStatus = verifyStatus
                });
            });

            await _audit.LogAsync("CERTIFICATE_ADD", "EmployeeCertificates", emp.EmployeeCode, null, $"{certificateName} ({verifyStatus})");
            TempData["Success"] = verifyStatus == "Verified"
                ? "Đã cập nhật và xác nhận chứng chỉ vào hồ sơ nhân sự."
                : "Đã gửi chứng chỉ chờ Phòng Nhân sự xác nhận.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Nhân viên tự khai báo chứng chỉ chuyên môn bên ngoài kèm bản scan chờ Nhân sự xác nhận.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Create")]
        public async Task<IActionResult> SubmitExternalCertificate(string certificateName, string issuedBy, DateTime issuedDate, IFormFile? certFile)
        {
            int? myEmpId = _scope.CurrentEmployeeId;
            if (!myEmpId.HasValue || string.IsNullOrWhiteSpace(certificateName))
            {
                TempData["Error"] = "Thiếu tên chứng chỉ hoặc thông tin nhân viên.";
                return RedirectToAction(nameof(Index));
            }

            var emp = await _db.Employees.FindAsync(myEmpId.Value);
            if (emp == null) return RedirectToAction(nameof(Index));

            string? savedPath = await SaveCertificateFileAsync(certFile);
            _store.Update(d =>
            {
                int id = d.Certificates.Count == 0 ? 1 : d.Certificates.Max(c => c.Id) + 1;
                d.Certificates.Insert(0, new CertificateItem
                {
                    Id = id,
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = $"{emp.EmployeeCode} - {emp.FullName}",
                    CertificateName = certificateName.Trim(),
                    IssuedBy = issuedBy?.Trim() ?? "",
                    IssuedDate = issuedDate,
                    FilePath = savedPath,
                    VerificationStatus = "PendingVerification"
                });
            });

            await _notify.SendAsync("nhansu", $"Xác nhận chứng chỉ mới của {emp.FullName}", certificateName.Trim());
            await _audit.LogAsync("CERTIFICATE_SUBMIT", "EmployeeCertificates", emp.EmployeeCode, null, certificateName.Trim());
            TempData["Success"] = "Đã gửi khai báo chứng chỉ mới chờ bộ phận Nhân sự xác nhận vào Hồ sơ 360°.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission(HrmsModules.Training, "Approve")]
        public async Task<IActionResult> VerifyCertificate(int id, bool approve)
        {
            string? certName = null;
            _store.Update(d =>
            {
                var c = d.Certificates.FirstOrDefault(x => x.Id == id);
                if (c == null) return;
                certName = $"{c.EmployeeName} - {c.CertificateName}";
                c.VerificationStatus = approve ? "Verified" : "Rejected";
            });

            if (certName == null) return RedirectToAction(nameof(Index));
            await _audit.LogAsync("CERTIFICATE_VERIFY", "EmployeeCertificates", id.ToString(), null, $"{certName} -> {(approve ? "Verified" : "Rejected")}");
            TempData[approve ? "Success" : "Warning"] = approve
                ? $"Đã xác nhận hợp lệ chứng chỉ {certName} lên Hồ sơ 360°."
                : $"Đã từ chối xác nhận chứng chỉ {certName}.";
            return RedirectToAction(nameof(Index));
        }

        private async Task<string?> SaveCertificateFileAsync(IFormFile? file)
        {
            if (file == null || file.Length == 0 || file.Length > 5 * 1024 * 1024) return null;
            string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            string[] allowed = { ".pdf", ".jpg", ".jpeg", ".png" };
            if (!allowed.Contains(ext)) return null;

            string dir = Path.Combine(_env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot"), "uploads", "certificates");
            Directory.CreateDirectory(dir);
            string fname = $"{Guid.NewGuid():N}{ext}";
            using var stream = new FileStream(Path.Combine(dir, fname), FileMode.Create);
            await file.CopyToAsync(stream);
            return $"/uploads/certificates/{fname}";
        }
    }
}
