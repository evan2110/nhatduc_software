# Proxy Gemini qua Cloudflare Worker

Google đôi khi từ chối IP của máy chủ Render (Singapore) với lỗi
`User location is not supported for the API use.` Khi đó không chấm được bài.
Worker này nhận yêu cầu từ app, bỏ các header lộ IP gốc, rồi gọi Gemini từ mạng Cloudflare.

## 1. Tạo Worker

### Cách A: bằng dòng lệnh (khuyên dùng, đặt được vị trí chạy ở Mỹ)
Cần Node.js. Trong thư mục này:

```
npx wrangler login
npx wrangler deploy
npx wrangler secret put PROXY_SECRET
```

Ở lệnh cuối, dán một chuỗi ngẫu nhiên dài (ví dụ tạo bằng `openssl rand -hex 32`). Giữ lại chuỗi này cho bước 2.

Sau khi deploy, wrangler in ra địa chỉ dạng `https://nhatduc-gemini-proxy.<tên-tài-khoản>.workers.dev`.

### Cách B: trên trang Cloudflare
1. Cloudflare Dashboard → **Workers & Pages** → **Create** → **Create Worker**, đặt tên `nhatduc-gemini-proxy` → **Deploy**.
2. **Edit code**, xóa code mẫu, dán toàn bộ `worker.js` → **Deploy**.
3. **Settings** → **Variables and Secrets** → **Add** → loại **Secret**, tên `PROXY_SECRET`, giá trị là chuỗi ngẫu nhiên dài.

Cách B không đặt được vị trí chạy ở Mỹ. Worker sẽ gọi Google từ điểm Cloudflare gần Render, thường vẫn được hỗ trợ. Nếu vẫn gặp lỗi location thì chuyển sang cách A.

Kiểm tra: mở `https://nhatduc-gemini-proxy.<tên-tài-khoản>.workers.dev/health` phải thấy `ok`.

## 2. Cấu hình Render
Render → service `nhatduc-software-web` → **Environment**, thêm:

| Key | Value |
|---|---|
| `GEMINI_BASE_URL` | `https://nhatduc-gemini-proxy.<tên-tài-khoản>.workers.dev` |
| `GEMINI_PROXY_SECRET` | chuỗi bí mật giống `PROXY_SECRET` |

Lưu lại, Render tự khởi động lại web. Xóa `GEMINI_BASE_URL` thì app quay về gọi thẳng Google.

## 3. Kiểm tra
Trong log Render, các dòng `Sending HTTP request POST https://nhatduc-gemini-proxy...` cho thấy app đã đi qua proxy.
Worker tự chấm các bài đang chờ trong vài phút. Hoặc bấm **Chấm** trên trang Bài tập để thử ngay.

Nếu log báo `Gemini returned HTTP 403` với nội dung `Forbidden`, nghĩa là `GEMINI_PROXY_SECRET` trên Render khác `PROXY_SECRET` trên Cloudflare.
