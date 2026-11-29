using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Services;
using NhatDucSoftware.Mcp;

// MCP server (stdio): chấm công & điểm danh bổ sung, tạo học viên/giáo viên, học phí, lương, báo cáo.
// stdout dành riêng cho giao thức MCP: mọi log phải ra stderr.
var builder = Host.CreateApplicationBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

var connectionString = Environment.GetEnvironmentVariable("NHATDUC_DB_CONNECTION");
var dbPassword = Environment.GetEnvironmentVariable("SUPABASE_DB_PASSWORD");
if (string.IsNullOrWhiteSpace(connectionString) && string.IsNullOrWhiteSpace(dbPassword))
{
    Console.Error.WriteLine("Thiếu cấu hình database: đặt NHATDUC_DB_CONNECTION hoặc SUPABASE_DB_PASSWORD.");
    return 1;
}

DbContext.Configure(
    string.IsNullOrWhiteSpace(connectionString) ? null : connectionString,
    string.IsNullOrWhiteSpace(dbPassword) ? null : dbPassword);

builder.Services.AddSingleton(_ => new MakeupEntryService());
builder.Services.AddSingleton<AttendanceService>();
builder.Services.AddSingleton<ClassService>();
builder.Services.AddSingleton<TeacherService>();
builder.Services.AddSingleton<ClassScheduleService>();
builder.Services.AddSingleton<StudentService>();
builder.Services.AddSingleton(_ => new PaymentService());
builder.Services.AddSingleton(_ => new TeacherTimesheetService());
// ReportService giữ cache theo năm: tạo mới mỗi lần gọi để số liệu luôn mới.
builder.Services.AddTransient(_ => new ReportService());
builder.Services.AddSingleton<McpActor>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    // Giữ nguyên tiếng Việt trong JSON trả về thay vì \uXXXX (gọn hơn cho model).
    .WithToolsFromAssembly(serializerOptions: new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    });

await builder.Build().RunAsync();
return 0;
