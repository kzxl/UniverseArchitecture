# Universe Architecture - Trụ Cột SaaS Hiện Đại (Đề xuất v5.0)

> Vũ trụ không chỉ có thiên hà và lực hấp dẫn. Nó còn có vật chất tối gắn kết mọi
> thứ, các vũ trụ song song không bao giờ chạm nhau, và các định luật bảo toàn
> sống sót qua mọi va chạm. Những lực này luôn ở đó - ta chỉ cần thiết bị đủ lớn
> để gọi tên chúng.
>
> Áp dụng vào phần mềm: 8 Nguyên Tắc Lõi tổ chức code. 6 trụ cột bổ sung này giúp
> code đã được tổ chức đó sống sót như một SaaS thực sự, đa tenant, chạy
> production - mà không vi phạm bất kỳ nguyên tắc hiện có nào.

EN: [English version](universe-modern-pillars.md)

---

## Vì Sao Là Tài Liệu Bổ Sung (Không Sửa Lõi)

Định luật đầu tiên của Universe Architecture là **#1 Core Stable - Modules
Volatile**. Vì vậy tài liệu này không viết lại 8 nguyên tắc. Nó **mở rộng**
chúng, đúng theo cách bạn thêm một module: zero thay đổi lõi, chỉ thêm vào.

8 Nguyên Tắc Lõi trả lời câu hỏi *"code được tổ chức và tách rời như thế nào?"*.
Chúng đã hoàn chỉnh cho câu hỏi đó. Nhưng một SaaS hiện đại còn phải trả lời thêm
sáu câu nữa:

| # | Câu hỏi SaaS hiện đại phải trả lời | Trụ cột | Ẩn dụ |
|:-:|------------------------------------|---------|-------|
| 9.7 | Ai là người gọi, và họ được chạm vào gì? | **Identity & Trust Fabric** | Vật chất tối |
| 9.8 | Nhiều khách hàng dùng chung một vũ trụ an toàn ra sao? | **Multi-Tenant Universes** | Vũ trụ song song |
| 9.9 | Hình dạng dữ liệu đổi được mà không cần redeploy không? | **Living Schema** | Tổng hợp hạt nhân |
| 9.10 | Hệ thống có đang khỏe không, và vì sao? | **Observability** | Bức xạ nền vũ trụ |
| 9.11 | Contract tiến hóa thế nào mà không vỡ caller cũ? | **Contract Evolution** | Dịch chuyển đỏ |
| 9.12 | Chuyện gì xảy ra khi một call lỗi hoặc lặp lại? | **Resilience & Idempotency** | Định luật bảo toàn |

Mỗi trụ cột tuân theo cấu trúc chuẩn của UA: **Ẩn dụ -> Nguyên tắc -> Hợp đồng
-> Anti-pattern -> Acceptance Test -> Nguồn gốc**, nên ghép thẳng vào mental
model hiện có.

---

## 9.7 Identity & Trust Fabric - "Vật Chất Tối"

> Vật chất tối vô hình, nhưng nó giữ mọi thiên hà gắn kết. Bạn không bao giờ thấy
> nó trực tiếp - chỉ thấy ảnh hưởng của nó lên mọi thứ khác.
> Identity là vật chất tối của phần mềm: mọi request đều mang theo nó, không
> module nào thấy nó được kiểm tra, nhưng nó định đoạt mỗi module được phép làm gì.

Nguyên tắc #7 đã cho ta Lực Hấp Dẫn (middleware) và #6 cho Data Sovereignty. Mảnh
còn thiếu là **ai** là người gọi và họ mang **claim** gì. UA v3 đã thêm
`ISecureModule` + ACL middleware ở tầng code, nhưng *triết lý* chưa bao giờ gọi
tên Identity như một lực hạng nhất.

### Nguyên tắc

> **Identity được xác lập một lần, ở rìa hệ thống, và truyền đi dưới dạng claim
> bất biến. Module phân quyền dựa trên claim; không bao giờ tự xác thực.**

- **Authentication** (bạn là ai?) xảy ra đúng một lần, ở middleware tầng Lực Hấp
  Dẫn - không bao giờ bên trong module.
- **Authorization** (bạn được làm việc này không?) là một hàm thuần của claim
  người gọi và policy của tài nguyên. Module hỏi "context có mang claim X
  không?", chứ không gọi server xác thực.
- Claim chảy qua chính `ModuleContext.Claims` mà spec đã định nghĩa - nên trụ cột
  này tái dùng đường ống có sẵn thay vì thêm mới.

### Hợp đồng

```text
AuthMiddleware (Lực Hấp Dẫn) -> verify token, gắn Claims vào context
IPolicy { evaluate(claims, resource, action): bool }
ModuleContext.Claims         -> thứ duy nhất module đọc
```

```csharp
// Rìa: xác thực MỘT LẦN
registry.AddMiddleware(new AuthenticationMiddleware(tokenVerifier));

// Module: phân quyền theo claim, không tái xác thực
if (!context.Claims.Contains("rentals:write"))
    throw new ModulePermissionException("rentals", "write", "rental");
```

### Anti-pattern -> Giải pháp

| Anti-pattern | Giải pháp Universe |
|--------------|--------------------|
| Mỗi module tự parse JWT / gọi auth service | Xác thực một lần ở rìa, truyền claim |
| `if (user.IsAdmin)` hard-code trong business logic | Policy đánh giá theo claim |
| Frontend tự quyết "isAdmin" và backend tin theo | Chỉ tin claim đã ký, verify ở server |
| Secret key hard-code trong source | Inject secret từ config/env (xoay vòng được) |

### Acceptance Test

> **Gỡ AuthMiddleware -> mọi module vẫn chạy** (chỉ là chạy không xác thực trong
> harness dev). Nếu một module vỡ vì nó gọi thẳng hệ thống auth, identity đã rò
> vào module - cần refactor.

### Nguồn gốc

Zero-Trust Architecture (NIST 800-207), Identity dựa trên token (OAuth2/OIDC),
Claims-based authorization (.NET / SAML).

---

## 9.8 Multi-Tenant Universes - "Vũ Trụ Song Song"

> Giả thuyết đa vũ trụ: vô số vũ trụ chạy song song dưới cùng định luật vật lý,
> nhưng vật chất không bao giờ rò giữa chúng. Một sự kiện ở vũ trụ này không thể
> quan sát được từ vũ trụ khác.
> Một SaaS là một đa vũ trụ: nhiều khách hàng (tenant) chạy trên một deployment,
> một codebase, nhưng không tenant nào quan sát được dữ liệu của tenant khác.

Mục 9.4 (Universe Topology) bàn về nhiều *client* nhìn vào một core. Đó là trục
khác. Multi-tenancy là về nhiều *thực tại dữ liệu cô lập* dùng chung một core
đang chạy. Đây là khoảng trống phổ biến nhất khi một "app" trở thành "SaaS".

### Nguyên tắc

> **Một core, nhiều thực tại cô lập. Tenant identity là một phần của tầng Lực
> Hấp Dẫn, và Data Sovereignty (#6) mở rộng từ "theo module" thành "theo
> module-theo-tenant".**

- Tenant đang hoạt động được resolve một lần (subdomain, header, hoặc claim) ở
  middleware Lực Hấp Dẫn và đặt lên context - module không bao giờ tự parse.
- Mọi truy cập dữ liệu đều ngầm bị giới hạn theo tenant. Repository của tenant A
  về mặt vật lý không thể trả về dòng của tenant B.
- Chiến lược cô lập **swap được** (theo 9.6): theo dòng, schema-per-tenant, hoặc
  database-per-tenant - code module giống hệt nhau ở cả ba.

### Hợp đồng

```text
TenantContext { tenantId, plan, limits }
TenantMiddleware (Lực Hấp Dẫn) -> resolve tenant, gắn vào context
RepositoryFactory.for(tenant, entity) -> trả repository đã giới hạn theo tenant
```

```text
Chiến lược cô lập (swap mà không động vào module):
  Theo dòng         data/{tenant}__{entity}.json   |  bảng chung + tenant_id
  Schema-per-tenant {tenant}/{entity}               |  mỗi tenant một schema
  DB-per-tenant     {tenant}.db                     |  cô lập cứng, gói cao cấp
```

### Anti-pattern -> Giải pháp

| Anti-pattern | Giải pháp Universe |
|--------------|--------------------|
| `WHERE tenant_id = ?` copy-paste trong mọi query | Repository factory tự cưỡng chế phạm vi tenant |
| Tenant id truyền như tham số hàm khắp nơi | Tenant nằm trên context (Lực Hấp Dẫn), resolve một lần |
| Một cache toàn cục dùng chung mọi tenant | Cache key gắn namespace theo tenant |
| "Để sau hẵng làm multi-tenant" | Resolve tenant ở rìa ngay từ đầu (no-op nếu single-tenant) |

### Acceptance Test

> **Seed hai tenant, ghi một record với tenant A, query mọi thứ với tenant B ->
> zero dòng của A.** Nếu có dòng cross-tenant xuất hiện, sovereignty bị vi phạm
> ở ranh giới tenant.

### Nguồn gốc

Multi-Tenant Data Architecture (Microsoft patterns), Bounded Context theo tenant
(DDD), Cell-Based Architecture (AWS).

---

## 9.9 Living Schema - "Tổng Hợp Hạt Nhân"

> Các ngôi sao rèn ra nguyên tố mới ngay lúc đang chạy. Bảng tuần hoàn không cố
> định từ Big Bang - hydro hợp hạch thành heli, carbon, sắt, theo thời gian. Vũ
> trụ sinh ra những *loại* vật chất mới khi đang vận hành.
> Hình dạng dữ liệu phần mềm nên làm điều tương tự: một SaaS phải cho người dùng
> rèn ra entity và field mới lúc runtime, không cần lập trình viên, không redeploy.

Mục 9.6 (Swappable Data Layer) cho bạn đổi *nơi* dữ liệu sống. Nhưng nó vẫn giả
định *hình dạng* dữ liệu là code, cố định lúc compile. Một CRM/SaaS thực thụ cho
khách hàng tự thêm field ("tiền cọc", "màu ruy băng") từ web. Trụ cột này gọi tên
khả năng đó.

### Nguyên tắc

> **Schema là dữ liệu, không phải code. Module khai báo một hình dạng seed; hình
> dạng đó sau đó trở thành metadata sửa được, điều khiển một engine tổng quát.
> Thêm entity hay field là thao tác dữ liệu, không phải một lần deploy.**

- Theme/module ship một **seed schema**; lần boot đầu nó được copy vào một kho
  sống, sửa được.
- Một **engine tổng quát** đọc metadata đó để cung cấp CRUD, validate, search và
  báo cáo cho *bất kỳ* entity nào đã khai báo - zero code theo từng entity.
- Storage vẫn schemaless (theo 9.6); metadata cưỡng chế hợp đồng. Validate được
  suy ra từ định nghĩa field, không viết tay theo từng kiểu.

### Hợp đồng

```text
SchemaManager  { addEntity, addField, updateField, removeField }  // sống, runtime
Validator      { validate(fields, input): coerced | errors }       // theo metadata
ResourceController /api/data/{entity}   // một CRUD tổng quát cho mọi entity
ReportEngine       /api/reports/run     // groupBy + tổng hợp do người dùng định nghĩa
```

```text
Khai báo một field qua web  ->  ngay lập tức có:
   - REST CRUD tại /api/data/{entity}
   - validate có kiểu (required, select options, default)
   - filter / search / sort / paginate
   - trở thành báo cáo được (sum/avg/count/group-by)
Không code. Không redeploy.
```

### Anti-pattern -> Giải pháp

| Anti-pattern | Giải pháp Universe |
|--------------|--------------------|
| Field mới => ALTER TABLE + migration + redeploy | Thêm field qua metadata lúc runtime |
| Mỗi entity một controller (copy-paste CRUD) | Một engine tổng quát điều khiển bởi schema |
| Luật validate hard-code theo từng kiểu | Validate suy ra từ định nghĩa field |
| Báo cáo hard-code; báo cáo mới = code mới | Định nghĩa báo cáo do người dùng (dữ liệu, không phải code) |

### Acceptance Test

> **Thêm một entity hoàn toàn mới với ba field qua API, rồi create, query và báo
> cáo trên nó - mà không sửa hay redeploy bất kỳ code nào.** Nếu phải động vào
> code, schema vẫn còn bị nhốt trong tầng compile.

### Nguồn gốc

Metadata-Driven Architecture (nền tảng Salesforce), EAV / Schema-on-Read, Open
Data Protocol (OData), các pattern nền tảng No-Code/Low-Code.

---

## 9.10 Observability - "Bức Xạ Nền Vũ Trụ"

> Bức xạ phông vi sóng vũ trụ là dư quang mờ nhạt của Big Bang - bức xạ đến với
> ta từ mọi hướng. Bằng cách đo nó, các nhà vũ trụ học tái dựng toàn bộ lịch sử
> và sức khỏe của vũ trụ.
> Mỗi lần dispatch trong hệ thống phát ra một tín hiệu mờ. Bắt được những tín
> hiệu đó, bạn tái dựng được chính xác hệ thống đã làm gì, nhanh đến đâu, và đau ở đâu.

Nguyên tắc #7 đưa ra Logging middleware như một *ví dụ*. Nhưng observability
không phải "một dòng log" - nó là một mối quan tâm hạng nhất, có tên, với ba tín
hiệu: **metrics, traces, logs**. Triết lý UA có nhắc Fitness Functions (9.1) cho
sức khỏe *lúc build*; trụ cột này lo sức khỏe *lúc chạy*.

### Nguyên tắc

> **Mọi dispatch đều observable mặc định, phát ra từ tầng Lực Hấp Dẫn, và module
> không bao giờ tự log telemetry cắt ngang của mình. Quan sát không bao giờ được
> làm thay đổi hành vi.**

- Ba tín hiệu đi trên pipeline middleware có sẵn:
  - **Metrics** - đếm số, histogram độ trễ theo module/command.
  - **Traces** - một correlation id chảy trên context qua dispatch lồng nhau
    (ghép tự nhiên với Fractal Universe 9.5 và `INestedModule`).
  - **Logs** - có cấu trúc, một event mỗi dispatch, kèm correlation id.
- Một bề mặt `/health` và `/metrics` là phần của core, không gắn thêm sau.
- Telemetry là **thụ động**: gỡ nó đi không đổi gì ngoài khả năng nhìn thấy.

### Hợp đồng

```text
ObservabilityMiddleware (Lực Hấp Dẫn) -> timer + counter + correlation id
ModuleContext.Items["traceId"]        -> truyền qua dispatch lồng nhau
IMetricsSink { increment, observe }   // swap được: console, Prometheus, OTel
/health   -> liveness + module đang hoạt động
/metrics  -> throughput, p50/p95/p99 độ trễ theo module
```

### Anti-pattern -> Giải pháp

| Anti-pattern | Giải pháp Universe |
|--------------|--------------------|
| `Console.WriteLine` rải khắp business logic | Telemetry có cấu trúc ở tầng Lực Hấp Dẫn |
| Không correlation id; log không gắn được với một request | Trace id trên context, truyền qua lồng nhau |
| Logging làm đổi hành vi (throw, mutate) | Quan sát thụ động, không tác dụng phụ |
| Health = "cổng có trả lời không" | Health = liveness + trạng thái registry module/plugin |

### Acceptance Test

> **Tắt ObservabilityMiddleware -> hành vi giống hệt từng byte, chỉ mất khả năng
> nhìn thấy.** Và: **một request qua ba module lồng nhau chia sẻ một trace id.**
> Nếu output thay đổi, telemetry đã rò vào logic.

### Nguồn gốc

Ba Trụ Cột của Observability (metrics/traces/logs), OpenTelemetry, phương pháp
RED (Rate/Errors/Duration), Google SRE Golden Signals.

---

## 9.11 Contract Evolution - "Dịch Chuyển Đỏ"

> Các thiên hà xa dịch chuyển đỏ khi không gian giãn ra giữa ta và chúng. Ánh
> sáng vẫn đến và vẫn đọc được - bước sóng chỉ đơn giản dịch đi. Vũ trụ giãn nở
> mà không có gì gãy vỡ.
> Contract phải dịch chuyển đỏ y như vậy: chúng giãn ra và tiến hóa qua nhiều
> năm, nhưng một caller viết từ lâu vẫn nhận được câu trả lời đọc được.

Nguyên tắc #1 tuyên bố "Core Stable". Nhưng "stable" không thể nghĩa là "đóng
băng vĩnh viễn" - một SaaS sống thêm field và command liên tục. Phần hướng dẫn
còn thiếu là *cách* một contract tiến hóa sao cho caller cũ không bao giờ vỡ. Trụ
cột này cung cấp các quy tắc đó.

### Nguyên tắc

> **Contract tiến hóa bằng cách thêm vào, không bao giờ bằng cách biến đổi tại
> chỗ. Hình dạng cũ vẫn hợp lệ; hình dạng mới là opt-in. Thay đổi gây vỡ đòi hỏi
> một phiên bản mới có tên chạy bên cạnh phiên bản cũ - không bao giờ thay thế.**

- **Expand rồi contract**: thêm field/command mới trước, migrate caller, gỡ cái
  cũ chỉ sau một cửa sổ deprecation.
- **Tolerant reader**: module bỏ qua field nó không hiểu thay vì từ chối payload.
- **Bề mặt có phiên bản**: khi buộc phải gãy thật sự, expose `v2` cạnh `v1`;
  registry route được cả hai (chính xác là điều mà routing namespace `.` đã cho
  phép, ví dụ `billing.v2.invoice`).
- Default lấp khoảng cho field mà schema mới thêm nhưng record cũ chưa có.

### Hợp đồng

```text
Thay đổi thêm vào -> cùng phiên bản, field tùy chọn có default
Thay đổi gây vỡ   -> module phiên bản mới, giữ cái cũ tới khi sunset
Tolerant reader   -> field lạ bị bỏ qua, không bao giờ bị từ chối
Deprecation       -> đánh dấu -> cảnh báo (telemetry) -> sunset, theo lịch công bố
```

```text
Vòng đời của một field:
  thêm (tùy chọn, default) -> được dùng -> bắt buộc (writer mới) -> ...
  reader cũ chưa từng thấy nó, chưa từng vỡ.
```

### Anti-pattern -> Giải pháp

| Anti-pattern | Giải pháp Universe |
|--------------|--------------------|
| Đổi tên/xóa field tại chỗ | Thêm mới, deprecate cũ, sunset sau |
| Reader nghiêm ngặt từ chối field lạ | Tolerant reader bỏ qua chúng |
| Một endpoint bị biến đổi, mọi client vỡ cùng lúc | `v1`/`v2` song song, route cả hai |
| "Stable" hiểu thành "không bao giờ đổi" | Stable = tiến hóa tương thích ngược |

### Acceptance Test

> **Chạy client của bản release trước với API bản release này -> vẫn chạy được.**
> Và: **đưa một field lạ vào một module -> nó chấp nhận và bỏ qua.** Nếu một
> trong hai thất bại, contract đã biến đổi thay vì giãn nở.

### Nguồn gốc

Nguyên tắc Bền Bỉ (Định luật Postel), Expand/Contract (Parallel Change, Fowler),
Consumer-Driven Contracts, Semantic Versioning, API Evolution (quy tắc field
của Protobuf).

---

## 9.12 Resilience & Idempotency - "Định Luật Bảo Toàn"

> Dù va chạm dữ dội đến đâu, vũ trụ vẫn bảo toàn năng lượng và động lượng. Không
> gì được tạo ra hay bị hủy hai lần; tổng số luôn cân bằng.
> Một hệ phân tán cần đảm bảo y hệt: một request retry sau timeout không được
> trừ tiền khách hàng hai lần. Tổng số phải cân bằng kể cả khi mạng nói dối.

UA v4 đã thêm Saga/Workflow cho giao dịch *chạy dài*. Nhưng trường hợp thường
ngày - một call timeout rồi bị retry - lại chưa có hướng dẫn có tên. Tầng giao
tiếp Level 3 (Message Queue, 9.6/Mục 7) khiến giao nhận at-least-once thành chuẩn,
điều đó làm idempotency trở thành bắt buộc.

### Nguyên tắc

> **Một thao tác ghi mang theo idempotency key; lặp lại nó là một no-op trả về
> kết quả gốc. Call qua ranh giới đều giả định sẽ lỗi: chúng retry có backoff,
> fail-fast bằng circuit breaker, và suy giảm duyên dáng.**

- **Idempotency**: một key do client cấp dedupe các lần retry. Cùng một key luôn
  cho cùng tác động và cùng response.
- **Retry có backoff + jitter**: lỗi nhất thời được retry, không phơi ra ngoài -
  nhưng chỉ cho thao tác idempotent.
- **Circuit breaker**: một downstream đang lỗi bị cô lập nhanh để một module ốm
  không kéo sập cả vũ trụ (ngược lại của một "hố đen").
- **Suy giảm duyên dáng**: khi một dependency không quan trọng sập, trả về câu
  trả lời rút gọn, chứ không phải lỗi.

### Hợp đồng

```text
Header Idempotency-Key     -> kho dedupe: key -> kết quả đã lưu
RetryPolicy { attempts, backoff, jitter, retryOn }
CircuitBreaker { closed -> open -> half-open }
Fallback(value)            -> suy giảm thay vì lỗi
```

```text
Retry chỉ AN TOÀN cho thao tác idempotent:
  GET / PUT / DELETE  -> tự nhiên idempotent
  POST (create)       -> cần Idempotency-Key mới an toàn để retry
```

### Anti-pattern -> Giải pháp

| Anti-pattern | Giải pháp Universe |
|--------------|--------------------|
| Retry một POST không idempotent -> trừ tiền hai lần | Idempotency key dedupe lần retry |
| Retry vô hạn nện vào một service đã chết | Circuit breaker mở, fail-fast |
| Một dependency chậm làm đóng băng mọi request | Timeout + breaker cô lập nó |
| Mọi lỗi dependency => cả request trả 500 | Fallback duyên dáng cho đường không quan trọng |

### Acceptance Test

> **Gửi cùng một create hai lần với một idempotency key -> đúng một record,
> response giống hệt cả hai lần.** Và: **trỏ một module vào một dependency đã
> chết -> nó fail-fast (breaker mở), không treo.** Nếu xuất hiện record nhân đôi
> hoặc request treo, resilience đang thiếu.

### Nguồn gốc

Idempotency key (Stripe API), Stability Patterns - Circuit Breaker / Bulkhead /
Timeout (Michael Nygard, "Release It!"), Exponential Backoff with Jitter (AWS),
Graceful Degradation (SRE).

---

## Sáu Trụ Cột Này Ánh Xạ Vào 8 Nguyên Tắc Cũ Ra Sao

Các trụ cột này không lơ lửng - mỗi cái **đứng trên** một Nguyên Tắc Lõi và **tái
dùng đường ống có sẵn** (context, tầng Lực Hấp Dẫn, registry):

| Trụ cột hiện đại | Đứng trên | Tái dùng |
|------------------|-----------|----------|
| 9.7 Identity | #7 Lực Hấp Dẫn, #6 Sovereignty | `ModuleContext.Claims`, `ISecureModule` |
| 9.8 Multi-Tenant | #6 Sovereignty, #7 Lực Hấp Dẫn | context, repository factory |
| 9.9 Living Schema | #6 Sovereignty, 9.6 Swappable Data | tầng dữ liệu, validation |
| 9.10 Observability | #7 Lực Hấp Dẫn, 9.1 Fitness, 9.5 Fractal | pipeline middleware, context |
| 9.11 Contract Evolution | #1 Core Stable, #3 Contract-First | routing namespace `.`, registry |
| 9.12 Resilience | #5 Giao tiếp gián tiếp, #8 Migration | event bus, tầng queue Level 3 |

**Phép thử của một mở rộng tốt:** gỡ bất kỳ trụ cột nào đi vẫn để lại 8 Nguyên
Tắc Lõi nguyên vẹn, và hệ thống vẫn build. Đó chính là acceptance test mà kiến
trúc áp dụng cho một module - giờ áp dụng cho chính nó.

---

## Bản Triển Khai Tham Chiếu

Sáu trụ cột này không phải lý thuyết. Mỗi cái đều có bản tham chiếu chạy được
bằng PHP (Slim + một core điều khiển bởi metadata):

| Trụ cột | Hiện vật tham chiếu |
|---------|---------------------|
| 9.7 Identity | `AuthManager` JWT + `AuthMiddleware`, claim trên request |
| 9.8 Multi-Tenant | repository factory giới hạn theo tenant (row/schema/db swap được) |
| 9.9 Living Schema | `SchemaManager` sống + `ResourceController` tổng quát + `ReportEngine` |
| 9.10 Observability | `LoggingMiddleware` + `/health`, đo thời gian mỗi dispatch |
| 9.11 Contract Evolution | `Validator` khoan dung, field thêm vào có default |
| 9.12 Resilience | xác minh license/auth được cache, `save()` upsert idempotent |

> **Kết luận**: 8 Nguyên Tắc Lõi làm code *có tổ chức*. 6 trụ cột này làm code đã
> tổ chức *sống được như một SaaS* - nhận biết identity, cô lập tenant, mềm dẻo
> lúc runtime, quan sát được, tiến hóa được, và chịu lỗi - trong khi tuân theo
> định luật đầu tiên: **thêm vào, không bao giờ phá lõi**.
