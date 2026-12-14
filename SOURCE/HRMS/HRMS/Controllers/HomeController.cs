using HRMS.Data;
using HRMS.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Bộ điều phối Bảng điều khiển chuyên biệt theo từng vai trò người dùng và Trung tâm Thông báo điện tử.
    /// </summary>
    [Authorize]
    public class HomeController : Controller
    {
        private readonly AppDbContext _db;
        private readonly AppJsonStore _store;
        private readonly ScopeService _scope;

        public HomeController(AppDbContext db, AppJsonStore store, ScopeService scope)
        {
            _db = db;
            _store = store;
            _scope = scope;
        }

        public async Task<IActionResult> Index()
        {
            var storeData = _store.Read();
            string roleDashboardMode = "Employee";
            string roleBannerTitle = "Không gian Tự phục vụ Nhân viên";
            string roleBannerSubtitle = "Theo dõi công, lịch phân ca, quỹ phép năm, trạng thái đơn từ và phiếu lương cá nhân";

            if (_scope.IsSysAdmin)
            {
                roleDashboardMode = "SysAdmin";
                roleBannerTitle = "Bảng điều khiển Quản trị viên Hệ thống";
                roleBannerSubtitle = "Giám sát bảo mật tài khoản, phân quyền truy cập, nhật ký kiểm toán, sao lưu dữ liệu và hỗ trợ kỹ thuật";
            }
            else if (_scope.IsBoard)
            {
                roleDashboardMode = "Board";
                roleBannerTitle = "Bảng điều khiển Ban Giám đốc & Lãnh đạo cấp cao";
                roleBannerSubtitle = "Điều hành định biên nhân lực, phê duyệt vượt định biên, quyết định cấp cao và khóa sổ quỹ lương toàn công ty";
            }
            else if (_scope.IsHrDirector)
            {
                roleDashboardMode = "HrDirector";
                roleBannerTitle = "Bảng điều khiển Giám đốc Nhân sự";
                roleBannerSubtitle = "Phê duyệt hợp đồng, thư mời nhận việc, quyết định nhân sự, khóa sổ bảng công, biến động BHXH và bảng lương cấp 2";
            }
            else if (_scope.IsAccountant)
            {
                roleDashboardMode = "Accountant";
                roleBannerTitle = "Bảng điều khiển Kế toán Tiền lương & Kế toán Trưởng";
                roleBannerSubtitle = "Đối soát bảng lương cấp 1, kiểm tra thuế TNCN, trích nộp BHXH 3 quỹ và kết xuất lệnh chi lương ngân hàng";
            }
            else if (_scope.IsCbRole)
            {
                roleDashboardMode = "CbSpecialist";
                roleBannerTitle = "Bảng điều khiển Chuyên viên Tiền lương & Phúc lợi";
                roleBannerSubtitle = "Quản trị ca làm việc, chấm công, quỹ phép năm, tính toán tiền lương, thuế TNCN và chế độ bảo hiểm xã hội";
            }
            else if (_scope.IsHrRole)
            {
                roleDashboardMode = "HrSpecialist";
                roleBannerTitle = "Bảng điều khiển Chuyên viên Nhân sự & Tuyển dụng";
                roleBannerSubtitle = "Quản lý cơ cấu tổ chức, hồ sơ 360°, hợp đồng lao động, phễu ứng viên, tiếp nhận nhân sự mới và đào tạo";
            }
            else if (_scope.IsDeptManager)
            {
                roleDashboardMode = "DeptManager";
                roleBannerTitle = "Bảng điều khiển Trưởng bộ phận & Quản lý cấp trung";
                roleBannerSubtitle = "Quản trị quân số đơn vị, phân ca, phê duyệt đơn từ cấp 1, yêu cầu tuyển dụng và đánh giá hiệu suất KPI";
            }

            ViewBag.RoleDashboardMode = roleDashboardMode;
            ViewBag.RoleBannerTitle = roleBannerTitle;
            ViewBag.RoleBannerSubtitle = roleBannerSubtitle;

            // Số liệu toàn công ty / điều hành
            ViewBag.TotalActiveEmployees = await _db.Employees.CountAsync(e => e.WorkStatus != "Resigned");
            ViewBag.TotalApprovedQuota = await _db.Positions.SumAsync(p => (int?)p.HeadcountLimit) ?? 0;
            ViewBag.ProbationCount = await _db.Employees.CountAsync(e => e.WorkStatus == "Probation");
            ViewBag.DepartmentCount = await _db.Departments.CountAsync(d => d.DepartmentStatus == "Active");
            ViewBag.ExpiringContracts = await _db.LaborContracts
                .Include(c => c.Employee)
                .Where(c => c.IsExpiringSoon || c.ContractStatus == "ExpiringSoon")
                .OrderBy(c => c.EndDate)
                .Take(5)
                .ToListAsync();

            ViewBag.ExpiringBhytCount = await _db.InsuranceProfiles
                .CountAsync(i => i.CardExpiryDate.HasValue && i.CardExpiryDate.Value <= DateTime.Today.AddDays(30));

            ViewBag.PendingLeaves = await _db.LeaveRequests.CountAsync(l => l.RequestType != "Resignation" && (l.RequestStatus == "Pending" || l.RequestStatus == "PendingHrDirector"));
            ViewBag.PendingResignations = await _db.LeaveRequests.CountAsync(l => l.RequestType == "Resignation" && l.RequestStatus != "Completed" && l.RequestStatus != "Rejected");
            ViewBag.PendingRecruitments = await _db.RecruitmentRequests.CountAsync(r => r.RequestStatus == "PendingHrDirector" || r.RequestStatus == "PendingBoard");
            ViewBag.PendingContracts = await _db.LaborContracts.CountAsync(c => c.ContractStatus == "PendingApproval");
            ViewBag.PendingDecisions = await _db.RewardDisciplines.CountAsync(d => d.DecisionStatus == "PendingHrDirector" || d.DecisionStatus == "PendingBoard");
            ViewBag.PendingQuotaProposals = storeData.QuotaProposals.Count(q => q.Status == "PendingHrDirector" || q.Status == "PendingBoard");
            ViewBag.MissingTaxCodeCount = await _db.Employees.CountAsync(e => e.WorkStatus != "Resigned" && (e.TaxCode == null || e.TaxCode == ""));

            var latestPayroll = await _db.PayrollPeriods
                .OrderByDescending(p => p.PeriodYear).ThenByDescending(p => p.PeriodMonth)
                .FirstOrDefaultAsync();
            ViewBag.LatestPayroll = latestPayroll;

            // Số liệu Quản trị viên hệ thống
            ViewBag.ActiveAccountsCount = await _db.UserAccounts.CountAsync(u => u.AccountStatus == "Active");
            ViewBag.LockedAccountsCount = await _db.UserAccounts.CountAsync(u => u.AccountStatus != "Active");
            ViewBag.TotalAuditLogsCount = await _db.AuditLogs.CountAsync();
            ViewBag.OpenTicketsCount = storeData.Tickets.Count(t => t.Status != "Đã giải quyết" && t.Status != "Đã đóng");
            ViewBag.RetryQueueCount = storeData.Notifications.Count(n => n.DeliveryStatus == "RetryQueue");

            // Số liệu Trưởng bộ phận
            if (_scope.IsDeptManager)
            {
                var deptIds = await _scope.GetAccessibleDepartmentIdsAsync();
                ViewBag.DeptHeadcount = await _db.Employees.CountAsync(e => deptIds.Contains(e.DepartmentId) && e.WorkStatus != "Resigned");
                ViewBag.DeptPendingRequests = await _db.LeaveRequests
                    .Include(l => l.Employee)
                    .CountAsync(l => l.Employee != null && deptIds.Contains(l.Employee.DepartmentId) && l.RequestStatus == "Pending");
                ViewBag.DeptPendingKpi = await _db.PerformanceReviews
                    .Include(p => p.Employee)
                    .CountAsync(p => p.Employee != null && deptIds.Contains(p.Employee.DepartmentId) && p.ReviewStatus != "Finalized");
            }

            // Số liệu cá nhân ESS
            if (_scope.CurrentEmployeeId.HasValue)
            {
                int myId = _scope.CurrentEmployeeId.Value;
                var me = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.EmployeeId == myId);
                int curMonth = DateTime.Today.Month;
                int curYear = DateTime.Today.Year;
                ViewBag.MyWorkUnitsThisMonth = await _db.AttendanceRecords
                    .Where(a => a.EmployeeId == myId && a.WorkDate.Month == curMonth && a.WorkDate.Year == curYear)
                    .SumAsync(a => (decimal?)a.WorkUnit) ?? 0m;
                decimal usedAnnual = await _db.LeaveRequests
                    .Where(l => l.EmployeeId == myId && l.RequestType == "AnnualLeave" && l.RequestStatus == "Approved" && l.FromDate.Year == curYear)
                    .SumAsync(l => (decimal?)l.TotalDays) ?? 0m;
                int seniorityBonus = me != null ? Math.Max(0, (int)((DateTime.Today - me.HireDate).TotalDays / (365.25 * 5))) : 0;
                decimal carryOver = (me != null && DateTime.Today.Month <= 3) ? me.CarryOverLeaveDays : 0m;
                ViewBag.MyRemainingLeave = Math.Max(0m, 12m + seniorityBonus + carryOver - usedAnnual);
                ViewBag.MyCompensatoryLeave = me?.CompensatoryLeaveDays ?? 0m;
                ViewBag.MyPendingRequestsCount = await _db.LeaveRequests.CountAsync(l => l.EmployeeId == myId && (l.RequestStatus == "Pending" || l.RequestStatus == "PendingHrDirector"));
            }

            string username = _scope.CurrentUsername;
            ViewBag.RecentNotifications = storeData.Notifications
                .Where(n => string.IsNullOrEmpty(n.RecipientRoleOrUsername) ||
                            n.RecipientRoleOrUsername.Equals(username, StringComparison.OrdinalIgnoreCase) ||
                            n.RecipientRoleOrUsername == "ALL" ||
                            _scope.IsHrDirector || _scope.IsSysAdmin)
                .OrderByDescending(n => n.CreatedAt)
                .Take(6)
                .ToList();

            return View();
        }

        [HttpGet]
        public IActionResult Notifications()
        {
            string username = _scope.CurrentUsername;
            var list = _store.Read().Notifications
                .Where(n => _scope.IsSysAdmin || _scope.IsHrDirector ||
                            n.RecipientRoleOrUsername == "ALL" ||
                            n.RecipientRoleOrUsername.Equals(username, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(n => n.CreatedAt)
                .ToList();

            _store.Update(data =>
            {
                foreach (var n in data.Notifications.Where(x => x.RecipientRoleOrUsername.Equals(username, StringComparison.OrdinalIgnoreCase)))
                {
                    n.IsRead = true;
                }
            });

            return View(list);
        }

        [AllowAnonymous]
        public IActionResult Error()
        {
            ViewBag.StatusCode = Response.StatusCode;
            return View();
        }
    }
}
