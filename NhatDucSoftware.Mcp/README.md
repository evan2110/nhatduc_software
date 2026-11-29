# NhatDucSoftware.Mcp — quản lý trung tâm qua MCP

MCP server (stdio) để Claude (Claude Code, Claude Desktop) chấm công và điểm danh
cho **hôm nay hoặc các ngày trước đó**, tạo học viên / giáo viên, xem học phí còn nợ,
điều chỉnh lương và xem báo cáo. Dùng chung database với ứng dụng.

## Tool

| Tool | Loại | Việc làm |
|---|---|---|
| `list_teachers` | đọc | Danh sách giáo viên (Id, tên, trung tâm / mầm non) |
| `list_classes` | đọc | Lớp có lịch học trong ngày, kèm giáo viên và các ca |
| `get_day_status` | đọc | Ca nào chưa chấm công, lớp nào chưa điểm danh đủ trong ngày |
| `get_class_attendance` | đọc | Học viên của lớp và trạng thái điểm danh hiện có theo ca |
| `quick_attendance` | ghi | Điểm danh nhanh: tất cả Có mặt, trừ các em được liệt kê vắng; mặc định chấm công luôn cho giáo viên phụ trách |
| `save_timesheet` | ghi | Chấm công một hoặc nhiều ca cho giáo viên |
| `create_student` | ghi | Tạo học viên mới (mật khẩu xem phiếu tự sinh), có thể xếp luôn vào lớp |
| `create_teacher` | ghi | Tạo giáo viên mới + tài khoản đăng nhập (mật khẩu mặc định `123456`) |
| `list_unpaid_tuition` | đọc | Học viên còn nợ học phí trong tháng, chi tiết theo lớp |
| `get_teacher_pay` | đọc | Lương tháng của giáo viên (trang Ngày công) và các lần điều chỉnh |
| `adjust_teacher_pay` | ghi | Thêm / sửa điều chỉnh lương tháng (số ca × lương/ca riêng) |
| `delete_pay_adjustment` | ghi | Xóa một lần điều chỉnh lương |
| `get_report` | đọc | Báo cáo năm (theo từng tháng) hoặc tháng: học phí, đã thu, chi lương, chi khác, chênh lệch |

Ngày nhận: `yyyy-MM-dd`, `dd/MM/yyyy`, `hôm nay`, `hôm qua`, `hôm kia` (giờ Việt Nam).
Tháng/năm bỏ trống = tháng hiện tại (giờ Việt Nam).

### Học phí chưa nộp

Cách tính giống trang Thu học phí. Lớp đã chốt số liệu tháng thì số nợ được chuyển sang
tháng sau, nên đừng cộng nợ hai tháng với nhau: nợ hiện tại xem ở tháng mới nhất.

### Điều chỉnh lương

Cần biến môi trường `NHATDUC_MCP_ADMIN` = username một tài khoản Admin có quyền điều chỉnh lương.
Lần điều chỉnh được ghi tên tài khoản đó, như khi làm trên trang Ngày công.

## Quy tắc (giống màn hình admin "chấm công bù / điểm danh bù")

- Không nhận ngày tương lai.
- Điểm danh: ca phải có trong lịch tuần của lớp ngày đó; lớp phải có giáo viên phụ trách;
  tháng chưa chốt số liệu học phí; học viên tính theo ngày vào lớp.
- Chấm công theo điểm danh: bỏ qua khi toàn bộ học viên vắng, và không đụng vào ca đã chấm.
- **Không ghi đè** điểm danh / chấm công đã có khác trạng thái, trừ khi gọi với `overwrite=true`.
- `dryRun=true` để xem trước, không lưu gì.
- Tên học viên vắng khớp không phân biệt dấu; tên trùng nhiều em sẽ báo lỗi kèm Id để chọn.

## Cài đặt

```bash
dotnet build NhatDucSoftware.Mcp -c Release
```

Cấu hình database qua biến môi trường (một trong hai):

- `NHATDUC_DB_CONNECTION` — connection string Postgres đầy đủ, hoặc
- `SUPABASE_DB_PASSWORD` — mật khẩu, dùng host/user mặc định trong `DbContext`.

### Claude Code

File `.mcp.json` ở gốc repo đã khai báo server `nhatduc`, lấy mật khẩu từ biến môi trường
`SUPABASE_DB_PASSWORD` của máy. Đặt biến đó, build Release như trên, mở Claude Code trong repo
và chấp nhận server khi được hỏi.

### Claude Desktop

Thêm vào `claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "nhatduc": {
      "command": "dotnet",
      "args": ["D:\\Tool\\NhatDucSoftware\\NhatDucSoftware.Mcp\\bin\\Release\\net8.0\\NhatDucSoftware.Mcp.dll"],
      "env": { "SUPABASE_DB_PASSWORD": "...", "NHATDUC_MCP_ADMIN": "<username admin>" }
    }
  }
}
```

Không dùng `dotnet run` làm lệnh khởi động: thông báo build in ra stdout sẽ làm hỏng giao thức MCP.

## Ví dụ yêu cầu

- "Hôm qua những ai chưa chấm công, lớp nào chưa điểm danh?"
- "Điểm danh lớp Toán 6A ca 3 ngày 25/11, vắng An và Mỹ."
- "Chấm công cô Hoa ca 1, 2 hôm nay, có mặt."
- "Thêm học viên Nguyễn Văn An, sinh 2016, SĐT 0912..., vào lớp Toán 5A."
- "Tạo giáo viên Trần Thị Mai, dạy mầm non."
- "Tháng này những em nào chưa nộp học phí?"
- "Tháng 11 cô Hiền có 4 ca tính 150k/ca."
- "Báo cáo tháng 11" / "Báo cáo năm 2026".

## Quyền

Server chạy bằng thông tin database của máy, nên có quyền như admin và không phân biệt tài khoản.
Chỉ cấu hình trên máy của người được phép chấm công / điểm danh bù.
