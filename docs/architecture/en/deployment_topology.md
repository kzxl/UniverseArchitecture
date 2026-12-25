# Scaling & Deployment Topology
**Project**: Universe Architecture v3.0

This guide explains how to structure deployments stretching from initial Monolithic states up to vast Microservices limits.

## Level 1: The Monolith (Initial State)
Start with everything compiled into a single executable app. Avoid microservices.
- **Mechanism**: `ModuleRegistry` handles in-process direct dispatching. EventBus stores queues in RAM.
- **Benefits**: Zero network latency. Developer-friendly breakpoints. Simple transactional scope.

## Level 2: Nested Universe (Moderate Scale)
System reaches >100 distinct functions. Flat naming collapses.
- Group logic via **SubRegistries** (`admin.reports`, `admin.users`).
- **Data Sovereignty Rule**: Strictly partition SQL databases per group (File-group, Schemas, or separated physical databases).

## Level 3: Micro-Galaxies (Distributed Microservices)
A Module group, like `Reporting`, consumes enormous CPU, needing its own independent server.
- **Action**:
  - Extract the `ReportingModule` folder into a new WebAPI app.
  - In the original App, create a `ReportingProxyModule` implementing the exact same `"reports"` interface name.
  - The Proxy intercepts dispatches and fires them off via gRPC or HTTP to the new API.
  - Swap the `IEventBus` out for a `RabbitMqEventBusAdapter`.
- **Result**: The core system believes `"reports"` is still local, so the caller code does not change.

> **Limit**: this is safe only if no business rule spans both sides, as with a read-only `Reporting` module. If a rule spans both sides, for example "each order removes stock", a proxy or a message broker does not keep the rule. In the [Law Kernel experiments](../../research/law-kernel-experiment.md), this move lost stock without a crash. Use a reservation with compensation, or a transactional outbox if the target never refuses.
