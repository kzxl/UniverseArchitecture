# Evaluation of the Architecture

**Date**: 2026-12-25
**First evaluation**: commit `114ac6c`, before the corrections
**Current state**: after the corrections of the same day, including the event permissions
**Scope**: engine v4.1 (C#, Go, Python, TypeScript), documents, and Law Kernel draft 0.4
**Method**: source review, all existing tests, and probes that run the C# code. "Run" means that a probe or test showed the behavior. "Read" means that it comes from the source. "Earlier audit" means that a probe showed it before, and that the code did not change since then.

## 1. Verdict

| Use | Suitable today? |
| :--- | :--- |
| Teaching the idea of modules, a registry, and middleware | Yes |
| Host for independent tools in one process, for example a desktop toolbox | Yes |
| Core of an ERP, or any system in which one rule spans several modules | **No** |
| Law Kernel as a design-time check for such a system | Promising. It is a prototype, and it needs a trial with a real flow |

The corrections make the engine do what its features promise. They do not change the verdict on ERP use, because the contract is still text, the demo data is still in memory, and no general mechanism keeps a rule that spans modules.

The repository contains two parts that are not connected. The engine routes text commands. The Law Kernel enforces rules, but the engine does not use it.

## 2. Principles and Reality

| # | Principle | Enforced by code? | Evidence |
| :-: | :--- | :--- | :--- |
| 1 | Core stable, modules volatile | Partly | The core interface is small and stable. It is stable because it carries only text |
| 2 | Module independence | No | `InventoryModule` uses event types from the `Sales` namespace (read) |
| 3 | Contract first | Partly | All modules implement one interface, but a caller must read text to know if a command failed |
| 4 | Registry | Yes | Works as described |
| 5 | Indirect communication | Partly | A module can use only its declared events, if the host gives it the bus from `EventBusFor` (run) |
| 6 | Data sovereignty | By convention only | Nothing prevents access to the data of another module |
| 7 | Middleware applies to all modules | Yes, for dispatched commands | Nested routes pass the middleware of every level (run). A direct call to a module object skips it |
| 8 | Migration path | No | The RabbitMQ adapter only prints text, and `ModuleRegistry.EventBus` cannot be replaced (read) |

## 3. Defects

### Corrected on 2026-12-25

| Priority | Defect in the first evaluation | Correction |
| :-: | :--- | :--- |
| P0 | Access control and logging did not apply to nested modules | Every level runs its middleware, and every policy on the route is checked |
| P0 | A workflow worked only once, because the second run continued the finished first run | Finished runs do not affect later runs. Instance ids allow parallel runs |
| P0 | An order was accepted when stock was too low, and a negative order increased the stock | Inventory reserves before Sales accepts (C#). All languages refuse quantities below 1 |
| P1 | A damaged workflow state started the workflow again, so a payment could run twice | The run stops with an exception, and saves are atomic |
| P1 | Payload values lost their type after a crash | Simple types are restored. `Get<T>` reads other objects |
| P1 | A failed compensation was only printed | The final status is `Failed`, and the message names the step |
| P1 | `AllowedPublishes` and `AllowedSubscribes` were never checked | The bus from `EventBusFor` checks them |
| P1 | Sales and Inventory were not thread-safe | 2000 parallel orders for 200 units give exactly 200 orders |
| P1 | Python and TypeScript ran a module after a refusal without a result | The registry returns an empty string |

### Open

| Priority | Defect | Evidence |
| :-: | :--- | :--- |
| P1 | .NET 8 has had no support since 2026-11-10 | Vendor policy |
| P1 | The repository has no CI, so nothing checks a pull request automatically | Read |
| P2 | If one event handler throws, the later handlers do not run | Read |
| P2 | `LoggingMiddleware` loses entries when commands run in parallel | Earlier audit |
| P2 | A singleton dependency cycle overflows the stack, and the plugin watcher reports a damaged file as loaded | Earlier audit |
| P2 | `conformance/spec.yaml` is not read by any test. The suites are separate copies | Read |
| P2 | Go, Python, and TypeScript have no nested modules, access control, event permissions, or workflows | Read |

All 49 C# tests and all conformance suites passed while the corrected defects existed. The tests covered the correct path of single features, not the combination of features. The C# suite now has 124 tests.

## 4. Strengths

1. The core is small (about 1,500 lines in C#) and easy to understand.
2. Adding or removing an independent module is simple, and the cost of a call is low.
3. The documents of November 2026 already named most design problems without excuses.
4. The Law Kernel gives evidence that can be repeated: 55 interaction classes with real process kills, and 53 tests.

## 5. Weaknesses of the Law Kernel

1. It does not compare amounts, so a missing order line is not detected.
2. Its measured advantage over a careful modular monolith is one case of nine.
3. It has no versions of contracts, no typed payloads, no retry delay, and only one store type (SQLite).
4. One author wrote the design, the tests, and the faults.

## 6. Documents That Claim Too Much

- `README.md` was corrected. It no longer says that the architecture is production-ready, and it lists the known limits.
- `docs/architecture/en/adr_records.md` still promises "Perfect readiness" for microservices with a different event bus. No working adapter exists.
- `docs/architecture/en/benchmark_report.md` still describes v3.0 and says that lookup "scales infinitely".

## 7. Recommendation

| Step | Work | Reason |
| :-: | :--- | :--- |
| 1 | Add CI for the four languages, and then move to .NET 10 | The move is safer when each change is tested automatically |
| 2 | Correct the open P2 defects and the claims in section 6 | The engine and the documents must match |
| 3 | Use the Law Kernel checker in the tests of one real module, without its runtime | This is the cheapest test of its value |
| 4 | Decide on DEC-009 with the result of step 3 | Adopt, reduce, or stop |

Do not port advanced features to the other languages before step 4. Each port multiplies the cost of a later design change.
