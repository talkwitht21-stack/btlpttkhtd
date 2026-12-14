using HRMS.Data;
using HRMS.Security;
using HRMS.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

// ============================================================================
// TỆP KHỞI TẠO ỨNG DỤNG WEB - PHẦN MỀM QUẢN LÝ NHÂN SỰ CÔNG TY (HRMS)
// Nền tảng: ASP.NET Core MVC (.NET 10) + Entity Framework Core 10 + SQL Server
// CSDL: HRMSDb (Mã hóa AES-256, AuditLog Append-only)
// ============================================================================

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Đăng ký các dịch vụ bảo mật và nghiệp vụ dùng chung
builder.Services.AddSingleton<EncryptionService>();
builder.Services.AddSingleton<PermissionStampService>();
builder.Services.AddSingleton<AppJsonStore>();

builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<ScopeService>();
builder.Services.AddScoped<PayrollEngineService>();

// Đăng ký tác vụ lập lịch chạy ngầm định kỳ
builder.Services.AddHostedService<ScheduledJobsService>();

// Cấu hình xác thực Cookie kết hợp kiểm tra làm mới quyền phiên tức thời
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                var stampSvc = context.HttpContext.RequestServices.GetRequiredService<PermissionStampService>();
                await stampSvc.ValidatePrincipalAsync(context);
            }
        };
    });

var app = builder.Build();

// Khởi tạo CSDL, Trigger Append-only và dữ liệu mẫu khi chạy ứng dụng
await DbInitializer.InitializeAsync(app.Services);

// Hỗ trợ lệnh xuất DDL từ mô hình EF Core nếu truyền cờ --export-ddl
if (args.Contains("--export-ddl"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    string ddl = db.Database.GenerateCreateScript();
    string outPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "..", "HRMS_Generated_DDL.sql"));
    await File.WriteAllTextAsync(outPath, ddl);
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}
app.UseStatusCodePagesWithReExecute("/Home/Error");

app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
