# Decision Index — Universe Architecture

This document tracks all formal architectural and research decisions made across the lifecycle of the Universe Architecture project.

---

## Historical Decisions (v3.0 / v4.0 Legacy)

| ID | Title | Status | Summary | Scope |
| :--- | :--- | :--- | :--- | :--- |
| **ADR-001** | Module Registry vs Hard-coded Routes | **Superseded in Part** | Adopted dynamic dictionary lookup for module discovery. Requires evolution to handle typed capabilities and multi-level runtimes. | Core Runtime |
| **ADR-002** | In-Process EventBus for Decoupling | **Under Redesign** | In-process pub/sub delegate dispatch. Abused for transactional workflows; needs strict boundary between notification and state coordination. | Core Runtime |
| **ADR-003** | Fractal Universe (Nested Registries) | **Accepted** | Allows hierarchical sub-registries (`hr.salary`). Concrete type coupling in `INestedModule` needs abstraction. | Core Pattern |
| **ADR-004** | Gravity Middleware Pipeline | **Accepted** | Chain of Responsibility for cross-cutting aspects (Logging, Timing, Access Control). Needs typed context evolution. | Core Runtime |

---

## First-Principles Evolution Decisions (v5.0+ Master Research)

| ID | Title | Status | Decision Summary | Date |
| :--- | :--- | :--- | :--- | :--- |
| **DEC-001** | Historical Baseline Preservation | **Approved** | Existing C#, Go, Python, and TypeScript ports remain unchanged during Phase 1 audit to preserve test reproducibility. | 2026-11-02 |
| **DEC-002** | Separation of Spec from Implementation | **Approved** | The Universe Architecture Specification must be strictly language-agnostic and distinct from any particular C# or Go SDK implementation. | 2026-11-02 |
| **DEC-003** | Universal Scope & Autonomy Model | **Approved** | Units do not require physical microservice isolation. Adopt Contextual Autonomy (A0 Embedded to A3 Isolated) and Multi-Level Runtime (R0 Direct to R3 Distributed). | 2026-11-02 |
| **DEC-004** | Deprecation of String-Only Contract | **Approved** | Deprecate `string Execute(string, string[])` as the primary architectural primitive. Introduce the Hybrid Typed Contract model. | 2026-11-02 |
| **DEC-005** | Transactional Coordination vs Pub/Sub | **Approved** | Forbid relying on pure fire-and-forget events for operations requiring transactional state consistency across Units. Introduce explicit Flows/Sagas. | 2026-11-02 |
| **DEC-006** | In-Place Hardening (v4.1 Hardened Engine) | **Implemented** | Applied zero-breaking performance and structural upgrades: zero-allocation EventBus snapshot array (12M ops/s), thread-safe DI container, deadlock-safe Dispatch runner, and extended ModuleContext. | 2026-11-02 |
| **DEC-009** | Law Kernel as the Core of a Distinct UA Style | **Proposed** | Five laws: declaration, inheritance, fidelity, preservation, evidence. Experiment 2 met no stop criterion, but the advantage over a careful modular monolith is one case of nine. Experiment 3 added a transactional outbox (version 0.3). Experiment 4 closed the gap of omitted work for states, but not for amounts (version 0.4). See [`law-kernel.md`](../specification/law-kernel.md), [`law-kernel-experiment.md`](../research/law-kernel-experiment.md), and [`architecture-comparison.md`](../research/architecture-comparison.md). | 2026-12-25 |

---

## Future Decisions to Formalize
- **DEC-010**: State Governance Model for Shared Databases (Schema isolation vs Table ownership vs Outbox).
- **DEC-007**: Universal IDL and Code-First Schema Generation specification.
- **DEC-008**: Conformance Profile definitions (UA-Core, UA-Managed, UA-Distributed, UA-Extended). The Law Kernel draft, section 6.3, proposes the first three.
