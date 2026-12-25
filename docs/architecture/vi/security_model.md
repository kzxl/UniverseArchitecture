# Security & Threat Model
**Dự án**: Universe Architecture v3.0

## 1. Mục tiêu bảo mật
Ngăn chặn hiệu ứng domino: "Một module lỗi/chứa mã độc không được lan sang module khác".

## 2. Bề mặt tấn công (Attack Surface)
- Gửi lệnh (Dispatch command) trái phép vào module nhạy cảm.
- Lắng nghe/Publish Event Bus chặn dữ liệu.
- Vượt mặt Middleware.

## 3. Sandboxing & Access Control List (ACL)
Universe Architecture giới thiệu `ISecureModule` định nghĩa chính quyền hạn.
Dùng `AccessControlMiddleware` kiểm tra xem `Principal` (người/vật gọi) có chứa đủ Claims so với `RequiredClaims` của module đích hay không. Chặn đứng lệnh từ ngoài vòng gửi xe.

Với route lồng nhau như `hr.john`, middleware của registry gốc chạy trước, sau đó tới middleware của từng registry con. `AccessControlMiddleware` kiểm tra policy của mọi module trên đường đi. Registry con nhận một bản sao claims của người gọi.

**Giới hạn**:
- Host phải gán `context.Claims` trong một middleware chạy trước `AccessControlMiddleware`.
- Code giữ tham chiếu tới module hoặc `SubRegistry` của nó có thể gọi trực tiếp. Khi đó middleware của các tầng trên không chạy.
- Các kiểm tra này giúp phát hiện sai sót trong module đáng tin. Chúng không cô lập được module cố ý phá hoại, vì mọi module chạy chung một process.

### Quyền event

`AllowedPublishes` và `AllowedSubscribes` liệt kê những event mà module được dùng, theo tên type, tên type đầy đủ, hoặc `*` cho mọi event. Host bật kiểm tra bằng cách đưa cho module bus lấy từ `registry.EventBusFor("sales")`:

- Event không có trong danh sách sẽ ném `ModulePermissionException`. Danh sách rỗng nghĩa là không được dùng event nào.
- Module không cài đặt `ISecureModule` thì không bị giới hạn.
- Policy chỉ được đọc một lần cho mỗi module đã đăng ký, nên module không thể tự nới quyền khi đang chạy.
- Module chỉ dùng được bus khi đang được đăng ký, nhưng luôn được hủy subscribe.
- `registry.EventBus` không bị giới hạn. Module nhận bus này sẽ không bị kiểm tra.
- Hai event trùng tên ngắn sẽ không phân biệt được. Hãy dùng tên type đầy đủ nếu cần.

Nhờ Registry con (Nested), chúng ta có thể chèn **Local Middleware** bảo vệ cục bộ cho một cụm Module (ví dụ cụm Tự Động Hóa chỉ chấp nhận lệnh nội mạng).

## 4. Bảo vệ Dữ Liệu (Data Sovereignty)
Nguyên tắc số #6 của Vũ Trụ: "Mỗi thiên hà có hệ thống sao riêng".
Module A **không** Reference DB Context của Module B.
Nếu tuân thủ, SQL Auth/Data leak của Module A là điểm chết cục bộ, không lan truyền toàn hệ thống.
