# Changelog

All notable changes to the Universe Architecture project will be documented in this file.

## [Unreleased]

### Added
- **Law Kernel (research draft 0.4, not adopted)**: specification with five laws, four interactions (`Call`, `Event`, `Outbox`, `Reserve`), and runtime obligations R1 to R15 (`docs/specification/law-kernel.md`).
- **Prototype** in `prototypes/law-kernel` (.NET 10, SQLite): checker, runtime, conventional baseline, and a lab that kills real processes.
- **Experiment report and architecture comparison** in `docs/research/`.
- **DEC-009** (Proposed) in the decision index.

### Changed
- **Migration claim corrected** in `README.md` and `deployment_topology.md` (EN/VI): a module can move without a change of its callers only if no business rule spans both sides.

### Notes
- The v4.1 engine and its public API are unchanged.

## [5.0.0-proposal] - 2026-05-31

### Added
- **Modern SaaS Pillars** (`universe-modern-pillars.md` + `.vi.md`): six additive philosophy pillars (9.7-9.12) that extend the 8 Core Principles without modifying them, taking the architecture from "well-organized code" to "production SaaS":
  - **9.7 Identity & Trust Fabric** ("Dark Matter") — authenticate once at the edge, authorize via immutable claims; modules never authenticate.
  - **9.8 Multi-Tenant Universes** ("Parallel Universes") — one core, many isolated data realities; Data Sovereignty extended per-tenant with swappable isolation (row/schema/db).
  - **9.9 Living Schema** ("Nucleosynthesis") — schema as runtime data, not code; generic CRUD + reporting engine driven by mutable metadata (no redeploy to add entity/field).
  - **9.10 Observability** ("Cosmic Background Radiation") — metrics/traces/logs emitted passively from the Gravity layer; correlation id across nested dispatch.
  - **9.11 Contract Evolution** ("Redshift") — expand/contract, tolerant reader, side-by-side versioning so old callers never break.
  - **9.12 Resilience & Idempotency** ("Conservation Laws") — idempotency keys, retry with backoff, circuit breaker, graceful degradation.
- **Mapping table** showing each new pillar stands on existing Core Principles and reuses existing plumbing (context, Gravity, registry).
- **PHP reference implementation** notes linking each pillar to a working artifact (JWT AuthManager/Middleware, tenant-scoped repository, live SchemaManager + ResourceController + ReportEngine).

### Notes
- Purely additive and backward-compatible: removing any pillar leaves the 8 Core Principles intact and the system still builds (the architecture's own acceptance test, applied to itself).

## [4.1.0] - 2026-11-02

### Added
- **IModuleDispatcher Interface**: Decoupled dispatch abstraction from concrete `ModuleRegistry`.
- **Structured ModuleContext**: Added `StatusCode`, `IsSuccess`, `Exception`, and `CorrelationId` fields to `ModuleContext` while preserving backward-compatible string result output.
- **First-Principles Research Documentation**: Established `AGENT_STATE.md`, `docs/decisions/DECISION_INDEX.md`, `docs/research/OPEN_QUESTIONS.md`, `docs/research/gap-analysis.md`, and `docs/research/repository-audit.md`.

### Optimized
- **Zero-Allocation EventBus**: Implemented Copy-on-Write snapshot arrays and `ConcurrentDictionary` in `EventBus`, achieving over 12,000,000 ops/sec with zero heap allocations per publish.
- **Thread-Safe ServiceContainer**: Added `ConcurrentDictionary` and double-checked locking for singletons, with recursive constructor injection resolution.
- **Deadlock Safeguard in Registry**: Added automatic `SynchronizationContext` detection and ThreadPool dispatch in `ModuleRegistry.Dispatch()` to prevent UI freezes on WinForms/WPF threads, alongside `.ConfigureAwait(false)` pipeline hardening.

### Fixed
- **CalculatorModule Parsing**: Fixed command validation order so unknown commands return expected error before parameter length check (49/49 unit tests pass).
- **Compiler Warnings**: Resolved CS4014 in `PluginWatcher` and CS0414 in `NotifierModule`.

## [4.0.0] - 2026-03-27

### Added
- **Hot-Reload Plugin System**: `PluginLoader` (isolated `AssemblyLoadContext`), `PluginWatcher` (auto-detect DLL via `FileSystemWatcher`), `LoadPlugin()`/`UnloadPlugin()` on `ModuleRegistry`.
- **Temporal Workflows (Saga Pattern)**: `IWorkflowModule`, `WorkflowEngine` with JSON checkpoint persistence, resume after crash, and backward compensation (rollback).
- **Package Layering Guide**: Documentation clarifying that Monolith projects only need `Universe.Core`; `Workflows`, `Plugins`, `Distributed` layers are fully opt-in.
- **SamplePlugin**: External `WeatherModule` DLL demonstrating hot-reload capability.
- **OrderWorkflow**: Demo workflow (CreateOrder → ChargePayment → ShipItem) with Saga compensation.

### Changed
- `ModuleRegistry` now supports `UnregisterAsync()` for graceful module removal with lifecycle hooks.
- `RabbitMqEventBusAdapter` updated to match full `IEventBus` interface (`Subscribe`/`Unsubscribe`).
- `.csproj` restructured to exclude `Plugins/` and `tests/` subdirectories from main compilation.

## [3.0.0] - 2026-03-26

### Added
- **Event Bus (`IEventBus`)**: Implement in-process Pub/Sub for indirect module communication (Principle #5).
- **Service Container (`IServiceContainer`)**: Added lightweight Dependency Injection container embedded into the Registry.
- **Middleware Pipeline (`IMiddleware`)**: Implemented Chain of Responsibility pattern for cross-cutting aspect injection (Logging, Timing, ErrorHandling).
- **Module Lifecycle (`IModuleLifecycle`)**: Standardized hooks (`OnInitializing`, `OnInitialized`, `OnShuttingDown`, `OnShutdown`) for graceful resource management.
- **Async Execution**: Support for `IAsyncModule` providing asynchronous task execution natively.
- **Nested Registries (Fractal Universe)**: Added `INestedModule` allowing modules to contain their own sub-registries for massive scaling.
- **Sandboxing & ACL**: Implemented `ISecureModule` and `AccessControlMiddleware` to secure command dispatching.
- **Enterprise Documentation**: Added Architecture Decision Records (ADR), Security Model, Scaling Topology, and deep Benchmark Reports.
- **Multi-language Support**: Upgraded Go, TypeScript, and Python implementations to reach parity with v3 C# conceptual models.

### Changed
- `ModuleRegistry` routing algorithm rewritten to support `.` namespace parsing (e.g., `hr.employee.salary`).
- Replaced traditional monolithic `Execute` with pipeline-wrapped interceptors.
- Major updates to `universe-plugin.md` and `universe-plugin.vi.md` adding new principles mapping.
