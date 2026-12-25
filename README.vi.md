# 🌌 Universe Architecture

[English](README.md) | **Tiếng Việt**

> Vũ trụ mở rộng mà không phá vỡ các quy luật vật lý.
> Phần mềm cũng có thể như vậy: thêm một module mà không phải sửa phần lõi hay các module khác.

Universe Architecture (UA) là một mẫu kiến trúc cho ứng dụng chia module chạy trong một process. Mỗi module cài đặt một interface nhỏ và được đăng ký vào registry. Ứng dụng gửi lệnh tới module qua registry, còn middleware áp dụng các quy tắc chung cho mọi lệnh. Repo này có bản cài đặt tham khảo bằng C#, Go, TypeScript và Python.

## Tình trạng

UA là bản cài đặt tham khảo và là một dự án nghiên cứu. **UA chưa sẵn sàng để chạy production.**

| Mục đích | Dùng được chưa? |
|---|---|
| Học về module, registry, middleware và event | Được |
| Chứa các công cụ độc lập trong một process, ví dụ bộ công cụ desktop | Được |
| Hệ thống nghiệp vụ có quy tắc trải trên nhiều module, ví dụ ERP | Chưa. Xem [Giới hạn hiện tại](#giới-hạn-hiện-tại) |

## Khái niệm

| Vũ trụ | Phần mềm | Ý nghĩa |
|---|---|---|
| Quy luật vật lý | Interface lõi | Nhỏ và ổn định. Mọi module đều tuân theo |
| Không-thời gian | Hạ tầng dùng chung | Registry, event bus và các tiện ích |
| Thiên hà | Nhóm module | Các module liên quan với nhau |
| Ngôi sao | Module | Một đơn vị khép kín |
| Lực hấp dẫn | Middleware | Tác động lên mọi lệnh mà module không cần biết |
| Hố đen | Anti-pattern | Một class nuốt hết mọi thứ xung quanh |

### 8 nguyên tắc cốt lõi

| # | Nguyên tắc | Mô tả |
|:-:|---|---|
| 1 | Lõi ổn định, module linh hoạt | Interface lõi ít thay đổi. Module có thể thêm, sửa, xóa |
| 2 | Module độc lập | Module phụ thuộc vào lõi, không phụ thuộc vào module khác |
| 3 | Hợp đồng trước | Mọi module cài đặt cùng một interface |
| 4 | Registry | Module được đăng ký, không viết cứng trong code |
| 5 | Giao tiếp gián tiếp | Module dùng event bus, không gọi thẳng nhau |
| 6 | Chủ quyền dữ liệu | Mỗi module sở hữu dữ liệu của mình |
| 7 | Middleware và vòng đời | Middleware áp dụng quy tắc chung. Các hook khởi động và dừng module an toàn |
| 8 | Lộ trình tách service | Module có thể tách thành service riêng. Nơi gọi chỉ giữ nguyên được khi không có quy tắc nghiệp vụ nào nằm trên cả hai phía |

Code chỉ ép được các nguyên tắc 3, 4 và 7. Những nguyên tắc còn lại là quy ước, người review phải tự kiểm tra. [Mô tả đầy đủ](universe-plugin.vi.md)

## Chạy thử

| Ngôn ngữ | Yêu cầu | Lệnh |
|---|---|---|
| C# | .NET 8 | `cd csharp && dotnet run` |
| Go | Go 1.22 trở lên | `cd go && go run .` |
| TypeScript | Node.js | `cd typescript && npm install && npm start` |
| Python | Python 3.10 trở lên | `cd python && python main.py` |

Mỗi bản demo trình bày các tính năng chính rồi chạy benchmark.

## Thêm một module

1. Viết một class cài đặt `IModule`:

```csharp
using UniverseDemo.Core;

public sealed class ClockModule : IModule
{
    public string Name => "clock";
    public string Description => "Tells the time";
    public IReadOnlyList<string> Commands => ["now"];

    public string Execute(string command, string[] args) => command switch
    {
        "now" => DateTime.Now.ToString("HH:mm"),
        _ => $"Unknown command: {command}"
    };
}
```

2. Đăng ký module và gửi lệnh:

```csharp
var registry = new ModuleRegistry();
registry.Register(new ClockModule());

Console.WriteLine(registry.Dispatch("clock", "now", []));
```

Không phải sửa file nào khác. Các ngôn ngữ còn lại có cấu trúc tương tự.

## Tính năng

| Tính năng | C# | Go | TypeScript | Python |
|---|:-:|:-:|:-:|:-:|
| Registry, event bus, hook vòng đời | ✅ | ✅ | ✅ | ✅ |
| Middleware bao quanh mỗi lệnh | ✅ | ✅ | ✅ | ✅ |
| Middleware có thể từ chối lệnh | ✅ | ✅ | ✅ | ✅ |
| Registry lồng nhau, ví dụ `hr.john` | ✅ | ❌ | ❌ | ❌ |
| Phân quyền bằng claim và quyền event | ✅ | ❌ | ❌ | ❌ |
| Workflow chạy tiếp sau crash và hoàn tác khi thất bại | ✅ | ❌ | ❌ | ❌ |
| Module async, dependency injection, plugin | ✅ | ❌ | ❌ | ❌ |

### Phân quyền (C#)

Module cài đặt `ISecureModule` khai báo những claim mà người gọi phải có. `AccessControlMiddleware` kiểm tra chính sách của từng module trên đường đi của lệnh. Ứng dụng phải gán `context.Claims` trong một middleware chạy trước nó. Xem [mô hình bảo mật](docs/architecture/vi/security_model.md).

### Quyền event (C#)

```csharp
var sales = new SalesModule(registry.EventBusFor("sales"));
registry.Register(sales);
```

Chính sách của module liệt kê những event mà module được phát và nhận. Bus lấy từ `EventBusFor` từ chối mọi event khác bằng `ModulePermissionException`. `registry.EventBus` không bị giới hạn, nên chỉ dùng cho phần host.

### Workflow (C#)

```csharp
var engine = new WorkflowEngine("workflow_state");
var state = await engine.RunAsync(new OrderWorkflow(), "ORD-1");
```

- Engine lưu trạng thái trước mỗi bước. Sau khi crash, gọi lại `RunAsync` để chạy tiếp từ bước đó.
- Bước đang chạy lúc crash sẽ chạy lại, vì vậy **mỗi bước phải an toàn khi lặp lại**.
- Nếu một bước thất bại, engine hoàn tác các bước theo thứ tự ngược và trả về `Failed`.
- Instance đã kết thúc không chạy lại. Hãy dùng instance id mới, hoặc gọi `ClearState`.
- Nếu file trạng thái bị hỏng, engine ném `InvalidDataException` và không tự chạy lại từ đầu.
- Giá trị đơn giản trong payload giữ nguyên kiểu sau crash. Với object khác, đọc bằng `payload.Get<T>("key")`.

## Test

| Bộ test | Lệnh | Kết quả |
|---|---|---|
| C#, gồm 20 conformance test | `cd csharp/tests && dotnet test` | 124 đạt |
| Go conformance | `cd go && go test ./...` | 17 đạt |
| TypeScript conformance | `cd typescript && npx tsx src/conformance/conformance.test.ts` | 27 kiểm tra đạt |
| Python conformance | `cd python && python -m unittest conformance.test_conformance` | 18 đạt |

Các bộ conformance viết theo [`conformance/spec.yaml`](conformance/spec.yaml), nhưng mỗi bộ là một bản chép riêng. Repo chưa có CI.

Hãy dùng hai phép kiểm tra sau cho module của bạn:

1. **Cô lập**: xóa một module. Ứng dụng vẫn build và chạy được.
2. **Không sửa lõi**: thêm một module. Không file nào của lõi hay của module khác phải thay đổi.

## Hiệu năng

Một lần chạy ngày 25/12/2026 trên Intel Core i5-10400, Windows 10, tính bằng số lệnh mỗi giây:

| Kịch bản | C# (.NET 8) | Go 1.26 | TypeScript (Node.js 26) | Python 3.12 |
|---|--:|--:|--:|--:|
| `calculator add`, không middleware | 1.501.685 | 2.231.475 | 21.415.019 | 762.191 |
| `greeter hello`, không middleware | 9.551.929 | 5.352.832 | 13.918.601 | 1.542.404 |

Các con số này gồm cả phần việc của module và thay đổi giữa các lần chạy. Với C#, hai middleware làm `calculator add` giảm còn khoảng 900.000 lệnh mỗi giây. Chi phí của một lệnh thường nhỏ hơn nhiều so với một lần gọi database hay mạng.

## Giới hạn hiện tại

- **Hợp đồng dạng chuỗi**: lệnh và kết quả đều là chuỗi. Nơi gọi phải đọc nội dung mới biết lệnh có thất bại hay không.
- **Quy tắc trải trên nhiều module**: event không bảo đảm module kia đã làm xong việc. Với C#, demo Sales và Inventory giữ hàng trước khi nhận đơn. Các ngôn ngữ khác chưa nối hai module này.
- **Dữ liệu**: các module demo chỉ giữ dữ liệu trong bộ nhớ.
- **Mức tin cậy**: phân quyền và quyền event giúp phát hiện sai sót trong những module mà bạn tin tưởng. Chúng không cô lập được module cố ý phá hoại, vì mọi module chạy chung một process.
- **Workflow**: engine chỉ chặn hai lần chạy song song của cùng một instance trong phạm vi một process.
- **Phân tán**: adapter RabbitMQ chỉ là bản giả lập, không gửi message.
- **.NET 8**: đã hết hỗ trợ từ ngày 10/11/2026. Việc chuyển sang .NET 10 nằm trong [roadmap](ROADMAP.md).

## Nghiên cứu: Law Kernel

Engine không biết điều gì xảy ra với một quy tắc nghiệp vụ khi module bị chuyển đi nơi khác. [Law Kernel](docs/specification/law-kernel.md) là bản nghiên cứu giải quyết việc đó. Bạn khai báo quy tắc dưới dạng dữ liệu, và bộ kiểm tra quyết định xem việc đổi process, database hay cách tương tác có giữ được quy tắc hay không.

| Tương tác | Dùng khi | Bảo đảm |
|---|---|---|
| `Call` | Hai bên chung một process và một database | Chặt chẽ |
| `Reserve` | Bên nhận có thể từ chối, ví dụ tồn kho | Khôi phục sau sự cố |
| `Outbox` | Bên nhận không bao giờ từ chối, ví dụ bút toán sổ cái | Khôi phục sau sự cố |
| `Event` | Chấp nhận mất | Không có |

Prototype kill process thật để thử từng bảo đảm, và không trường hợp nào được chấp nhận mà làm vỡ quy tắc. So với một modular monolith làm cẩn thận, lợi thế chỉ là một trên chín trường hợp. Engine chưa dùng Law Kernel, và UA không tự nhận là một kiến trúc tổng quát mới.

[Đặc tả](docs/specification/law-kernel.md) · [Thử nghiệm](docs/research/law-kernel-experiment.md) · [So sánh với kiến trúc khác](docs/research/architecture-comparison.md) · [Prototype](prototypes/law-kernel/README.md) (các tài liệu này viết bằng tiếng Anh)

## Cấu trúc repo

```
csharp/  go/  python/  typescript/   Các bản cài đặt tham khảo
  core/                              Interface, registry, event bus, middleware
  modules/                           calculator, greeter, notifier, sales, inventory
conformance/                         Hành vi chung của mọi ngôn ngữ
docs/                                Kiến trúc, quyết định, đặc tả, nghiên cứu
prototypes/law-kernel/               Prototype nghiên cứu (.NET 10)
```

## Tài liệu

| Chủ đề | Tiếng Việt | English |
|---|---|---|
| Nguyên tắc, mẫu thiết kế và cách áp dụng theo nền tảng | [Đọc](universe-plugin.vi.md) | [Read](universe-plugin.md) |
| Quyết định kiến trúc | [Đọc](docs/architecture/vi/adr_records.md) | [Read](docs/architecture/en/adr_records.md) |
| Mô hình bảo mật | [Đọc](docs/architecture/vi/security_model.md) | [Read](docs/architecture/en/security_model.md) |
| Triển khai và mở rộng | [Đọc](docs/architecture/vi/deployment_topology.md) | [Read](docs/architecture/en/deployment_topology.md) |
| Phân lớp package | [Đọc](docs/architecture/vi/package_layering.md) | [Read](docs/architecture/en/package_layering.md) |
| Báo cáo benchmark (v3.0) | [Đọc](docs/architecture/vi/benchmark_report.md) | [Read](docs/architecture/en/benchmark_report.md) |
| Đề xuất: các trụ cột SaaS hiện đại (v5.0) | [Đọc](universe-modern-pillars.vi.md) | [Read](universe-modern-pillars.md) |

Một số tài liệu cũ hơn README này. Nếu có khác biệt, hãy theo README. Xem thêm [changelog](CHANGELOG.md) và [roadmap](ROADMAP.md).

## Dự án dùng mẫu này

- [NetTool](https://github.com/kzxl/NetTool): chẩn đoán mạng và test API (WPF và Go)
- [XTranslate](https://github.com/kzxl/XTranslate): dịch trên desktop (WPF)

## Giấy phép

[Apache License 2.0](LICENSE)
