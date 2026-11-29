# NhatDucSoftware.Mcp — chấm công & điểm danh bổ sung qua MCP

MCP server (stdio) để Claude (Claude Code, Claude Desktop) chấm công và điểm danh
cho **hôm nay hoặc các ngày trước đó**, dùng chung database với ứng dụng.

## Tool

| Tool | Loại | Việc làm |
|---|---|---|
| `list_teachers` | đọc | Danh sách giáo viên (Id, tên, trung tâm / mầm non) |
| `list_classes` | đọc | Lớp có lịch học trong ngày, kèm giáo viên và các ca |
| `get_day_status` | đọc | Ca nào chưa chấm công, lớp nào chưa điểm danh đủ trong ngày |
| `get_class_attendance` | đọc | Học viên của lớp và trạng thái điểm danh hiện có theo ca |
| `quick_attendance` | ghi | Điểm danh nhanh: tất cả Có mặt, trừ các em được liệt kê vắng; mặc định chấm công luôn cho giáo viên phụ trách |
| `save_timesheet` | ghi | Chấm công một hoặc nhiều ca cho giáo viên |

Ngày nhận: `yyyy-MM-dd`, `dd/MM/yyyy`, `hôm nay`, `hôm qua`, `hôm kia` (giờ Việt Nam).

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
      "env": { "SUPABASE_DB_PASSWORD": "..." }
    }
  }
}
```

Không dùng `dotnet run` làm lệnh khởi động: thông báo build in ra stdout sẽ làm hỏng giao thức MCP.

## Ví dụ yêu cầu

- "Hôm qua những ai chưa chấm công, lớp nào chưa điểm danh?"
- "Điểm danh lớp Toán 6A ca 3 ngày 25/11, vắng An và Mỹ."
- "Chấm công cô Hoa ca 1, 2 hôm nay, có mặt."

## Quyền

Server chạy bằng thông tin database của máy, nên có quyền như admin và không phân biệt tài khoản.
Chỉ cấu hình trên máy của người được phép chấm công / điểm danh bù.
