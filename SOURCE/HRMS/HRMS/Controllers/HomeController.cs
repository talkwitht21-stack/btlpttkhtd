using HRMS.Data;
using HRMS.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HRMS.Controllers
{
    /// <summary>
    /// Bộ điều phối Trang chủ Bảng điều khiển quản trị theo vai trò và Trung tâm Thông báo.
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
            ViewBag.TotalActiveEmployees = await _db.Employees.CountAsync(e => e.WorkStatus != "Resigned");
            ViewBag.ProbationCount = await _db.Employees.CountAsync(e => e.WorkStatus == "Probation");
            ViewBag.DepartmentCount = await _db.Departments.CountAsync(d => d.DepartmentStatus == "Active");
            ViewBag.ExpiringContracts = await _db.LaborContracts
                .Include(c => c.Employee)
                .Where(c => c.IsExpiringSoon || c.ContractStatus == "ExpiringSoon")
                .OrderBy(c => c.EndDate)
                .Take(5)
                .ToListAsync();

            ViewBag.PendingLeaves = await _db.LeaveRequests.CountAsync(l => l.RequestType != "Resignation" && (l.RequestStatus == "Pending" || l.RequestStatus == "PendingHrDirector"));
            ViewBag.PendingResignations = await _db.LeaveRequests.CountAsync(l => l.RequestType == "Resignation" && l.RequestStatus != "Completed" && l.RequestStatus != "Rejected");
            ViewBag.PendingRecruitments = await _db.RecruitmentRequests.CountAsync(r => r.RequestStatus == "PendingHrDirector" || r.RequestStatus == "PendingBoard");
            ViewBag.PendingContracts = await _db.LaborContracts.CountAsync(c => c.ContractStatus == "PendingApproval");

            var latestPayroll = await _db.PayrollPeriods
                .OrderByDescending(p => p.PeriodYear).ThenByDescending(p => p.PeriodMonth)
                .FirstOrDefaultAsync();
            ViewBag.LatestPayroll = latestPayroll;

            string username = _scope.CurrentUsername;
            ViewBag.RecentNotifications = _store.Read().Notifications
                .Where(n => string.IsNullOrEmpty(n.RecipientRoleOrUsername) ||
                            n.RecipientRoleOrUsername.Equals(username, StringComparison.OrdinalIgnoreCase) ||
                            n.RecipientRoleOrUsername == "ALL" ||
                            _scope.IsHrDirector || _scope.IsSysAdmin)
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
