# Universe Architecture - Modern SaaS Pillars (v5.0 Proposal)

> The universe is more than galaxies and gravity. It also has dark matter that
> binds it, parallel universes that never touch, and conservation laws that
> survive any collision. These forces were always there - we just needed
> bigger instruments to name them.
>
> Applied to software: the 8 Core Principles organize code. These 6 additional
> pillars make that organized code survive as a real, multi-tenant, production
> SaaS - without violating a single existing principle.

VI: [Phien ban Tieng Viet](universe-modern-pillars.vi.md)

---

## Why a Companion Document (Not a Core Edit)

Universe Architecture's first law is **#1 Core Stable - Modules Volatile**. So
this document does not rewrite the 8 principles. It **extends** them, exactly
the way you add a module: zero changes to the core, additive only.

The 8 Core Principles answer *"how is code organized and decoupled?"*. They are
complete for that question. But a modern SaaS must also answer six more:

| # | Question a modern SaaS must answer | Pillar | Metaphor |
|:-:|------------------------------------|--------|----------|
| 9.7 | Who is the caller, and what may they touch? | **Identity & Trust Fabric** | Dark Matter |
| 9.8 | How do many customers share one universe safely? | **Multi-Tenant Universes** | Parallel Universes |
| 9.9 | Can the data shape change without a redeploy? | **Living Schema** | Nucleosynthesis |
| 9.10 | Is the system healthy right now, and why? | **Observability** | Cosmic Background Radiation |
| 9.11 | How does a contract evolve without breaking callers? | **Contract Evolution** | Redshift |
| 9.12 | What happens when a call fails or repeats? | **Resilience & Idempotency** | Conservation Laws |

Each pillar follows the canonical UA shape: **Metaphor -> Principle -> Contract
-> Anti-pattern -> Acceptance Test -> Origin**, so it slots straight into the
existing mental model.

---

## 9.7 Identity & Trust Fabric - "Dark Matter"

> Dark matter is invisible, yet it holds every galaxy together. You never see
> it directly - you only see its effect on everything else.
> Identity is the dark matter of software: every request carries it, no module
> sees it being checked, yet it shapes what each module is allowed to do.

Principle #7 already gives us Gravity (middleware) and #6 gives Data
Sovereignty. The missing piece is **who** the caller is and **what claims**
they hold. UA v3 introduced `ISecureModule` + an ACL middleware at the code
level, but the *philosophy* never named Identity as a first-class force.

### Principle

> **Identity is established once, at the edge, and travels as immutable claims.
> Modules authorize against claims; they never authenticate.**

- **Authentication** (who are you?) happens exactly once, in a Gravity-layer
  middleware - never inside a module.
- **Authorization** (may you do this?) is a pure function of the caller's claims
  and the resource's policy. A module asks "does the context carry claim X?",
  it does not call an auth server.
- Claims flow through the same `ModuleContext.Claims` the spec already defines -
  so this pillar reuses existing plumbing rather than adding new.

### Contract

```text
AuthMiddleware (Gravity)        -> verifies token, attaches Claims to context
IPolicy { evaluate(claims, resource, action): bool }
ModuleContext.Claims            -> the only thing modules read
```

```csharp
// Edge: authenticate ONCE
registry.AddMiddleware(new AuthenticationMiddleware(tokenVerifier));

// Module: authorize against claims, never re-authenticate
if (!context.Claims.Contains("rentals:write"))
    throw new ModulePermissionException("rentals", "write", "rental");
```

### Anti-pattern -> Solution

| Anti-pattern | Universe Solution |
|--------------|-------------------|
| Each module parses the JWT / calls the auth service | Authenticate once at the edge, pass claims |
| `if (user.IsAdmin)` hard-coded in business logic | Policy evaluated against claims |
| Frontend decides "isAdmin" and backend trusts it | Trust only server-verified, signed claims |
| Secret key hard-coded in source | Inject secret from config/env (rotatable) |

### Acceptance Test

> **Remove the AuthMiddleware -> every module still executes** (it just runs
> unauthenticated in a dev harness). If a module breaks because it called the
> auth system directly, identity leaked into the module - refactor.

### Origin

Zero-Trust Architecture (NIST 800-207), Token-based identity (OAuth2/OIDC),
Claims-based authorization (.NET / SAML).

---

## 9.8 Multi-Tenant Universes - "Parallel Universes"

> The multiverse hypothesis: countless universes run side by side under the same
> laws of physics, but matter never leaks between them. An event in one universe
> cannot be observed in another.
> A SaaS is a multiverse: many customers (tenants) run on one deployment, under
> one codebase, but no tenant can ever observe another tenant's data.

Section 9.4 (Universe Topology) covers multiple *clients* viewing one core.
That is a different axis. Multi-tenancy is about multiple *isolated data
realities* sharing one running core. This is the single most common gap when an
"app" becomes a "SaaS".

### Principle

> **One core, many isolated realities. Tenant identity is part of the Gravity
> layer, and Data Sovereignty (#6) extends from "per-module" to
> "per-module-per-tenant".**

- The active tenant is resolved once (subdomain, header, or claim) in a Gravity
  middleware and placed on the context - modules never parse it.
- Every data access is implicitly scoped by tenant. A repository for tenant A
  physically cannot return tenant B's rows.
- Isolation strategy is **swappable** (per 9.6): row-scoped, schema-per-tenant,
  or database-per-tenant - the module code is identical in all three.

### Contract

```text
TenantContext { tenantId, plan, limits }
TenantMiddleware (Gravity)  -> resolves tenant, attaches to context
RepositoryFactory.for(tenant, entity) -> returns a tenant-scoped repository
```

```text
Isolation strategies (swap without touching modules):
  Row-scoped       data/{tenant}__{entity}.json   |  shared table + tenant_id
  Schema-per-tenant {tenant}/{entity}              |  one schema each
  DB-per-tenant     {tenant}.db                    |  hard isolation, premium tier
```

### Anti-pattern -> Solution

| Anti-pattern | Universe Solution |
|--------------|-------------------|
| `WHERE tenant_id = ?` copy-pasted in every query | Tenant scoping enforced by the repository factory |
| Tenant id passed as a normal function argument everywhere | Tenant lives on the context (Gravity), resolved once |
| One global cache shared across tenants | Cache keys namespaced by tenant |
| "We'll add multi-tenancy later" | Resolve tenant at the edge from day one (no-op for single-tenant) |

### Acceptance Test

> **Seed two tenants, write a record as tenant A, query everything as tenant B
> -> zero rows from A.** If any cross-tenant row appears, sovereignty is
> violated at the tenant boundary.

### Origin

Multi-Tenant Data Architecture (Microsoft patterns), Bounded Context per tenant
(DDD), Cell-Based Architecture (AWS).

---

## 9.9 Living Schema - "Nucleosynthesis"

> Stars forge new elements at runtime. The periodic table was not fixed at the
> Big Bang - hydrogen fused into helium, carbon, iron, over time. The universe
> grows new *kinds* of matter while running.
> Software data shapes should do the same: a SaaS must let users forge new
> entities and fields at runtime, without a developer and without a redeploy.

Section 9.6 (Swappable Data Layer) lets you change *where* data lives. But it
still assumes the *shape* of data is code, fixed at compile time. A real CRM /
SaaS lets the customer add a field ("deposit", "ribbon color") from the web.
This pillar names that capability.

### Principle

> **Schema is data, not code. A module declares a seed shape; the shape then
> becomes mutable metadata that drives a generic engine. Adding an entity or
> field is a data operation, not a deployment.**

- A theme/module ships a **seed schema**; on first boot it is copied into a
  live, editable store.
- A **generic engine** reads that metadata to provide CRUD, validation, search,
  and reporting for *any* declared entity - zero per-entity code.
- The storage stays schemaless (per 9.6); the metadata enforces the contract.
  Validation is derived from field definitions, not hand-written per type.

### Contract

```text
SchemaManager  { addEntity, addField, updateField, removeField }  // live, runtime
Validator      { validate(fields, input): coerced | errors }       // metadata-driven
ResourceController /api/data/{entity}   // one generic CRUD for all entities
ReportEngine       /api/reports/run     // user-defined groupBy + aggregates
```

```text
Declare a field over the web  ->  instantly get:
   - REST CRUD at /api/data/{entity}
   - typed validation (required, select options, defaults)
   - filter / search / sort / paginate
   - it becomes reportable (sum/avg/count/group-by)
No code. No redeploy.
```

### Anti-pattern -> Solution

| Anti-pattern | Universe Solution |
|--------------|-------------------|
| New field => ALTER TABLE + migration + redeploy | Add field via metadata at runtime |
| One controller written per entity (copy-paste CRUD) | One generic engine driven by schema |
| Validation rules hard-coded per type | Validation derived from field definitions |
| Reports hard-coded; new report = new code | User-defined report definitions (data, not code) |

### Acceptance Test

> **Add a brand-new entity with three fields over the API, then create, query,
> and report on it - without editing or redeploying any code.** If you had to
> touch code, schema is still trapped in the compiled layer.

### Origin

Metadata-Driven Architecture (Salesforce platform), EAV / Schema-on-Read, Open
Data Protocol (OData), No-Code/Low-Code platform patterns.

---

## 9.10 Observability - "Cosmic Background Radiation"

> The cosmic microwave background is the faint afterglow of the Big Bang -
> radiation reaching us from every direction. By measuring it, cosmologists
> reconstruct the entire history and health of the universe.
> Every dispatch in your system emits a faint signal. Capture those signals and
> you can reconstruct exactly what the system did, how fast, and where it hurt.

Principle #7 gives a Logging middleware as an *example*. But observability is
not "a log line" - it is a named, first-class concern with three signals:
**metrics, traces, logs**. UA's philosophy mentions Fitness Functions (9.1) for
*build-time* health; this pillar covers *run-time* health.

### Principle

> **Every dispatch is observable by default, emitted from the Gravity layer, and
> a module never logs its own cross-cutting telemetry. Observation must never
> alter behavior.**

- The three signals ride the existing middleware pipeline:
  - **Metrics** - counts, latency histograms per module/command.
  - **Traces** - a correlation id flows on the context through nested dispatch
    (pairs naturally with Fractal Universe 9.5 and `INestedModule`).
  - **Logs** - structured, one event per dispatch, with the correlation id.
- A `/health` and `/metrics` surface is part of the core, not bolted on.
- Telemetry is **passive**: removing it changes nothing but visibility.

### Contract

```text
ObservabilityMiddleware (Gravity) -> timer + counter + correlation id
ModuleContext.Items["traceId"]    -> propagated across nested dispatch
IMetricsSink { increment, observe }   // swappable: console, Prometheus, OTel
/health   -> liveness + active modules
/metrics  -> throughput, p50/p95/p99 latency per module
```

### Anti-pattern -> Solution

| Anti-pattern | Universe Solution |
|--------------|-------------------|
| `Console.WriteLine` scattered in business logic | Structured telemetry in the Gravity layer |
| No correlation id; logs can't be tied to one request | Trace id on context, propagated through nesting |
| Logging changes behavior (throws, mutates) | Observation is passive and side-effect free |
| Health = "does the port answer" | Health = liveness + module/plugin registry state |

### Acceptance Test

> **Disable the ObservabilityMiddleware -> behavior is byte-for-byte identical,
> only visibility is lost.** And: **one request through three nested modules
> shares one trace id.** If output changes, telemetry leaked into logic.

### Origin

Three Pillars of Observability (metrics/traces/logs), OpenTelemetry, the RED
method (Rate/Errors/Duration), Google SRE Golden Signals.

---

## 9.11 Contract Evolution - "Redshift"

> Distant galaxies redshift as space stretches between us. The light still
> arrives and is still readable - its wavelength simply shifted. The universe
> expands without anything snapping.
> Contracts must redshift the same way: they stretch and evolve over years, yet
> a caller written long ago still gets a readable answer.

Principle #1 declares "Core Stable". But "stable" cannot mean "frozen forever" -
a living SaaS adds fields and commands constantly. The missing guidance is
*how* a contract evolves so old callers never break. This pillar supplies the
rules.

### Principle

> **Contracts evolve by addition, never by mutation. Old shapes remain valid;
> new shapes are opt-in. Breaking changes require a new named version that runs
> beside the old one - never in place of it.**

- **Expand, then contract**: add the new field/command first, migrate callers,
  remove the old only after a deprecation window.
- **Tolerant reader**: a module ignores fields it does not understand instead of
  rejecting the payload.
- **Versioned surface**: when a true break is unavoidable, expose `v2` alongside
  `v1`; the registry can route both (this is exactly what `.` namespace routing
  already enables, e.g. `billing.v2.invoice`).
- Defaults fill the gap for fields a new schema added but old records lack.

### Contract

```text
Additive change  -> same version, optional field with default
Breaking change  -> new version module, old kept until sunset
Tolerant reader  -> unknown fields ignored, never rejected
Deprecation      -> mark -> warn (telemetry) -> sunset, on a published timeline
```

```text
Lifecycle of a field:
  added (optional, default) -> adopted -> required (new writers) -> ... 
  old readers never saw it, never broke.
```

### Anti-pattern -> Solution

| Anti-pattern | Universe Solution |
|--------------|-------------------|
| Rename/remove a field in place | Add new, deprecate old, sunset later |
| Strict reader rejects unknown fields | Tolerant reader ignores them |
| One endpoint mutated, all clients break at once | Side-by-side `v1`/`v2`, route both |
| "Stable" interpreted as "never changes" | Stable = backward-compatible evolution |

### Acceptance Test

> **Run last release's client against this release's API -> it still works.**
> And: **feed an extra unknown field to a module -> it accepts and ignores it.**
> If either fails, the contract mutated instead of expanding.

### Origin

Robustness Principle (Postel's Law), Expand/Contract (Parallel Change, Fowler),
Consumer-Driven Contracts, Semantic Versioning, API Evolution (Protobuf field
rules).

---

## 9.12 Resilience & Idempotency - "Conservation Laws"

> No matter how violent the collision, the universe conserves energy and
> momentum. Nothing is created or destroyed twice; totals always balance.
> A distributed system needs the same guarantee: a request retried after a
> timeout must not charge the customer twice. Totals must balance even when the
> network lies.

UA v4 added Saga/Workflow for *long-running* transactions. But the everyday
case - a single call that times out and gets retried - has no named guidance.
The Level 3 communication tier (Message Queue, 9.6/Section 7) makes
at-least-once delivery the norm, which makes idempotency mandatory.

### Principle

> **A write carries an idempotency key; repeating it is a no-op that returns the
> original result. Calls across boundaries assume failure: they retry with
> backoff, fail fast with a circuit breaker, and degrade gracefully.**

- **Idempotency**: a client-supplied key dedupes retries. The same key always
  yields the same effect and the same response.
- **Retry with backoff + jitter**: transient failures are retried, not
  surfaced - but only for idempotent operations.
- **Circuit breaker**: a failing downstream is isolated quickly so one sick
  module cannot collapse the universe (the opposite of a "black hole").
- **Graceful degradation**: when a non-critical dependency is down, return a
  reduced answer, not an error.

### Contract

```text
Idempotency-Key header     -> dedupe store: key -> stored result
RetryPolicy { attempts, backoff, jitter, retryOn }
CircuitBreaker { closed -> open -> half-open }
Fallback(value)            -> degrade instead of fail
```

```text
Retry is safe ONLY for idempotent operations:
  GET / PUT / DELETE  -> naturally idempotent
  POST (create)       -> needs an Idempotency-Key to be safe to retry
```

### Anti-pattern -> Solution

| Anti-pattern | Universe Solution |
|--------------|-------------------|
| Retry a non-idempotent POST -> double charge | Idempotency key dedupes the retry |
| Infinite retry hammering a dead service | Circuit breaker opens, fails fast |
| One slow dependency freezes every request | Timeout + breaker isolates it |
| Any dependency error => whole request 500s | Graceful fallback for non-critical paths |

### Acceptance Test

> **Send the same create twice with one idempotency key -> exactly one record,
> identical response both times.** And: **point a module at a dead dependency ->
> it fails fast (breaker open), it does not hang.** If a double record appears
> or the request hangs, resilience is missing.

### Origin

Idempotency keys (Stripe API), Stability Patterns - Circuit Breaker / Bulkhead /
Timeout (Michael Nygard, "Release It!"), Exponential Backoff with Jitter (AWS),
Graceful Degradation (SRE).

---

## How These Map Onto the Existing 8 Principles

These pillars do not float free - each one **stands on** a Core Principle and
**reuses existing plumbing** (the context, the Gravity layer, the registry):

| Modern Pillar | Built upon | Reuses |
|---------------|-----------|--------|
| 9.7 Identity | #7 Gravity, #6 Sovereignty | `ModuleContext.Claims`, `ISecureModule` |
| 9.8 Multi-Tenant | #6 Sovereignty, #7 Gravity | context, repository factory |
| 9.9 Living Schema | #6 Sovereignty, 9.6 Swappable Data | data layer, validation |
| 9.10 Observability | #7 Gravity, 9.1 Fitness, 9.5 Fractal | middleware pipeline, context |
| 9.11 Contract Evolution | #1 Core Stable, #3 Contract-First | `.` namespace routing, registry |
| 9.12 Resilience | #5 Indirect Comms, #8 Migration | event bus, Level 3 queue tier |

**The test of a good extension:** removing any pillar leaves the 8 Core
Principles fully intact, and the system still builds. That is the same
acceptance test the architecture applies to a module - applied to itself.

---

## Reference Implementation

These six pillars are not theory. Every one has a working reference in PHP
(Slim + a metadata-driven core):

| Pillar | Reference artifact |
|--------|-------------------|
| 9.7 Identity | JWT `AuthManager` + `AuthMiddleware`, claims on request |
| 9.8 Multi-Tenant | tenant-scoped repository factory (row/schema/db swappable) |
| 9.9 Living Schema | live `SchemaManager` + generic `ResourceController` + `ReportEngine` |
| 9.10 Observability | `LoggingMiddleware` + `/health`, per-dispatch timing |
| 9.11 Contract Evolution | tolerant `Validator`, additive fields with defaults |
| 9.12 Resilience | license/auth verification cached, idempotent `save()` upsert |

> **Verdict**: The 8 Core Principles make code *organized*. These 6 pillars make
> organized code *survivable as a SaaS* - identity-aware, tenant-isolated,
> runtime-malleable, observable, evolvable, and fault-tolerant - while obeying
> the first law: **add, never break the core**.

