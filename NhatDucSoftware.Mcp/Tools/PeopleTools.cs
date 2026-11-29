using System.ComponentModel;
using ModelContextProtocol.Server;
using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Models;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Mcp.Tools;

[McpServerToolType]
public sealed class PeopleTools(
    StudentService students,
    TeacherService teachers,
    ClassService classes,
    MakeupEntryService entries)
{
    [McpServerTool(Name = "create_student", Destructive = false, Idempotent = false)]
    [Description("Tạo học viên mới (giống nút Thêm ở trang Học viên). Mật khẩu xem phiếu được tạo tự động. "
        + "Có thể xếp luôn vào một lớp. Trùng họ tên với học viên đã có sẽ báo lỗi. Nên gọi dryRun=true trước để xem trước.")]
    public object CreateStudent(
        [Description("Họ và tên đầy đủ.")] string fullName,
        [Description("Số điện thoại (phụ huynh).")] string? phone = null,
        [Description("Năm sinh, ví dụ 2015.")] int? birthYear = null,
        [Description("Địa chỉ.")] string? address = null,
        [Description("Email.")] string? email = null,
        [Description("Số dư ban đầu (VNĐ, không âm). Mặc định 0.")] decimal balance = 0,
        [Description("Id lớp để xếp học viên vào (lấy từ list_classes). Bỏ trống = chưa xếp lớp.")] int? classId = null,
        [Description("Ngày vào lớp (khi có classId). Bỏ trống = hôm nay. Nhận yyyy-MM-dd, dd/MM/yyyy, 'hôm nay', 'hôm qua'.")] string? joinedDate = null,
        [Description("true = chỉ xem trước, không lưu.")] bool dryRun = false) => ToolRunner.Run<object>(() =>
    {
        var name = (fullName ?? "").Trim();
        if (name.Length == 0)
        {
            throw new InvalidOperationException("Họ tên không được để trống.");
        }

        if (balance < 0)
        {
            throw new InvalidOperationException("Số dư phải là số không âm.");
        }

        if (birthYear is int by && (by < 1900 || by > VietnamDate.Today.Year))
        {
            throw new InvalidOperationException($"Năm sinh {by} không hợp lệ.");
        }

        if (students.GetAll().Any(s => string.Equals(s.FullName.Trim(), name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"Học viên với họ tên '{name}' đã tồn tại. Không thể thêm trùng tên.");
        }

        ClassInfo? classInfo = null;
        DateTime? joined = null;
        if (classId is int cid)
        {
            classInfo = classes.GetAll().FirstOrDefault(c => c.Id == cid)
                ?? throw new InvalidOperationException($"Không tìm thấy lớp Id {cid}.");
            if (!string.Equals(classInfo.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Lớp {classInfo.ClassName} không còn hoạt động.");
            }

            joined = string.IsNullOrWhiteSpace(joinedDate) ? entries.Today : entries.ParseDate(joinedDate);
        }

        var student = new Student
        {
            FullName = name,
            Phone = (phone ?? "").Trim(),
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            BirthYear = birthYear,
            Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim(),
            Status = "Active",
            Balance = balance
        };

        if (dryRun)
        {
            return new
            {
                DryRun = true,
                Student = new { student.FullName, student.Phone, student.BirthYear, student.Address, student.Email, student.Balance },
                Class = classInfo is null ? null : new { classInfo.Id, classInfo.ClassName, JoinedDate = joined!.Value.ToString("yyyy-MM-dd") }
            };
        }

        var id = students.Add(student);
        string? classWarning = null;
        if (classInfo is not null)
        {
            try
            {
                classes.AddStudentToClass(classInfo.Id, id, joined!.Value);
            }
            catch (Exception ex)
            {
                classWarning = $"Đã tạo học viên nhưng chưa xếp được vào lớp {classInfo.ClassName}: {ex.Message}";
            }
        }

        return new
        {
            Saved = true,
            StudentId = id,
            student.FullName,
            SlipPassword = students.GetSlipPassword(id),
            Class = classInfo is null || classWarning is not null
                ? null
                : new { classInfo.Id, classInfo.ClassName, JoinedDate = joined!.Value.ToString("yyyy-MM-dd") },
            Warning = classWarning
        };
    });

    [McpServerTool(Name = "create_teacher", Destructive = false, Idempotent = false)]
    [Description("Tạo giáo viên mới (giống trang Giáo viên) và tự tạo tài khoản đăng nhập: username sinh từ tên không dấu, mật khẩu mặc định 123456. "
        + "Trùng họ tên sẽ báo lỗi. Nên gọi dryRun=true trước để xem trước.")]
    public object CreateTeacher(
        [Description("Họ và tên đầy đủ.")] string fullName,
        [Description("Số điện thoại.")] string? phone = null,
        [Description("Email.")] string? email = null,
        [Description("Dạy ở trung tâm.")] bool isCenterTeacher = true,
        [Description("Dạy mầm non.")] bool isPreschoolTeacher = false,
        [Description("true = chỉ xem trước, không lưu.")] bool dryRun = false) => ToolRunner.Run<object>(() =>
    {
        var name = (fullName ?? "").Trim();
        if (name.Length == 0)
        {
            throw new InvalidOperationException("Họ tên không được để trống.");
        }

        if (!isCenterTeacher && !isPreschoolTeacher)
        {
            throw new InvalidOperationException("Chọn ít nhất một loại: GV trung tâm hoặc GV mầm non.");
        }

        if (teachers.GetAll().Any(t => string.Equals(t.FullName.Trim(), name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"Giáo viên với họ tên '{name}' đã tồn tại. Không thể thêm trùng tên.");
        }

        var teacher = new Teacher
        {
            FullName = name,
            Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim(),
            Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(),
            Status = "Active",
            IsCenterTeacher = isCenterTeacher,
            IsPreschoolTeacher = isPreschoolTeacher
        };

        if (dryRun)
        {
            return new
            {
                DryRun = true,
                Teacher = new { teacher.FullName, teacher.Phone, teacher.Email, Center = isCenterTeacher, Preschool = isPreschoolTeacher },
                Account = "Username sinh tự động từ tên, mật khẩu mặc định 123456."
            };
        }

        var (username, password) = teachers.Add(teacher);
        return new
        {
            Saved = true,
            TeacherId = teacher.Id,
            teacher.FullName,
            Username = username,
            Password = password,
            Note = "Lương/ca theo lớp cài ở trang Ngày công; xếp lớp ở trang Lớp học."
        };
    });
}
