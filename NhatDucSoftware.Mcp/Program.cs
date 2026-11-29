using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Services;

// MCP server (stdio) cho chấm công & điểm danh bổ sung.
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

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
return 0;
