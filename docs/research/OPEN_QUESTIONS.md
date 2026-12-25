# Open Research Questions — Universe Architecture

This document tracks unresolved research problems, hypotheses under evaluation, and theoretical edge cases identified during the evolution of Universe Architecture.

---

## 1. Identity, Boundary & Unit Model

### RQ-01: What is the formal boundary between a Unit, a Module, and a Service?
- **Context**: The existing repo calls everything a "Module" (an in-memory class implementing `IModule`). The Master Prompt introduces "Unit" as the fundamental architectural entity.
- **Problem**: In distributed and multi-tenant systems, is a Unit a logical domain boundary, a physical deployment package, an active runtime instance, or an autonomous state owner?
- **Hypothesis**: A *Unit* is the sovereign boundary of responsibility and state authority. A *Module* is its language-specific packaging artifact. A *Service* is an active network-addressable execution host.
- **Status**: Open for formalization in Phase 2.

### RQ-02: Identity Persistence through Replacement and Split
- **Context**: If Unit `Inventory` is split into `RawMaterialsInventory` and `FinishedGoodsInventory`, or if an Inventory Unit written in C# is rewritten in Rust.
- **Problem**: How does the system guarantee caller compatibility, contract discovery, and historical state traceability?
- **Status**: Under research.

---

## 2. State Governance & Shared Infrastructure

### RQ-03: Shared Database Governance without Loss of Sovereignty
- **Context**: Real-world enterprise systems (ERP, MES) frequently operate on a single shared physical database (e.g. SQL Server, PostgreSQL) for cost, performance, and transactional reporting.
- **Problem**: Principle #6 says "Data Sovereignty: Modules must NEVER reference the database context of another module." How can Units share database infrastructure (same server, shared connection pools) without creating hidden table coupling?
- **Candidates**:
  1. Separate schemas (`sales.Orders`, `inventory.Stock`) with strict database-level user permissions.
  2. Transactional Outbox pattern implemented at the database level.
  3. Logical virtual data contexts managed by Runtime Policy.
- **Partial answer**: the Law Kernel gives each state one owner unit, and the runtime refuses other access, also in a shared store. Code that opens its own database connection is not covered.
- **Status**: Partly answered.

### RQ-04: Cross-Unit Consistency (The Order-Stock Dilemma)
- **Context**: In `csharp/Modules/Sales` and `Inventory`, Sales publishes `OrderCreatedEvent`, and Inventory attempts to deduct stock in an event handler. If stock is 0, the deduction fails silently.
- **Problem**: When is a local synchronous transaction acceptable, and when is an asynchronous coordinated Saga mandatory? What are the invariants for compensation?
- **Proposed answer**: [Law Kernel](../specification/law-kernel.md), section 5. A local transaction is acceptable if both units share one process and one store. If the target can refuse, use a reservation whose compensator never refuses. If the target never refuses, an outbox is sufficient.
- **Status**: Tested with a prototype. Not adopted (DEC-009).

---

## 3. Contracts & Universal Interaction

### RQ-05: Universal Hybrid Contract Representation
- **Context**: Developers need code-first ergonomics (strongly typed C# interfaces, TypeScript types, Go structs), but universal architecture requires language-agnostic interoperability (cross-process, cross-language).
- **Problem**: How to prevent divergence between code-first implementations and the language-neutral contract specification?
- **Candidates**:
  - Source generator / compiler plugin deriving JSON Schema / OpenAPI / ProtoBuf from code annotations.
  - Intermediate Definition Language (Universe IDL) with multi-language code generators.
- **Status**: Open.

### RQ-06: Error Semantics across Execution Levels
- **Context**: In direct execution (R0), errors are native exceptions or Result types (`Result<T, E>`). In HTTP/gRPC (R2/R3), errors are status codes or wire faults.
- **Problem**: How should error semantics be preserved across direct in-process calls and distributed network boundaries without primitive string encoding (e.g., avoid `"[403 FORBIDDEN] ..."` strings)?
- **Status**: Open.

---

## 4. Runtime & Concurrency

### RQ-07: Elimination of Sync-over-Async Blocking
- **Context**: Existing `ModuleRegistry.Dispatch` calls `.GetAwaiter().GetResult()` when middleware is present.
- **Problem**: This creates deadlocks in WPF/WinForms UI loops and synchronization contexts.
- **Hypothesis**: The core dispatch pipeline must be natively asynchronous (`ValueTask<T>` or async pipeline), while offering a dedicated synchronous adapter only when no asynchronous interceptors exist.
- **Status**: Open for runtime redesign.

### RQ-08: Multi-Level Concurrency & Reentrancy
- **Context**: In-process EventBus handlers currently execute synchronously on the caller's thread.
- **Problem**: If handler A calls dispatch on Unit B, which publishes event C, reentrancy deadlocks or stack overflows can occur.
- **Status**: Open.
