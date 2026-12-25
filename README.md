# 🌌 Universe Architecture

> **Vũ trụ mở rộng vô hạn, phát hiện nền văn minh mới mà không phá vỡ quy luật vật lý.**
> Áp dụng cho phần mềm: thêm module mới mà không phá vỡ kiến trúc hiện tại.

A modular, extensible software architecture pattern inspired by the universe's expansion model.
Demonstrated across **4 languages** with identical behavior and benchmarks.

### 📚 Enterprise Architecture Documentation (v4.0)
To prove this architecture is production-ready, please consult our official engineering proofs:
- **[ADR Records (Decisions) / Giải trình Thiết kế](docs/architecture/en/adr_records.md)** | [VIE](docs/architecture/vi/adr_records.md)
- **[Security & Threat Model / Mô hình Bảo mật](docs/architecture/en/security_model.md)** | [VIE](docs/architecture/vi/security_model.md)
- **[Benchmark Report / Báo cáo Hiệu năng](docs/architecture/en/benchmark_report.md)** | [VIE](docs/architecture/vi/benchmark_report.md)
- **[Scaling & Topology / Chuyển đổi Microservices](docs/architecture/en/deployment_topology.md)** | [VIE](docs/architecture/vi/deployment_topology.md)
- **🔥 [v4.0 Future Proposals / Đề xuất tương lai](docs/architecture/en/future_proposals.md)** | [VIE](docs/architecture/vi/future_proposals.md)
- **📦 [Package Layering / Dùng cho Mono hay Micro?](docs/architecture/en/package_layering.md)** | [VIE](docs/architecture/vi/package_layering.md)
- **🪐 [Modern SaaS Pillars (v5.0) / Trụ cột SaaS hiện đại](universe-modern-pillars.md)** | [VIE](universe-modern-pillars.vi.md) — 6 additive pillars: Identity, Multi-Tenant, Living Schema, Observability, Contract Evolution, Resilience
- **🗓️ [Roadmap](ROADMAP.md)** — Backlog & future plans
- **🧪 [Law Kernel (research)](docs/specification/law-kernel.md)** — Draft 0.4, not adopted. See [below](#-research-law-kernel)

---

## 📖 What is Universe Architecture?

Universe Architecture (UA) là một **mô hình tổ chức phần mềm** lấy cảm hứng từ cách vũ trụ vận hành:

| Vũ trụ | Phần mềm | Giải thích |
|--------|----------|-----------|
| 🔬 Quy luật vật lý | **Core Interfaces** | Bất biến, mọi thứ tuân thủ |
| 🌌 Không-thời gian | **Shared Infrastructure** | Nền tảng modules "sống" trên |
| 🌀 Thiên hà | **Module Category** | Nhóm liên quan, độc lập |
| ⭐ Ngôi sao | **Individual Module** | Đơn vị tự chứa |
| 🕳️ Hố đen | **Anti-pattern** (God class) | Nuốt chửng xung quanh |

### Why Not Plugin Architecture?

Plugin truyền thống dễ bị version mismatch, conflict shared resource. **Universe Architecture** vượt qua nhờ:

1. **Interface ổn định** — backward-compatible
2. **Module cô lập** — chạy "không gian" riêng
3. **Core không biết có bao nhiêu module** — không hard-code
4. **Shared infra = gravity** — kéo mọi thứ về đúng chỗ

---

## 🧠 8 Core Principles

```
┌──────────────────── VŨ TRỤ ──────────────────────┐
│                                                    │
│  QUY LUẬT VẬT LÝ  →  KHÔNG GIAN  →  NỀN VĂN MINH │
│  (Interfaces)         (Infra)        (Modules)     │
│   Bất biến            Chỗ sống       Tự hình thành │
│                                                    │
└────────────────────────────────────────────────────┘
```

| # | Principle | Description |
|:-:|-----------|-------------|
| 1 | **Core Stable — Modules Volatile** | Core interfaces ít thay đổi. Modules thoải mái thêm/sửa/xóa |
| 2 | **Module Independence** | `Module → Core ✅` · `Module → Module ❌` |
| 3 | **Contract-First** | Mọi module tuân thủ cùng 1 interface (metadata + lifecycle) |
| 4 | **Registry — Not Hard-coded** | Module tự đăng ký, tích hợp ServiceContainer (DI). |
| 5 | **Indirect Communication** | **Event Bus / Mediator** — Module giao tiếp qua pub/sub, không import |
| 6 | **Data Sovereignty** | Mỗi module sở hữu data riêng, không xâm phạm không gian module khác |
| 7 | **Middleware & Lifecycle** | **Gravity**: Auth, Log tác động mọi module. **Star Lifecycle**: Init/Shutdown an toàn |
| 8 | **Migration Path** | A module can become a separate service. The caller code can stay the same only if no business rule spans both modules ([why](#-research-law-kernel)) |

---

## 📁 Project Structure (Tất Cả Ngôn Ngữ Giống Nhau)

```
{language}/
├── core/                    ← Quy luật vật lý (bất biến)
│   ├── IModule              Interface mọi module tuân thủ
│   └── ModuleRegistry       Trung tâm đăng ký & dispatch
│
├── modules/                 ← Các nền văn minh (tự chứa)
│   ├── calculator/          Module tính toán
│   ├── greeter/             Module chào hỏi
│   ├── inventory/           🆕 Quản lý kho (Data Sovereignty)
│   ├── sales/               🆕 Đơn hàng (EventBus pub/sub)
│   └── notifier/            Lắng nghe events từ modules khác
│
├── shared/                  ← Không-thời gian (infrastructure)
│   └── ConsoleHelper        Output utilities
│
├── conformance/             🆕 Cross-language conformance tests
│
└── main / Program           ← Entry point + benchmark
```

**Thêm module mới = 1 folder + 1 dòng register. Zero changes to existing code.**

---

## 🚀 Quick Start

### C# (.NET 8)

```bash
cd csharp
dotnet run
```

### Go

```bash
cd go
go run .
```

### TypeScript (Node.js)

```bash
cd typescript
npm install
npx tsx src/index.ts
```

### Python (3.10+)

```bash
cd python
python main.py
```

---

## 🔍 Core Pattern Comparison

### IModule Interface

<table>
<tr><th>C#</th><th>Go</th></tr>
<tr>
<td>

```csharp
public interface IModule
{
    string Name { get; }
    string Description { get; }
    IReadOnlyList<string> Commands { get; }
    string Execute(string command, string[] args);
}
```

</td>
<td>

```go
type Module interface {
    Name() string
    Description() string
    Commands() []string
    Execute(command string, args []string) string
}
```

</td>
</tr>
<tr><th>TypeScript</th><th>Python</th></tr>
<tr>
<td>

```typescript
export interface IModule {
  readonly name: string;
  readonly description: string;
  readonly commands: readonly string[];
  execute(command: string, args: string[]): string;
}
```

</td>
<td>

```python
class IModule(ABC):
    @property
    @abstractmethod
    def name(self) -> str: ...
    @property
    @abstractmethod
    def description(self) -> str: ...
    @abstractmethod
    def execute(self, command: str,
                args: list[str]) -> str: ...
```

</td>
</tr>
</table>

### Module Registration (1 Line Each)

```csharp
// C#
registry.Register(new CalculatorModule());
registry.Register(new GreeterModule());
// Thêm module mới? → registry.Register(new YourModule());
```

```go
// Go
registry.Register(&calculator.CalculatorModule{})
registry.Register(&greeter.GreeterModule{})
```

```typescript
// TypeScript
registry.register(new CalculatorModule());
registry.register(new GreeterModule());
```

```python
# Python
registry.register(CalculatorModule())
registry.register(GreeterModule())
```

### Registry Dispatch (Zero Hard-Code)

```
registry.Dispatch("calculator", "add", ["10", "25"])
→ "10 + 25 = 35"

registry.Dispatch("greeter", "hello", ["Universe"])
→ "👋 Hello, Universe! Welcome to the Universe!"
```

---

## ⚡ Performance Benchmark

Each language runs a **5-phase benchmark** (1M iterations, 10K latency samples):

### Phase 1: Warmup
10,000 iterations to trigger JIT (C#, TypeScript) or warm caches.

### Phase 2: Throughput (1M dispatch operations)

| Scenario | C# .NET 8 | Go | TypeScript | Python |
|----------|:---------:|:--:|:----------:|:------:|
| calculator add | 1,778,151 | 2,266,552 | **17,493,925** | 760,352 |
| calculator mul | 2,200,668 | 2,307,587 | **10,177,154** | 710,044 |
| calculator div | 1,914,091 | 1,957,375 | **10,207,915** | 667,046 |
| greeter hello | **16,130,515** | 5,108,142 | 12,261,243 | 2,060,008 |
| greeter goodbye | 12,657,267 | 5,270,292 | **12,685,960** | 2,111,672 |

> **Bold** = fastest per scenario. TypeScript V8 JIT wins on compute-heavy (calculator).
> C# .NET 8 excels on string operations (greeter). Go is consistently ~2-5M ops/sec.

### Phase 3: Latency Distribution (P50/P95/P99)

| Language | Min (ns) | Avg (ns) | P50 (ns) | P95 (ns) | P99 (ns) |
|----------|:--------:|:--------:|:--------:|:--------:|:--------:|
| **C# .NET 8** | 400 | 456 | 400 | 500 | 900 |
| **Go** | <100 | 466 | <100 | <100 | <100 |
| **TypeScript** | 100 | 336 | 200 | 600 | 700 |
| **Python** | 1,300 | 1,489 | 1,400 | 1,800 | 2,200 |

> Latency per single dispatch call. All languages achieve **sub-microsecond** P50 (except Python ~1.4μs).

### Phase 4: Registry Scalability (2 → 100 modules)

| # Modules | C# ops/sec | Go ops/sec | TS ops/sec | Python ops/sec |
|:---------:|:----------:|:----------:|:----------:|:--------------:|
| 2 (base) | 2,541,638 | 2,271,000 | 20,924,004 | 769,000 |
| 10 | 2,541,638 | 2,299,500 | 20,924,004 | 766,285 |
| 40 | 2,568,132 | 2,153,960 | 20,111,013 | 768,650 |
| 70 | 2,567,591 | 2,216,002 | 18,835,939 | 755,403 |
| 100 | 2,525,864 | 2,157,650 | 16,084,928 | 740,616 |

> **Key insight**: O(1) dictionary/map lookup means **near-zero overhead** even at 100 modules.
> TypeScript shows slight degradation at 100 modules (~23%) while C#/Python stay flat.

### Phase 5: Memory (C# only)
- Registry with 1,000 modules: **~115 KB**
- Per-module overhead: **~118 bytes**

### Summary

| Metric | C# .NET 8 | Go | TypeScript | Python |
|--------|:---------:|:--:|:----------:|:------:|
| Peak throughput | 16M ops/s | 5.3M ops/s | **22M ops/s** | 2.1M ops/s |
| P50 latency | 400ns | <100ns | 200ns | 1,400ns |
| Scalability (100 mod) | ~0% overhead | ~5% | ~23% | ~4% |
| Relative | 🥈 | 🥉 | 🥇 | 4th |

---

## 🧪 Acceptance Test

### Test 1: Module Isolation
> **Xóa hoàn toàn 1 module folder → app vẫn build & chạy.**
> Nếu fail → còn coupling → cần refactor.

### Test 2: Zero Core Changes
> **Thêm module mới → không sửa code ở Core hay module khác.**
> Chỉ cần: 1 file module + 1 dòng register.

### Test 3: Consistent Behavior
> **Mọi ngôn ngữ cho cùng output** (trừ benchmark numbers).
> Chứng minh pattern là language-agnostic.

### Test 4: Conformance Suite 🆕
> **63 automated tests** across 4 languages verify behavioral parity.

```bash
# C# (18 tests)
cd csharp/tests && dotnet test --filter ConformanceTests

# Go (14 tests)
cd go && go test ./conformance/ -v

# Python (15 tests)
cd python && python -m unittest conformance.test_conformance -v

# TypeScript (16 tests)
cd typescript && npx tsx src/conformance/conformance.test.ts
```

| Language | Tests | Status |
|----------|:-----:|:------:|
| C# | 18 | ✅ Pass |
| Go | 14 | ✅ Pass |
| Python | 15 | ✅ Pass |
| TypeScript | 16 | ✅ Pass |

## 🏗️ Real-World Applications

Universe Architecture đã được áp dụng thành công trong:

| Project | Platform | Modules |
|---------|----------|:-------:|
| **[NetTool](https://github.com/kzxl/NetTool)** | WPF + Go | 11 network tools |
| **[XTranslate](https://github.com/kzxl/XTranslate)** | WPF .NET 8 | Translation engines, OCR |

### Adding a New Module (Real Example — NetTool)

```csharp
// 1. Create Modules/YourTool/YourTool.cs — implements ITool
// 2. Register in ShellViewModel.cs:
ToolRegistry.Register(new YourTool());
// Done! Tab appears automatically. Zero changes to other code.
```

---

## 📊 Pattern Comparison

| Feature | MVC | Plugin | Microservices | Universe Arch |
|---------|:---:|:------:|:-------------:|:------------:|
| Module independence | ⚠️ | ✅ | ✅ | ✅ |
| Zero-change extension | ❌ | ✅ | ✅ | ✅ |
| Single-process simplicity | ✅ | ✅ | ❌ | ✅ |
| Migration to microservice | ❌ | ⚠️ | ✅ | ⚠️ |
| Cross-platform consistency | ❌ | ❌ | ⚠️ | ✅ |
| Built-in acceptance test | ❌ | ❌ | ❌ | ✅ |
| Performance overhead | Low | Low | High | **Low** |

---

## 🧪 Research: Law Kernel

The v4.1 engine does not check what happens to a business rule when a module moves. The [Law Kernel](docs/specification/law-kernel.md) is a research draft that does. You declare the rules as data, and a checker decides whether a change of process, database, or interaction keeps them.

| Interaction | Use it when | Guarantee |
|---|---|---|
| `Call` | Both units share one process and one database | Strict |
| `Reserve` | The target can refuse, for example stock | Restored after a failure |
| `Outbox` | The target never refuses, for example a ledger entry | Restored after a failure |
| `Event` | Loss is acceptable | None |

**Status**: the prototype kills real processes to test each guarantee, and no admitted case broke its rule. The advantage over a careful modular monolith was one case of nine. UA does not claim to be a new general architecture.

[Specification](docs/specification/law-kernel.md) · [Experiments](docs/research/law-kernel-experiment.md) · [Comparison with other architectures](docs/research/architecture-comparison.md) · [Prototype](prototypes/law-kernel/README.md)

---

## 📚 Further Reading

Full documentation on the architecture principles, advanced patterns, and real-world mapping:

| 🇬🇧 English | 🇻🇳 Tiếng Việt |
|:---|:---|
| [Full Documentation](universe-plugin.md) | [Tài liệu đầy đủ](universe-plugin.vi.md) |

**Key sections:**
- [Core Principles](universe-plugin.md#2-eight-core-principles) — 8 principles mapped to universe metaphor
- [Platform Mapping](universe-plugin.md#3-platform-mapping) — WinForms, Web API, WPF, Go, React, PHP
- [Anti-Patterns](universe-plugin.md#4-anti-patterns--solutions) — How to detect and fix "black holes"
- [Fractal Universe](universe-plugin.md#95-fractal-universe--universe-within-universe) — Self-similar at every scale
- [Swappable Data Layer](universe-plugin.md#96-swappable-data-layer--change-fuel-without-redesigning-the-ship) — Infrastructure independence

---

## 📄 License

Apache License 2.0 — See [LICENSE](LICENSE) for details.

---

<p align="center">
  <strong>🌌 The Universe expands infinitely — so should your software.</strong>
</p>
