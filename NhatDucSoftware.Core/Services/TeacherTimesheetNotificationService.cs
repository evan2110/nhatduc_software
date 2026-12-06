using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using NhatDucSoftware.Core.Data;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;

namespace NhatDucSoftware.Core.Services;

public class TeacherTimesheetNotificationService
{
    private const string CompanyEmail = "ctytnhhgiaoducnhatduc@gmail.com";
    private const string RecipientEmail = CompanyEmail;
    private const int SmtpTimeoutMs = 60_000;

    private const string CompanyName = "CÔNG TY TNHH PHÁT TRIỂN GIÁO DỤC NHẬT ĐỨC";
    private const string CompanyAddress = "Phú Hòa Nam, Trường Phú, Quảng Trị, Việt Nam";
    private const string CompanyTaxId = "3101139405";
    private const string CompanyPhone = "08887058685";
    private const string LeaderName = "Nguyễn Thị Duyến";
    private const string PreparedByName = "Đỗ Nhật Đức";

    private readonly AttendanceService _attendanceService;
    private readonly ClassService _classService;
    private readonly EvaluationService _evaluationService;
    private readonly ExcelExportService _excelExportService;
    private readonly TeacherTimesheetService _timesheetService;

    public TeacherTimesheetNotificationService(
        AttendanceService attendanceService,
        ClassService classService,
        EvaluationService evaluationService,
        ExcelExportService excelExportService,
        TeacherTimesheetService timesheetService)
    {
        _attendanceService = attendanceService;
        _classService = classService;
        _evaluationService = evaluationService;
        _excelExportService = excelExportService;
        _timesheetService = timesheetService;
    }

    /// <summary>
    /// Các ca có mặt trong tháng, tách Mầm non / Trung tâm theo cùng quy tắc với bảng chi tiết ngày công:
    /// ca là MN nếu chấm công ở Mầm non, hoặc giáo viên chỉ dạy mầm non.
    /// </summary>
    private List<TeacherPayrollShiftDetail> LoadPayrollShiftDetails(Teacher teacher, int year, int month)
    {
        var preschoolOnly = teacher is { IsPreschoolTeacher: true, IsCenterTeacher: false };
        return _timesheetService.GetTimesheetByMonth(teacher.Id, year, month)
            .Where(t => t.IsPresent)
            .OrderBy(t => t.WorkDate)
            .ThenBy(t => t.ShiftNumber)
            .Select(t => new TeacherPayrollShiftDetail
            {
                WorkDate = t.WorkDate.Date,
                ShiftNumber = t.ShiftNumber,
                IsPreschool = preschoolOnly || t.WorkPlace == TeacherTimesheet.WorkPlacePreschool,
                Note = string.IsNullOrWhiteSpace(t.Note) ? null : t.Note.Trim()
            })
            .ToList();
    }

    public bool TrySendTimesheetEmail(
        Teacher teacher,
        string username,
        IReadOnlyCollection<TeacherTimesheetEmailEntry> entries,
        out string errorMessage)
    {
        errorMessage = string.Empty;

        if (entries.Count == 0)
        {
            return true;
        }

        if (!TryReadEmailConfig(out var config, out errorMessage))
        {
            return false;
        }

        try
        {
            var message = BuildTimesheetMessage(teacher, username, entries, config);
            SendMessageAsync(message, config).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = $"Gửi email chấm công thất bại: {ex.Message}";
            return false;
        }
    }

    public bool TrySendPayrollEmail(
        Teacher teacher,
        TeacherPayrollEmailData payroll,
        out string errorMessage)
    {
        var result = TrySendPayrollEmailAsync(teacher, payroll).GetAwaiter().GetResult();
        errorMessage = result.ErrorMessage;
        return result.Success;
    }

    public async Task<(bool Success, string ErrorMessage)> TrySendPayrollEmailAsync(
        Teacher teacher,
        TeacherPayrollEmailData payroll,
        string? sentByUsername = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(teacher.Email))
        {
            return (false, $"Giáo viên {teacher.FullName} chưa có email.");
        }

        if (!TryReadSmtpConfig(out var config, out var errorMessage))
        {
            return (false, errorMessage);
        }

        try
        {
            var attachment = BuildPayrollAttachment(teacher, payroll.Year, payroll.Month);
            var htmlBody = BuildPayrollEmailHtml(
                teacher, payroll, LoadPayrollShiftDetails(teacher, payroll.Year, payroll.Month));
            var message = BuildPayrollMessage(teacher, payroll, config, htmlBody, attachment.FileName, attachment.Bytes);
            var gmailMessageId = await SendMessageAsync(message, config, cancellationToken);
            TryLogPayrollEmail(new TeacherPayrollEmailLog
            {
                TeacherId = teacher.Id,
                Year = payroll.Year,
                Month = payroll.Month,
                FromEmail = config.FromEmail,
                ToEmail = teacher.Email!.Trim(),
                Subject = message.Subject ?? string.Empty,
                HtmlBody = htmlBody,
                AttachmentFileName = attachment.Bytes.Length > 0 ? attachment.FileName : null,
                MessageId = message.MessageId,
                GmailMessageId = gmailMessageId,
                TotalShifts = payroll.TotalShifts,
                TotalPay = payroll.TotalPay,
                SentByUsername = sentByUsername,
                SentAt = DateTime.UtcNow
            });
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, $"Gửi phiếu lương thất bại: {ex.Message}");
        }
    }

    /// <summary>
    /// Lần gửi phiếu lương gần nhất của từng giáo viên trong tháng (key = TeacherId).
    /// </summary>
    public Dictionary<int, TeacherPayrollEmailLog> GetLatestPayrollEmailLogs(int year, int month)
    {
        var result = new Dictionary<int, TeacherPayrollEmailLog>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = $@"
SELECT DISTINCT ON (TeacherId) {PayrollEmailLogColumns}
FROM TeacherPayrollEmailLogs
WHERE Year = @year AND Month = @month
ORDER BY TeacherId, SentAt DESC, Id DESC;";
        command.Parameters.AddWithValue("@year", year);
        command.Parameters.AddWithValue("@month", month);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var log = ReadPayrollEmailLog(reader);
            result[log.TeacherId] = log;
        }

        return result;
    }

    /// <summary>
    /// Toàn bộ lịch sử gửi phiếu lương của giáo viên trong tháng, mới nhất trước.
    /// </summary>
    public List<TeacherPayrollEmailLog> GetPayrollEmailLogHistory(int teacherId, int year, int month)
    {
        var result = new List<TeacherPayrollEmailLog>();
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = $@"
SELECT {PayrollEmailLogColumns}
FROM TeacherPayrollEmailLogs
WHERE TeacherId = @teacherId AND Year = @year AND Month = @month
ORDER BY SentAt DESC, Id DESC;";
        command.Parameters.AddWithValue("@teacherId", teacherId);
        command.Parameters.AddWithValue("@year", year);
        command.Parameters.AddWithValue("@month", month);

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(ReadPayrollEmailLog(reader));
        }

        return result;
    }

    private const string PayrollEmailLogColumns =
        "Id, TeacherId, Year, Month, FromEmail, ToEmail, Subject, HtmlBody, AttachmentFileName, MessageId, GmailMessageId, TotalShifts, TotalPay, SentByUsername, SentAt";

    private static TeacherPayrollEmailLog ReadPayrollEmailLog(System.Data.Common.DbDataReader reader) =>
        new()
        {
            Id = reader.GetInt64(0),
            TeacherId = Convert.ToInt32(reader.GetValue(1)),
            Year = reader.GetInt32(2),
            Month = reader.GetInt32(3),
            FromEmail = reader.IsDBNull(4) ? null : reader.GetString(4),
            ToEmail = reader.GetString(5),
            Subject = reader.GetString(6),
            HtmlBody = reader.GetString(7),
            AttachmentFileName = reader.IsDBNull(8) ? null : reader.GetString(8),
            MessageId = reader.IsDBNull(9) ? null : reader.GetString(9),
            GmailMessageId = reader.IsDBNull(10) ? null : reader.GetString(10),
            TotalShifts = reader.GetInt32(11),
            TotalPay = Convert.ToDecimal(reader.GetValue(12)),
            SentByUsername = reader.IsDBNull(13) ? null : reader.GetString(13),
            SentAt = DateTime.Parse(reader.GetString(14), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal)
        };

    /// <summary>
    /// Lưu lịch sử gửi; lỗi ghi log không được làm hỏng kết quả gửi mail (mail đã đi rồi).
    /// </summary>
    private static void TryLogPayrollEmail(TeacherPayrollEmailLog log)
    {
        try
        {
            using var connection = DbContext.CreateConnection();
            connection.Open();

            using var command = connection.CreateCommand();
            command.CommandText = @"
INSERT INTO TeacherPayrollEmailLogs
    (TeacherId, Year, Month, FromEmail, ToEmail, Subject, HtmlBody, AttachmentFileName, MessageId, GmailMessageId, TotalShifts, TotalPay, SentByUsername, SentAt)
VALUES
    (@teacherId, @year, @month, @fromEmail, @toEmail, @subject, @htmlBody, @attachmentFileName, @messageId, @gmailMessageId, @totalShifts, @totalPay, @sentByUsername, @sentAt);";
            command.Parameters.AddWithValue("@teacherId", log.TeacherId);
            command.Parameters.AddWithValue("@year", log.Year);
            command.Parameters.AddWithValue("@month", log.Month);
            command.Parameters.AddWithValue("@fromEmail", (object?)log.FromEmail ?? DBNull.Value);
            command.Parameters.AddWithValue("@toEmail", log.ToEmail);
            command.Parameters.AddWithValue("@subject", log.Subject);
            command.Parameters.AddWithValue("@htmlBody", log.HtmlBody);
            command.Parameters.AddWithValue("@attachmentFileName", (object?)log.AttachmentFileName ?? DBNull.Value);
            command.Parameters.AddWithValue("@messageId", (object?)log.MessageId ?? DBNull.Value);
            command.Parameters.AddWithValue("@gmailMessageId", (object?)log.GmailMessageId ?? DBNull.Value);
            command.Parameters.AddWithValue("@totalShifts", log.TotalShifts);
            command.Parameters.AddWithValue("@totalPay", log.TotalPay);
            command.Parameters.AddWithValue("@sentByUsername", (object?)log.SentByUsername ?? DBNull.Value);
            command.Parameters.AddWithValue("@sentAt", log.SentAt.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
            command.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[PayrollEmailLog] Không lưu được lịch sử gửi mail: {ex.Message}");
        }
    }

    public TeacherPayrollEmailPreview BuildPayrollEmailPreview(Teacher teacher, TeacherPayrollEmailData payroll)
    {
        if (string.IsNullOrWhiteSpace(teacher.Email))
        {
            throw new InvalidOperationException($"Giáo viên {teacher.FullName} chưa có email.");
        }

        var attachment = BuildPayrollAttachment(teacher, payroll.Year, payroll.Month);

        return new TeacherPayrollEmailPreview
        {
            ToEmail = teacher.Email.Trim(),
            Subject = $"PHIẾU LƯƠNG Tháng {payroll.Month:D2}/{payroll.Year} - {teacher.FullName}",
            HtmlBody = BuildPayrollEmailHtml(
                teacher, payroll, LoadPayrollShiftDetails(teacher, payroll.Year, payroll.Month)),
            AttachmentFileName = attachment.FileName,
            AttachmentBytes = attachment.Bytes,
            AttendanceSheets = attachment.Sheets
        };
    }

    public TeacherPayrollAttachmentData BuildPayrollAttachment(Teacher teacher, int year, int month)
    {
        var classes = _classService.GetClassesByTeacherForMonth(teacher.Id, year, month);
        var attendanceRows = _attendanceService.GetTeacherClassAttendanceForMonth(teacher.Id, year, month);
        var evaluationsByClass = classes.ToDictionary(
            classInfo => classInfo.Id,
            classInfo => (IReadOnlyList<ClassStudentEvaluationRow>)_evaluationService
                .GetByClassInMonth(classInfo.Id, year, month)
                .Select(row =>
                {
                    row.ClassId = classInfo.Id;
                    row.ClassName = classInfo.ClassName;
                    return row;
                })
                .ToList());

        var bytes = _excelExportService.BuildTeacherClassAttendanceWorkbook(
            year, month, classes, attendanceRows, evaluationsByClass);
        var fileName = BuildPayrollAttachmentFileName(teacher.FullName, month, year);
        var sheets = classes
            .Select(classInfo => new TeacherPayrollAttendanceSheetPreview
            {
                ClassName = classInfo.ClassName,
                Rows = attendanceRows
                    .Where(row => row.ClassId == classInfo.Id)
                    .ToList(),
                Evaluations = evaluationsByClass.TryGetValue(classInfo.Id, out var evaluations)
                    ? evaluations.ToList()
                    : new List<ClassStudentEvaluationRow>()
            })
            .ToList();

        return new TeacherPayrollAttachmentData
        {
            FileName = fileName,
            Bytes = bytes,
            Sheets = sheets
        };
    }

    private static string BuildPayrollAttachmentFileName(string teacherName, int month, int year)
    {
        var safeName = string.Concat(teacherName
            .Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
            .Replace(' ', '_')
            .Replace('\\', '_')
            .Replace('/', '_');

        return $"Diem_danh_{safeName}_{month:D2}_{year}.xlsx";
    }

    private static MimeMessage BuildTimesheetMessage(
        Teacher teacher,
        string username,
        IReadOnlyCollection<TeacherTimesheetEmailEntry> entries,
        EmailConfig config)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(config.FromEmail, config.FromEmail));
        message.To.Add(MailboxAddress.Parse(RecipientEmail));
        message.Subject = $"[Cham cong giao vien] {teacher.FullName} - {VietnamDate.Now:dd/MM/yyyy HH:mm}";
        message.Body = new TextPart("plain")
        {
            Text = BuildEmailBody(teacher, username, entries),
            ContentTransferEncoding = ContentEncoding.EightBit
        };
        return message;
    }

    private static MimeMessage BuildPayrollMessage(
        Teacher teacher,
        TeacherPayrollEmailData payroll,
        EmailConfig config,
        string htmlBody,
        string attachmentFileName,
        byte[] attachmentBytes)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(CompanyName, config.FromEmail));
        message.To.Add(MailboxAddress.Parse(teacher.Email!.Trim()));
        message.Subject = $"PHIẾU LƯƠNG Tháng {payroll.Month:D2}/{payroll.Year} - {teacher.FullName}";

        var builder = new BodyBuilder
        {
            HtmlBody = htmlBody
        };

        if (attachmentBytes.Length > 0)
        {
            builder.Attachments.Add(
                attachmentFileName,
                attachmentBytes,
                ContentType.Parse("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
        }

        message.Body = builder.ToMessageBody();
        return message;
    }

    /// <summary>Gửi mail; trả về Gmail message id khi gửi qua Gmail API, null khi gửi qua SMTP.</summary>
    private static async Task<string?> SendMessageAsync(
        MimeMessage message,
        EmailConfig config,
        CancellationToken cancellationToken = default)
    {
        if (GmailApiEmailSender.ShouldPreferGmailApi() && GmailApiEmailSender.TryReadConfig(out var gmailConfig))
        {
            return await GmailApiEmailSender.SendAsync(message, gmailConfig, cancellationToken);
        }

        if (!config.HasSmtp)
        {
            if (GmailApiEmailSender.TryReadConfig(out gmailConfig))
            {
                return await GmailApiEmailSender.SendAsync(message, gmailConfig, cancellationToken);
            }

            throw new InvalidOperationException(BuildMissingEmailConfigMessage());
        }

        try
        {
            var sent = await TrySendMimeMessageAsync(message, config, cancellationToken);
            if (!sent)
            {
                throw new InvalidOperationException("Không thể kết nối SMTP.");
            }

            return null;
        }
        catch (Exception ex) when (GmailApiEmailSender.IsSmtpBlockedError(ex) && GmailApiEmailSender.TryReadConfig(out gmailConfig))
        {
            return await GmailApiEmailSender.SendAsync(message, gmailConfig, cancellationToken);
        }
    }

    private static bool TrySendMimeMessage(MimeMessage message, EmailConfig config, out string errorMessage)
    {
        try
        {
            SendMessageAsync(message, config).GetAwaiter().GetResult();
            errorMessage = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }

    private static async Task<bool> TrySendMimeMessageAsync(
        MimeMessage message,
        EmailConfig config,
        CancellationToken cancellationToken = default)
    {
        Exception? lastException = null;

        foreach (var profile in GetSmtpConnectionProfiles(config))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                using var client = new SmtpClient { Timeout = SmtpTimeoutMs };
                await client.ConnectAsync(profile.Host, profile.Port, profile.SecureSocketOptions, cancellationToken);
                await client.AuthenticateAsync(config.Username, config.NormalizedPassword, cancellationToken);
                await client.SendAsync(message, cancellationToken);
                await client.DisconnectAsync(true, cancellationToken);
                return true;
            }
            catch (Exception ex) when (IsRetryableSmtpError(ex))
            {
                lastException = ex;
            }
        }

        if (lastException is not null)
        {
            throw lastException;
        }

        return false;
    }

    private static IEnumerable<SmtpConnectionProfile> GetSmtpConnectionProfiles(EmailConfig config)
    {
        var profiles = new List<SmtpConnectionProfile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string host, int port, SecureSocketOptions secureSocketOptions)
        {
            var key = $"{host}:{port}:{secureSocketOptions}";
            if (seen.Add(key))
            {
                profiles.Add(new SmtpConnectionProfile(host, port, secureSocketOptions));
            }
        }

        Add(config.Host, config.Port, GetSecureSocketOptions(config.Port, config.EnableSsl));

        if (config.Port != 587)
        {
            Add(config.Host, 587, SecureSocketOptions.StartTls);
        }

        if (config.Port != 465)
        {
            Add(config.Host, 465, SecureSocketOptions.SslOnConnect);
        }

        return profiles;
    }

    private static SecureSocketOptions GetSecureSocketOptions(int port, bool enableSsl)
    {
        if (!enableSsl)
        {
            return SecureSocketOptions.None;
        }

        return port switch
        {
            465 => SecureSocketOptions.SslOnConnect,
            587 => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.Auto
        };
    }

    private static bool IsRetryableSmtpError(Exception ex) =>
        ex is TimeoutException
        || ex is SmtpCommandException
        || ex is SmtpProtocolException
        || ex is IOException
        || ex is SocketException
        || (ex.InnerException is not null && IsRetryableSmtpError(ex.InnerException));

    private static string BuildEmailBody(Teacher teacher, string username, IReadOnlyCollection<TeacherTimesheetEmailEntry> entries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Thong tin cham cong giao vien");
        sb.AppendLine($"Giao vien: {teacher.FullName} (ID: {teacher.Id})");
        sb.AppendLine($"Tai khoan: {username}");
        sb.AppendLine($"Thoi gian gui: {VietnamDate.Now:dd/MM/yyyy HH:mm:ss}");
        sb.AppendLine();
        sb.AppendLine("Chi tiet cham cong:");

        foreach (var entry in entries.OrderBy(e => e.WorkDate).ThenBy(e => e.ShiftNumber))
        {
            var status = entry.IsPresent ? "Co mat" : "Vang";
            var shiftText = TeacherTimesheet.GetShiftDescription(entry.ShiftNumber);
            var note = string.IsNullOrWhiteSpace(entry.Note) ? string.Empty : $" | Ghi chu: {entry.Note}";
            sb.AppendLine($"- {entry.WorkDate:dd/MM/yyyy} | {shiftText} | {status}{note}");
        }

        return sb.ToString();
    }

    private static string BuildPayrollEmailHtml(
        Teacher teacher,
        TeacherPayrollEmailData payroll,
        IReadOnlyList<TeacherPayrollShiftDetail> shifts)
    {
        var totalShifts = payroll.TotalShifts.ToString(CultureInfo.InvariantCulture);
        var totalPay = payroll.TotalPay.ToString("N0", new NumberFormatInfo { NumberGroupSeparator = " " });
        var monthYear = $"Tháng {payroll.Month:D2} năm {payroll.Year}";
        var adjustmentNotesHtml = BuildAdjustmentNotesHtml(payroll.AdjustmentNotes);
        var preschoolShifts = shifts.Where(s => s.IsPreschool).ToList();
        var centerShifts = shifts.Where(s => !s.IsPreschool).ToList();
        var shiftSummaryHtml = shifts.Count == 0
            ? string.Empty
            : $"Mầm non: {preschoolShifts.Count} ca<br />Trung tâm: {centerShifts.Count} ca";
        var shiftDetailsHtml = BuildShiftDetailsHtml(preschoolShifts, centerShifts);

        return $"""
<!DOCTYPE html>
<html lang="vi">
<head>
<meta charset="utf-8" />
<title>PHIẾU LƯƠNG</title>
</head>
<body style="font-family: 'Times New Roman', Times, serif; color: #111; margin: 24px;">
  <div style="text-align: center; margin-bottom: 16px;">
    <div style="font-weight: bold; font-size: 16px;">{CompanyName}</div>
    <div style="font-size: 13px;">{CompanyAddress}</div>
    <div style="font-size: 13px;">Mã số thuế: {CompanyTaxId}</div>
    <div style="font-size: 13px;">Số điện thoại: {CompanyPhone}</div>
  </div>

  <div style="text-align: center; margin: 24px 0;">
    <div style="font-weight: bold; font-size: 18px;">PHIẾU LƯƠNG</div>
    <div style="font-size: 14px; margin-top: 8px;">{monthYear}</div>
    <div style="font-size: 13px; margin-top: 4px;">Đơn vị tính: VNĐ</div>
  </div>

  <div style="margin-bottom: 16px; font-size: 14px;">
    <strong>Họ và tên:</strong> {WebEncode(teacher.FullName)}
  </div>

  <table style="width: 100%; border-collapse: collapse; font-size: 14px;">
    <thead>
      <tr>
        <th style="border: 1px solid #333; padding: 8px; width: 48px;">STT</th>
        <th style="border: 1px solid #333; padding: 8px;">NỘI DUNG</th>
        <th style="border: 1px solid #333; padding: 8px; width: 140px;">SỐ TIỀN</th>
        <th style="border: 1px solid #333; padding: 8px; width: 220px;">GHI CHÚ</th>
      </tr>
    </thead>
    <tbody>
      <tr>
        <td style="border: 1px solid #333; padding: 8px; text-align: center;">1</td>
        <td style="border: 1px solid #333; padding: 8px;">Số ca thực tế</td>
        <td style="border: 1px solid #333; padding: 8px; text-align: right; color: #c00000; font-weight: bold;">{totalShifts}</td>
        <td style="border: 1px solid #333; padding: 8px;">{shiftSummaryHtml}</td>
      </tr>
      <tr>
        <td style="border: 1px solid #333; padding: 8px; text-align: center;">2</td>
        <td style="border: 1px solid #333; padding: 8px;">Tổng lương</td>
        <td style="border: 1px solid #333; padding: 8px; text-align: right; font-weight: bold;">{totalPay}</td>
        <td style="border: 1px solid #333; padding: 8px;">{adjustmentNotesHtml}</td>
      </tr>
    </tbody>
  </table>
{shiftDetailsHtml}
  <table style="width: 100%; margin-top: 48px; font-size: 13px; text-align: center;">
    <tr>
      <td style="width: 33%; vertical-align: top;">
        <div style="font-weight: bold;">Giám đốc</div>
        <div style="margin-top: 64px;">{LeaderName}</div>
      </td>
      <td style="width: 33%; vertical-align: top;">
        <div style="font-weight: bold;"></div>
        <div style="margin-top: 64px;"></div>
      </td>
      <td style="width: 33%; vertical-align: top;">
        <div style="font-weight: bold;">Người nhận</div>
        <div style="margin-top: 64px;">{WebEncode(teacher.FullName)}</div>
      </td>
    </tr>
  </table>
</body>
</html>
""";
    }

    private static string WebEncode(string value) =>
        WebUtility.HtmlEncode(value);

    private const string DetailCellStyle = "border: 1px solid #333; padding: 6px;";
    private const string DetailCellCenterStyle = DetailCellStyle + " text-align: center;";

    /// <summary>
    /// Bảng chi tiết ca dạy: Mầm non gom theo ngày (ngày, số ca, ghi chú);
    /// Trung tâm liệt kê từng ca (ngày, ca, ghi chú).
    /// </summary>
    private static string BuildShiftDetailsHtml(
        IReadOnlyList<TeacherPayrollShiftDetail> preschoolShifts,
        IReadOnlyList<TeacherPayrollShiftDetail> centerShifts)
    {
        if (preschoolShifts.Count == 0 && centerShifts.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine("""
  <div style="margin-top: 32px; font-weight: bold; font-size: 15px;">CHI TIẾT CA DẠY</div>
""");

        if (preschoolShifts.Count > 0)
        {
            sb.AppendLine($"""
  <div style="margin-top: 12px; font-weight: bold; font-size: 14px;">1. Mầm non (MN): {preschoolShifts.Count} ca</div>
  <table style="width: 100%; border-collapse: collapse; font-size: 13px; margin-top: 6px;">
    <thead>
      <tr>
        <th style="{DetailCellStyle} width: 48px;">STT</th>
        <th style="{DetailCellStyle} width: 140px;">NGÀY</th>
        <th style="{DetailCellStyle} width: 70px;">SỐ CA</th>
        <th style="{DetailCellStyle}">GHI CHÚ</th>
      </tr>
    </thead>
    <tbody>
""");
            var index = 1;
            foreach (var day in preschoolShifts.GroupBy(s => s.WorkDate).OrderBy(g => g.Key))
            {
                var notes = string.Join("<br />", day
                    .Select(s => s.Note)
                    .Where(n => n is not null)
                    .Distinct()
                    .Select(n => WebEncode(n!)));
                sb.AppendLine($"""
      <tr>
        <td style="{DetailCellCenterStyle}">{index++}</td>
        <td style="{DetailCellCenterStyle}">{FormatWorkDate(day.Key)}</td>
        <td style="{DetailCellCenterStyle}">{day.Count()}</td>
        <td style="{DetailCellStyle}">{notes}</td>
      </tr>
""");
            }

            sb.AppendLine("""
    </tbody>
  </table>
""");
        }

        if (centerShifts.Count > 0)
        {
            var sectionNumber = preschoolShifts.Count > 0 ? 2 : 1;
            sb.AppendLine($"""
  <div style="margin-top: 16px; font-weight: bold; font-size: 14px;">{sectionNumber}. Trung tâm (TT): {centerShifts.Count} ca</div>
  <table style="width: 100%; border-collapse: collapse; font-size: 13px; margin-top: 6px;">
    <thead>
      <tr>
        <th style="{DetailCellStyle} width: 48px;">STT</th>
        <th style="{DetailCellStyle} width: 140px;">NGÀY</th>
        <th style="{DetailCellStyle} width: 170px;">CA</th>
        <th style="{DetailCellStyle}">GHI CHÚ</th>
      </tr>
    </thead>
    <tbody>
""");
            var index = 1;
            foreach (var shift in centerShifts)
            {
                sb.AppendLine($"""
      <tr>
        <td style="{DetailCellCenterStyle}">{index++}</td>
        <td style="{DetailCellCenterStyle}">{FormatWorkDate(shift.WorkDate)}</td>
        <td style="{DetailCellCenterStyle}">{WebEncode(TeacherTimesheet.GetShiftDescription(shift.ShiftNumber))}</td>
        <td style="{DetailCellStyle}">{(shift.Note is null ? string.Empty : WebEncode(shift.Note))}</td>
      </tr>
""");
            }

            sb.AppendLine("""
    </tbody>
  </table>
""");
        }

        return sb.ToString();
    }

    private static string FormatWorkDate(DateTime date)
    {
        var weekday = date.DayOfWeek switch
        {
            DayOfWeek.Monday => "T2",
            DayOfWeek.Tuesday => "T3",
            DayOfWeek.Wednesday => "T4",
            DayOfWeek.Thursday => "T5",
            DayOfWeek.Friday => "T6",
            DayOfWeek.Saturday => "T7",
            _ => "CN"
        };
        return $"{weekday}, {date:dd/MM/yyyy}";
    }

    private static string BuildAdjustmentNotesHtml(IReadOnlyList<string> notes)
    {
        if (notes.Count == 0)
        {
            return string.Empty;
        }

        return string.Join("<br />", notes.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => WebEncode(n.Trim())));
    }

    private static bool TryReadEmailConfig(out EmailConfig config, out string errorMessage)
    {
        config = new EmailConfig();
        errorMessage = string.Empty;

        config.Host = Read("NHATDUC_SMTP_HOST");
        config.Username = Read("NHATDUC_SMTP_USERNAME");
        config.Password = Read("NHATDUC_SMTP_PASSWORD");
        config.FromEmail = Read("NHATDUC_SMTP_FROM");

        if (string.IsNullOrWhiteSpace(config.Host))
        {
            config.Host = "smtp.gmail.com";
        }

        var portRaw = Read("NHATDUC_SMTP_PORT");
        if (string.IsNullOrWhiteSpace(portRaw))
        {
            config.Port = 587;
        }
        else if (!int.TryParse(portRaw, out var port))
        {
            errorMessage = "Giá trị NHATDUC_SMTP_PORT không hợp lệ. Vui lòng nhập số (ví dụ 587).";
            return false;
        }
        else
        {
            config.Port = port;
        }

        var enableSslRaw = Read("NHATDUC_SMTP_ENABLE_SSL");
        config.EnableSsl = string.IsNullOrWhiteSpace(enableSslRaw) || !enableSslRaw.Equals("false", StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(config.FromEmail))
        {
            config.FromEmail = CompanyEmail;
        }

        if (string.IsNullOrWhiteSpace(config.Username))
        {
            config.Username = CompanyEmail;
        }

        config.NormalizedPassword = config.Password.Replace(" ", string.Empty, StringComparison.Ordinal);
        config.HasSmtp = !string.IsNullOrWhiteSpace(config.Password);

        if (GmailApiEmailSender.ShouldPreferGmailApi() && GmailApiEmailSender.TryReadConfig(out _))
        {
            return true;
        }

        if (GmailApiEmailSender.TryReadConfig(out _))
        {
            return true;
        }

        if (!config.HasSmtp)
        {
            errorMessage = BuildMissingEmailConfigMessage();
            return false;
        }

        return true;
    }

    private static string BuildMissingEmailConfigMessage()
    {
        if (GmailApiEmailSender.IsRenderEnvironment())
        {
            return "Render chặn SMTP. Hãy cấu hình Gmail API: bật Gmail API trên Google Cloud, "
                   + "chạy scripts/generate-gmail-token.py và đặt NHATDUC_GMAIL_REFRESH_TOKEN trên Render.";
        }

        return "Thiếu cấu hình gửi mail. Thiết lập NHATDUC_SMTP_PASSWORD hoặc Google OAuth "
               + "(GOOGLE_DRIVE_CLIENT_ID, GOOGLE_DRIVE_CLIENT_SECRET, GOOGLE_DRIVE_REFRESH_TOKEN).";
    }

    private static bool TryReadSmtpConfig(out EmailConfig config, out string errorMessage) =>
        TryReadEmailConfig(out config, out errorMessage);

    private static string Read(string key) => Environment.GetEnvironmentVariable(key)?.Trim() ?? string.Empty;

    private sealed class EmailConfig
    {
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string NormalizedPassword { get; set; } = string.Empty;
        public string FromEmail { get; set; } = string.Empty;
        public bool EnableSsl { get; set; } = true;
        public bool HasSmtp { get; set; }
    }

    private sealed record SmtpConnectionProfile(string Host, int Port, SecureSocketOptions SecureSocketOptions);
}

public sealed class TeacherTimesheetEmailEntry
{
    public DateTime WorkDate { get; set; }
    public int ShiftNumber { get; set; }
    public bool IsPresent { get; set; }
    public string? Note { get; set; }
}

public sealed class TeacherPayrollEmailData
{
    public int Year { get; set; }
    public int Month { get; set; }
    public int TotalShifts { get; set; }
    public decimal TotalPay { get; set; }
    public List<string> AdjustmentNotes { get; set; } = new();
}

public sealed class TeacherPayrollShiftDetail
{
    public DateTime WorkDate { get; set; }
    public int ShiftNumber { get; set; }
    public bool IsPreschool { get; set; }
    public string? Note { get; set; }
}

public sealed class TeacherPayrollEmailLog
{
    public long Id { get; set; }
    public int TeacherId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public string? FromEmail { get; set; }
    public string ToEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string HtmlBody { get; set; } = string.Empty;
    public string? AttachmentFileName { get; set; }
    /// <summary>Header Message-ID (RFC 822) — dùng để tìm mail trong Gmail.</summary>
    public string? MessageId { get; set; }
    /// <summary>Id nội bộ Gmail, chỉ có khi gửi qua Gmail API.</summary>
    public string? GmailMessageId { get; set; }
    public int TotalShifts { get; set; }
    public decimal TotalPay { get; set; }
    public string? SentByUsername { get; set; }
    /// <summary>Thời điểm gửi (UTC).</summary>
    public DateTime SentAt { get; set; }

    /// <summary>
    /// Link mở đúng mail trong hộp thư "Đã gửi" của tài khoản gửi.
    /// Gửi qua Gmail API → mở thẳng theo id; gửi qua SMTP → tìm theo Message-ID.
    /// </summary>
    public string GmailUrl
    {
        get
        {
            var baseUrl = string.IsNullOrWhiteSpace(FromEmail)
                ? "https://mail.google.com/mail/u/0/"
                : $"https://mail.google.com/mail/?authuser={Uri.EscapeDataString(FromEmail.Trim())}";
            if (!string.IsNullOrWhiteSpace(GmailMessageId))
            {
                return $"{baseUrl}#sent/{Uri.EscapeDataString(GmailMessageId)}";
            }

            if (!string.IsNullOrWhiteSpace(MessageId))
            {
                return $"{baseUrl}#search/{Uri.EscapeDataString("rfc822msgid:" + MessageId.Trim('<', '>'))}";
            }

            return $"{baseUrl}#search/{Uri.EscapeDataString($"to:{ToEmail} subject:\"{Subject}\"")}";
        }
    }
}

public sealed class TeacherPayrollEmailPreview
{
    public string ToEmail { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string HtmlBody { get; set; } = string.Empty;
    public string AttachmentFileName { get; set; } = string.Empty;
    public byte[] AttachmentBytes { get; set; } = Array.Empty<byte>();
    public List<TeacherPayrollAttendanceSheetPreview> AttendanceSheets { get; set; } = new();
}

public sealed class TeacherPayrollAttachmentData
{
    public string FileName { get; set; } = string.Empty;
    public byte[] Bytes { get; set; } = Array.Empty<byte>();
    public List<TeacherPayrollAttendanceSheetPreview> Sheets { get; set; } = new();
}

public sealed class TeacherPayrollAttendanceSheetPreview
{
    public string ClassName { get; set; } = string.Empty;
    public List<CenterAttendanceExportRow> Rows { get; set; } = new();
    public List<ClassStudentEvaluationRow> Evaluations { get; set; } = new();
}
