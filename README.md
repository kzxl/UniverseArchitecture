# 🌌 Universe Architecture

**English** | [Tiếng Việt](README.vi.md)

> The universe expands without breaking the laws of physics.
> Software can do the same: add a module without a change to the core or to the other modules.

Universe Architecture (UA) is a pattern for modular applications in one process. Each module implements one small interface and registers itself. The host sends commands to modules through a registry, and middleware applies shared rules to each command. This repository contains reference implementations in C#, Go, TypeScript, and Python.

## Status

UA is a reference implementation and a research project. **It is not production-ready.**

| Use | Suitable today? |
|---|---|
| Learn modules, registries, middleware, and events | Yes |
| Host for independent tools in one process, for example a desktop toolbox | Yes |
| Business system in which one rule spans several modules, for example an ERP | No. See [Known limits](#known-limits) |

## Concepts

| Universe | Software | Meaning |
|---|---|---|
| Laws of physics | Core interfaces | Small and stable. All modules obey them |
| Space-time | Shared infrastructure | The registry, the event bus, and utilities |
| Galaxy | Module category | A group of related modules |
| Star | Module | A self-contained unit |
| Gravity | Middleware | Applies to each command, and modules do not know about it |
| Black hole | Anti-pattern | A class that absorbs everything around it |

### The 8 core principles

| # | Principle | Description |
|:-:|---|---|
| 1 | Stable core, volatile modules | The core interfaces change rarely. Modules can be added, changed, or removed |
| 2 | Module independence | A module depends on the core, not on other modules |
| 3 | Contract first | All modules implement the same interface |
| 4 | Registry | Modules are registered, not hard-coded |
| 5 | Indirect communication | Modules use an event bus and do not call each other |
| 6 | Data sovereignty | Each module owns its data |
| 7 | Middleware and lifecycle | Middleware applies shared rules. Hooks start and stop modules safely |
| 8 | Migration path | A module can become a separate service. Its callers stay the same only if no business rule spans both sides |

The code enforces principles 3, 4, and 7. The other principles are conventions, and the reviewer must check them. [Full description](universe-plugin.md)

## Quick start

| Language | Requirement | Command |
|---|---|---|
| C# | .NET 8 | `cd csharp && dotnet run` |
| Go | Go 1.22 or later | `cd go && go run .` |
| TypeScript | Node.js | `cd typescript && npm install && npm start` |
| Python | Python 3.10 or later | `cd python && python main.py` |

Each demo shows the main features and then runs a benchmark.

## Add a module

1. Write one class that implements `IModule`:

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

2. Register the module and send it a command:

```csharp
var registry = new ModuleRegistry();
registry.Register(new ClockModule());

Console.WriteLine(registry.Dispatch("clock", "now", []));
```

No other file changes. The other languages use the same structure.

## Features

| Feature | C# | Go | TypeScript | Python |
|---|:-:|:-:|:-:|:-:|
| Module registry, event bus, lifecycle hooks | ✅ | ✅ | ✅ | ✅ |
| Middleware around each command | ✅ | ✅ | ✅ | ✅ |
| Middleware that can refuse a command | ✅ | ✅ | ✅ | ✅ |
| Nested registries, for example `hr.john` | ✅ | ❌ | ❌ | ❌ |
| Access control with claims, and event permissions | ✅ | ❌ | ❌ | ❌ |
| Workflows that resume after a crash and compensate after a failure | ✅ | ❌ | ❌ | ❌ |
| Async modules, dependency injection, plugins | ✅ | ❌ | ❌ | ❌ |

### Access control (C#)

A module that implements `ISecureModule` declares the claims that a caller needs. `AccessControlMiddleware` checks the policy of each module on the route. The host must set `context.Claims` in a middleware that runs before it. See the [security model](docs/architecture/en/security_model.md).

### Event permissions (C#)

```csharp
var sales = new SalesModule(registry.EventBusFor("sales"));
registry.Register(sales);
```

The policy of a module lists the events that it can publish and subscribe to. The bus from `EventBusFor` refuses all other events with a `ModulePermissionException`. `registry.EventBus` has no limits, so give it only to the host.

### Workflows (C#)

```csharp
var engine = new WorkflowEngine("workflow_state");
var state = await engine.RunAsync(new OrderWorkflow(), "ORD-1");
```

- The engine saves its state before each step. After a crash, call `RunAsync` again to continue from that step.
- The step that was active during the crash runs again, so **each step must be safe to repeat**.
- If a step fails, the engine compensates the steps in reverse order and returns `Failed`.
- A finished instance does not run again. Use a new instance id, or call `ClearState`.
- If the state file is damaged, the engine throws `InvalidDataException` and does not start again by itself.
- Simple payload values keep their type after a crash. Read other objects with `payload.Get<T>("key")`.

## Tests

| Suite | Command | Result |
|---|---|---|
| C#, including 20 conformance tests | `cd csharp/tests && dotnet test` | 124 passed |
| Go conformance | `cd go && go test ./...` | 17 passed |
| TypeScript conformance | `cd typescript && npx tsx src/conformance/conformance.test.ts` | 27 checks passed |
| Python conformance | `cd python && python -m unittest conformance.test_conformance` | 18 passed |

The conformance suites follow [`conformance/spec.yaml`](conformance/spec.yaml), but each suite is a separate copy. The repository has no CI yet.

Use these checks for your own modules:

1. **Isolation**: remove one module. The application still builds and runs.
2. **No core changes**: add one module. No file of the core or of another module changes.

## Performance

One run on 2026-12-25 with an Intel Core i5-10400 and Windows 10, in commands per second:

| Scenario | C# (.NET 8) | Go 1.26 | TypeScript (Node.js 26) | Python 3.12 |
|---|--:|--:|--:|--:|
| `calculator add`, no middleware | 1,501,685 | 2,231,475 | 21,415,019 | 762,191 |
| `greeter hello`, no middleware | 9,551,929 | 5,352,832 | 13,918,601 | 1,542,404 |

These numbers include the work of the module, and they change from run to run. In C#, two middleware reduce the rate of `calculator add` to about 900,000 per second. The cost of a command is usually much smaller than the cost of a database or network call.

## Known limits

- **Text contract**: commands and results are strings. A caller must read the text to know whether a command failed.
- **Rules across modules**: an event does not guarantee that the other module did its work. In C#, the Sales and Inventory demo reserves stock before it accepts an order. The other languages do not connect these two modules.
- **Data**: the demo modules keep their data in memory.
- **Trust**: access control and event permissions find mistakes in modules that you trust. They do not isolate a hostile module, because all modules share one process.
- **Workflows**: the engine refuses two parallel runs of the same instance only in one process.
- **Distribution**: the RabbitMQ adapter is a stub. It does not send messages.
- **.NET 8**: vendor support ended on 2026-11-10. The move to .NET 10 is on the [roadmap](ROADMAP.md).

## Research: Law Kernel

The engine does not know what happens to a business rule when a module moves. The [Law Kernel](docs/specification/law-kernel.md) is a research draft that does. You declare the rules as data, and a checker decides whether a change of process, database, or interaction keeps them.

| Interaction | Use it when | Guarantee |
|---|---|---|
| `Call` | Both units share one process and one database | Strict |
| `Reserve` | The target can refuse, for example stock | Restored after a failure |
| `Outbox` | The target never refuses, for example a ledger entry | Restored after a failure |
| `Event` | Loss is acceptable | None |

The prototype kills real processes to test each guarantee, and no admitted case broke its rule. The advantage over a careful modular monolith was one case of nine. The engine does not use the Law Kernel, and UA does not claim to be a new general architecture.

[Specification](docs/specification/law-kernel.md) · [Experiments](docs/research/law-kernel-experiment.md) · [Comparison with other architectures](docs/research/architecture-comparison.md) · [Prototype](prototypes/law-kernel/README.md)

## Repository structure

```
csharp/  go/  python/  typescript/   Reference implementations
  core/                              Interfaces, registry, event bus, middleware
  modules/                           calculator, greeter, notifier, sales, inventory
conformance/                         Behavior that all languages share
docs/                                Architecture, decisions, specification, research
prototypes/law-kernel/               Research prototype (.NET 10)
```

## Documentation

| Topic | English | Tiếng Việt |
|---|---|---|
| Principles, patterns, and platform mapping | [Read](universe-plugin.md) | [Đọc](universe-plugin.vi.md) |
| Architecture decisions | [Read](docs/architecture/en/adr_records.md) | [Đọc](docs/architecture/vi/adr_records.md) |
| Security model | [Read](docs/architecture/en/security_model.md) | [Đọc](docs/architecture/vi/security_model.md) |
| Deployment and scaling | [Read](docs/architecture/en/deployment_topology.md) | [Đọc](docs/architecture/vi/deployment_topology.md) |
| Package layers | [Read](docs/architecture/en/package_layering.md) | [Đọc](docs/architecture/vi/package_layering.md) |
| Benchmark report (v3.0) | [Read](docs/architecture/en/benchmark_report.md) | [Đọc](docs/architecture/vi/benchmark_report.md) |
| Proposal: modern SaaS pillars (v5.0) | [Read](universe-modern-pillars.md) | [Đọc](universe-modern-pillars.vi.md) |

Some of these documents are older than this README. If they differ, this README is correct. See also the [changelog](CHANGELOG.md) and the [roadmap](ROADMAP.md).

## Projects that use the pattern

- [NetTool](https://github.com/kzxl/NetTool): network diagnostics and API testing (WPF and Go)
- [XTranslate](https://github.com/kzxl/XTranslate): desktop translation (WPF)

## License

[Apache License 2.0](LICENSE)
