using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Services;
using NhatDucSoftware.Web.Components;
using NhatDucSoftware.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Production: avoid FileSystemWatcher/inotify (Render Linux limit). Dev keeps hot-reload.
var reloadConfigOnChange = builder.Environment.IsDevelopment();
builder.Configuration.AddJsonFile("appsettings.Secrets.json", optional: true, reloadOnChange: reloadConfigOnChange);

static void SetEnvIfEmpty(string key, string? value)
{
    if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(key))
        && !string.IsNullOrWhiteSpace(value))
    {
        Environment.SetEnvironmentVariable(key, value.Trim());
    }
}

SetEnvIfEmpty("GOOGLE_DRIVE_CLIENT_ID", builder.Configuration["GoogleDrive:ClientId"]);
SetEnvIfEmpty("GOOGLE_DRIVE_CLIENT_SECRET", builder.Configuration["GoogleDrive:ClientSecret"]);
SetEnvIfEmpty("GOOGLE_DRIVE_REFRESH_TOKEN", builder.Configuration["GoogleDrive:RefreshToken"]);
SetEnvIfEmpty("NHATDUC_GMAIL_REFRESH_TOKEN", builder.Configuration["GoogleDrive:GmailRefreshToken"]);

var connectionString = builder.Configuration.GetConnectionString("Default");
var dbPassword = builder.Configuration["Database:Password"]
    ?? Environment.GetEnvironmentVariable("SUPABASE_DB_PASSWORD");
DbContext.Configure(
    string.IsNullOrWhiteSpace(connectionString) ? null : connectionString,
    dbPassword);

Console.WriteLine("Đang kết nối database...");
try
{
    DatabaseInitializer.Initialize();
    Console.WriteLine("Database sẵn sàng.");
    SetEnvIfEmpty("NHATDUC_GMAIL_REFRESH_TOKEN", AppSettingsService.Get("NHATDUC_GMAIL_REFRESH_TOKEN"));
}
catch (Exception ex)
{
    Console.WriteLine($"Database chưa kết nối được. Trang vẫn mở để không treo: {ex.Message}");
}

// Persist DP keys in Postgres so auth/antiforgery cookies survive Render restarts.
builder.Services.AddDataProtection()
    .SetApplicationName("NhatDucSoftware");
builder.Services.Configure<KeyManagementOptions>(options =>
{
    options.XmlRepository = new PostgresXmlRepository();
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddHubOptions(options =>
    {
        options.MaximumReceiveMessageSize = 52 * 1024 * 1024;
    });

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.Events.OnRedirectToAccessDenied = async context =>
        {
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.WriteAsync(
                "<p>Không có quyền truy cập.</p><p><a href=\"/notifications\">Về trang thông báo</a></p>");
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        if (context.HttpContext.Request.Path.StartsWithSegments("/account/login"))
        {
            context.HttpContext.Response.Redirect("/login?error=rate");
            return;
        }

        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsync("Quá nhiều yêu cầu. Vui lòng thử lại sau.", token);
    };
    options.AddPolicy("login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 8,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.AddPolicy("export", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                ?? httpContext.Connection.RemoteIpAddress?.ToString()
                ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<UserSession>();
builder.Services.AddScoped<LoadingService>();
builder.Services.AddScoped<AnnouncementBellState>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<StudentService>();
builder.Services.AddScoped<CourseService>();
builder.Services.AddScoped<ClassService>();
builder.Services.AddScoped<TeacherService>();
builder.Services.AddScoped<PaymentService>();
builder.Services.AddScoped<AttendanceService>();
builder.Services.AddScoped<EvaluationService>();
builder.Services.AddScoped<HomeworkService>();
builder.Services.AddScoped<HomeworkMediaService>();
builder.Services.AddSingleton<NhatDucSoftware.Web.Services.StaticAssetVersion>();
builder.Services.AddSingleton<ThemeService>();
builder.Services.AddScoped<HomeworkLinkSubmit>();
builder.Services.AddSingleton<NhatDucSoftware.Web.Services.HomeworkAutoGradeWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<NhatDucSoftware.Web.Services.HomeworkAutoGradeWorker>());
builder.Services.AddHttpClient();
builder.Services.AddScoped(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(GeminiHomeworkClient));
    http.Timeout = TimeSpan.FromMinutes(3);
    var key = Environment.GetEnvironmentVariable("GEMINI_API_KEY") ?? "";
    var model = Environment.GetEnvironmentVariable("GEMINI_MODEL")
        ?? config["Gemini:Model"]
        ?? "gemini-2.5-flash";
    // GEMINI_BASE_URL: proxy (cloudflare/gemini-proxy) used when Google refuses the Render server's location.
    return new GeminiHomeworkClient(
        http,
        key,
        model,
        sp.GetService<ILogger<GeminiHomeworkClient>>(),
        Environment.GetEnvironmentVariable("GEMINI_BASE_URL"),
        Environment.GetEnvironmentVariable("GEMINI_PROXY_SECRET"));
});
builder.Services.AddScoped(sp =>
{
    var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(ZaloBotClient));
    http.Timeout = TimeSpan.FromSeconds(15);
    var logger = sp.GetService<ILogger<ZaloBotClient>>();
    var tokens = ZaloBotTokens.Read(
        Environment.GetEnvironmentVariable("ZALO_BOT_TOKEN"),
        Environment.GetEnvironmentVariable("ZALO_BOT_TOKENS"));
    var bots = tokens
        .Select(item => (item.Key, new ZaloBotClient(http, item.Token, "", logger)))
        .ToList();
    return new ZaloBotDirectory(bots);
});
builder.Services.AddScoped<ZaloChatService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<TeacherTimesheetService>();
builder.Services.AddScoped<TeacherTimesheetNotificationService>();
builder.Services.AddScoped<ClassScheduleService>();
builder.Services.AddScoped<ExcelExportService>();
builder.Services.AddScoped<TeacherProfileService>();
builder.Services.AddScoped<ExpenseService>();
builder.Services.AddScoped<IncomeService>();
builder.Services.AddScoped<TeacherHomeAlertService>();
builder.Services.AddScoped<AnnouncementService>();
builder.Services.AddScoped<GoogleDriveService>(sp =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var settings = new GoogleDriveSettings
    {
        RootFolderId = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_ROOT_FOLDER_ID")
            ?? config["GoogleDrive:RootFolderId"]
            ?? "1g1sl-pKk1d3sixMkpXbSWmiFDXb55u-n",
        TeacherProfileRootFolderId = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_TEACHER_PROFILE_ROOT_FOLDER_ID")
            ?? config["GoogleDrive:TeacherProfileRootFolderId"]
            ?? "1yq8ByWsZv5-AQiteWVbETVKpcplQBcbq",
        ExpenseRootFolderId = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_EXPENSE_ROOT_FOLDER_ID")
            ?? config["GoogleDrive:ExpenseRootFolderId"]
            ?? "1Hh5whYpr638YxI9JMO8Y8R_Zyiy7wS6T",
        HomeworkRootFolderId = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_HOMEWORK_ROOT_FOLDER_ID")
            ?? config["GoogleDrive:HomeworkRootFolderId"]
            ?? "1i9Y9XjhW2emcYJzC5F3Ho1HzFzDLLIiU",
        AnnouncementRootFolderId = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_ANNOUNCEMENT_ROOT_FOLDER_ID")
            ?? config["GoogleDrive:AnnouncementRootFolderId"]
            ?? "",
        ServiceAccountJson = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_SERVICE_ACCOUNT_JSON")
            ?? config["GoogleDrive:ServiceAccountJson"],
        ClientId = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_ID")
            ?? config["GoogleDrive:ClientId"],
        ClientSecret = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_CLIENT_SECRET")
            ?? config["GoogleDrive:ClientSecret"],
        RefreshToken = Environment.GetEnvironmentVariable("GOOGLE_DRIVE_REFRESH_TOKEN")
            ?? config["GoogleDrive:RefreshToken"]
    };
    return new GoogleDriveService(settings);
});

var app = builder.Build();

app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseAntiforgery();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.MapGet("/announcements/{id:int}/image", (int id, HttpContext context, AnnouncementService announcements) =>
{
    var image = announcements.GetImage(id, context.User.IsInRole("Admin"));
    if (image is null)
    {
        return Results.NotFound();
    }

    return Results.File(image.Data, image.ContentType);
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin,Teacher" });

// Images inside a homework prompt. Public, because students open the homework link without logging in; the token is unguessable.
app.MapGet("/homework/media/{token}", (string token, HttpContext context, HomeworkMediaService media) =>
{
    var file = media.Get(token);
    if (file is null)
    {
        return Results.NotFound();
    }

    context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    return Results.File(file.Data, file.ContentType);
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapPost("/account/login", async (HttpContext context, AuthService auth) =>
{
    var form = await context.Request.ReadFormAsync();
    var username = form["username"].ToString();
    var password = form["password"].ToString();

    var user = auth.Login(username.Trim(), password);
    if (user is null)
    {
        return Results.Redirect("/login?error=1");
    }

    var claims = new List<System.Security.Claims.Claim>
    {
        new(System.Security.Claims.ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(System.Security.Claims.ClaimTypes.Name, user.Username),
        new(System.Security.Claims.ClaimTypes.Role, user.Role)
    };

    if (user.TeacherId.HasValue)
    {
        claims.Add(new System.Security.Claims.Claim("TeacherId", user.TeacherId.Value.ToString()));
    }

    var identity = new System.Security.Claims.ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new System.Security.Claims.ClaimsPrincipal(identity),
        new Microsoft.AspNetCore.Authentication.AuthenticationProperties
        {
            IsPersistent = true,
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
        });

    var redirectUrl = "/notifications";
    return Results.LocalRedirect(redirectUrl);
}).RequireRateLimiting("login");

app.MapGet("/account/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.LocalRedirect("/login");
});

app.MapGet("/api/export/students", (ExcelExportService excel, StudentService students) =>
{
    var path = Path.Combine(Path.GetTempPath(), $"students_{Guid.NewGuid():N}.xlsx");
    excel.ExportStudentsToExcel(students.GetAll(), path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "DanhSachHocVien.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/payments/{month:int}/{year:int}/{classId:int}", (int month, int year, int classId, ExcelExportService excel, PaymentService payments) =>
{
    var list = payments.GetPaymentListWithDueByClassMonthYear(classId, month, year);
    var path = Path.Combine(Path.GetTempPath(), $"payments_{Guid.NewGuid():N}.xlsx");
    excel.ExportPaymentListToExcel(list, month, year, path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"HocPhi_{month:D2}_{year}.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/payments-by-class/{month:int}/{year:int}/{classId:int}", (int month, int year, int classId, ExcelExportService excel, PaymentService payments) =>
{
    var details = payments.GetTuitionDetailsByClass(classId, month, year);
    var path = Path.Combine(Path.GetTempPath(), $"payments_by_class_{Guid.NewGuid():N}.xlsx");
    excel.ExportTuitionByClassToExcel(details, month, year, path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"HocPhiTheoLop_{month:D2}_{year}.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/revenue-month/{year:int}", (int year, ExcelExportService excel, ReportService reports) =>
{
    var data = reports.GetRevenueByMonth(year);
    var path = Path.Combine(Path.GetTempPath(), $"revenue_month_{Guid.NewGuid():N}.xlsx");
    excel.ExportRevenueByMonthToExcel(year, data, path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BaoCaoDoanhthuThang_{year}.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/revenue-year", (ExcelExportService excel, ReportService reports) =>
{
    var data = reports.GetRevenueByYear();
    var path = Path.Combine(Path.GetTempPath(), $"revenue_year_{Guid.NewGuid():N}.xlsx");
    excel.ExportRevenueByYearToExcel(data, path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "BaoCaoDoanhthuNam.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/expense-month/{year:int}", (int year, ExcelExportService excel, ReportService reports) =>
{
    var monthly = reports.GetExpenseByMonth(year);
    var details = reports.GetTeacherExpenseDetail(year);
    var path = Path.Combine(Path.GetTempPath(), $"expense_{Guid.NewGuid():N}.xlsx");
    excel.ExportExpenseByMonthToExcel(year, monthly, details, path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BaoCaoChi_{year}.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/tuition-earned/{year:int}", (int year, ExcelExportService excel, ReportService reports) =>
{
    var monthly = reports.GetTuitionEarnedByMonth(year);
    var details = reports.GetClassTuitionDetail(year);
    var path = Path.Combine(Path.GetTempPath(), $"tuition_earned_{Guid.NewGuid():N}.xlsx");
    excel.ExportTuitionEarnedByMonthToExcel(year, monthly, details, path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BaoCaoThu_{year}.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/enrollment-month/{year:int}", (int year, ExcelExportService excel, ReportService reports) =>
{
    var data = reports.GetEnrollmentByMonth(year);
    var path = Path.Combine(Path.GetTempPath(), $"enrollment_{Guid.NewGuid():N}.xlsx");
    excel.ExportEnrollmentByMonthToExcel(year, data, path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BaoCaoHocVienLop_{year}.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/evaluations/{studentId:int}/{year:int}/{month:int}", (int studentId, int year, int month, ExcelExportService excel, EvaluationService evaluations, StudentService students) =>
{
    var student = students.GetAll().FirstOrDefault(s => s.Id == studentId);
    var name = student?.FullName ?? "HocVien";
    var data = evaluations.GetByStudentInMonth(studentId, year, month);
    var homework = evaluations.GetHomeworkScoresByStudentInMonth(studentId, year, month);
    var path = Path.Combine(Path.GetTempPath(), $"eval_{Guid.NewGuid():N}.xlsx");
    excel.ExportStudentEvaluationsByMonthToExcel(name, year, month, data, path, homework);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"DiemNhanXet_{name.Replace(" ", "")}_{month:D2}_{year}.xlsx");
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/center-activity", (string from, string to, ExcelExportService excel, AttendanceService attendance, TeacherTimesheetService timesheets) =>
{
    if (!DateTime.TryParse(from, out var fromDate) || !DateTime.TryParse(to, out var toDate))
    {
        return Results.BadRequest("Ngày không hợp lệ. Dùng định dạng yyyy-MM-dd.");
    }

    fromDate = fromDate.Date;
    toDate = toDate.Date;
    if (fromDate > toDate)
    {
        return Results.BadRequest("Từ ngày phải nhỏ hơn hoặc bằng đến ngày.");
    }

    var attendanceRows = attendance.GetAttendanceByDateRange(fromDate, toDate);
    var timesheetRows = timesheets.GetTimesheetsByDateRange(fromDate, toDate);
    var path = Path.Combine(Path.GetTempPath(), $"center_activity_{Guid.NewGuid():N}.xlsx");
    excel.ExportCenterActivityByDateRange(fromDate, toDate, attendanceRows, timesheetRows, path);
    var bytes = File.ReadAllBytes(path);
    File.Delete(path);

    var fileName = fromDate == toDate
        ? $"DiemDanh_ChamCong_{fromDate:yyyyMMdd}.xlsx"
        : $"DiemDanh_ChamCong_{fromDate:yyyyMMdd}_{toDate:yyyyMMdd}.xlsx";
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapGet("/api/export/teacher-payroll-attendance", (
    int teacherId,
    int year,
    int month,
    TeacherService teachers,
    TeacherTimesheetNotificationService payrollEmail) =>
{
    if (teacherId <= 0 || month is < 1 or > 12 || year < 2000)
    {
        return Results.BadRequest("Tham số không hợp lệ.");
    }

    var teacher = teachers.GetAll().FirstOrDefault(t => t.Id == teacherId);
    if (teacher is null)
    {
        return Results.NotFound("Không tìm thấy giáo viên.");
    }

    var attachment = payrollEmail.BuildPayrollAttachment(teacher, year, month);
    return Results.File(
        attachment.Bytes,
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        attachment.FileName);
}).RequireAuthorization(new AuthorizeAttribute { Roles = "Admin" }).RequireRateLimiting("export");

app.MapPost("/api/zalo/webhook", (
    HttpContext context,
    ZaloBotDirectory bots,
    ZaloChatService chats,
    ClassService classes,
    HomeworkService homework,
    GeminiHomeworkClient gemini,
    GoogleDriveService drive,
    ILoggerFactory loggerFactory) =>
    ZaloWebhookEndpoint.Handle(context, bots, "1", chats, classes, homework, gemini, drive, loggerFactory)).DisableAntiforgery();
app.MapPost("/api/zalo/webhook/{botKey}", (
    string botKey,
    HttpContext context,
    ZaloBotDirectory bots,
    ZaloChatService chats,
    ClassService classes,
    HomeworkService homework,
    GeminiHomeworkClient gemini,
    GoogleDriveService drive,
    ILoggerFactory loggerFactory) =>
    ZaloWebhookEndpoint.Handle(context, bots, botKey, chats, classes, homework, gemini, drive, loggerFactory)).DisableAntiforgery();

app.Lifetime.ApplicationStarted.Register(() =>
{
    _ = RegisterZaloWebhookAsync(app);
});
app.Run();

static async Task RegisterZaloWebhookAsync(WebApplication app)
{
    var url = Environment.GetEnvironmentVariable("ZALO_WEBHOOK_URL") ?? "";
    var secret = Environment.GetEnvironmentVariable("ZALO_WEBHOOK_SECRET") ?? "";
    if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(secret))
    {
        return;
    }

    if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
    {
        app.Logger.LogWarning("ZALO_WEBHOOK_URL phải là HTTPS công khai. Bỏ qua đăng ký webhook.");
        return;
    }

    using var scope = app.Services.CreateScope();
    var bots = scope.ServiceProvider.GetRequiredService<ZaloBotDirectory>();
    foreach (var (key, client) in bots.All)
    {
        try
        {
            await client.SetWebhookAsync(ZaloBotTokens.WebhookUrl(url, key), secret);
            app.Logger.LogInformation("Đã đăng ký Zalo webhook cho bot {BotKey}.", key);
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning(ex, "Không đăng ký được Zalo webhook cho bot {BotKey}.", key);
        }
    }
}
