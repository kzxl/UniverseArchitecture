# Law Kernel Experiments

**Date**: 2026-12-25
**Specification**: [`law-kernel.md`](../specification/law-kernel.md)
**Code**: `prototypes/law-kernel` (.NET 10)

```powershell
dotnet test prototypes/law-kernel/tests                                      # everything, about 1 minute
dotnet run --project prototypes/law-kernel/demo -- evidence                  # kill tests with a table
dotnet run -c Release --project prototypes/law-kernel/demo -- bench          # cost
```

## 1. Summary

**Experiment 3 (outbox, section 10)**: all three removal criteria passed. `Outbox` stays in version 0.3. The work also exposed a gap that existed since version 0.2: the runtime did not notice when code left out a declared use.

**Experiment 4 (omissions, section 11)**: version 0.4 closes this gap at the level of a state. It does not compare amounts or count lines.

Sections 2 to 8 describe Experiment 2 and version 0.2.

Experiment 2 met no stop criterion, but criterion 3 passed by one case only (H9). The kernel is sound for all tested classes. Its advantage over a careful modular monolith is narrow: changes that pass every functional test and fail only after a crash.

| Criterion | Result |
| :--- | :--- |
| 1. An admitted class breaks its law | Never. 32 classes, 0 unsound |
| 2. The kernel misses a harmful change or refuses a safe one | Never. 9 of 9 refused, 3 of 3 allowed |
| 3. The conventional kit detects every harmful change | It misses H9. **Without H9, this criterion stops the research.** |
| 4. A law is redundant | No. Each of the five laws has a counterexample |
| 5. Conservative refusals | One class: a reservation inside a reservation |

## 2. Experiment 2: Evidence for the Guarantee Table

Real processes ran 8 orders, 7 of them concurrent, against SQLite stores and named pipes. The lab killed a process at the first and second occurrence of each commit and message point, and then recovered from the files.

| Class | Checker admits | Lab observed |
| :--- | :--- | :--- |
| `Call`, same host and store | Strict | Strict |
| `Call`, any other placement (3 classes) | None | None |
| `Event`, any placement (4 classes) | None | None |
| `Reserve`, idempotent and compensated (4 placements) | Compensable | Compensable |
| `Reserve`, not idempotent or not compensated (12 classes) | None | None |
| `Call` with manual release (2 classes) | None | None, only after a kill |
| `Call` > `Call` | Strict | Strict |
| `Reserve` > `Call` | Compensable | Compensable |
| `Call` > `Event`, `Call` > `Reserve`, `Reserve` > `Event` | None | None |
| `Reserve` > `Reserve` | None | Compensable (conservative refusal) |

**Finding that changed the specification**: version 0.1 accepted an idempotent reservation without a compensator. The caller can refuse after the reservation, and then the stock is lost. Version 0.2 requires a compensator.

**Finding that changed the lab**: in the first run, one class never reached the compensation path because of scheduling. The lab now forces that path.

## 3. Experiment 2: Comparison with a Conventional Kit

The kit has real ArchUnitNET 0.13.5 rules and real functional tests. "Usual" means module boundaries and functional tests. "Generic" adds two rules that also cover future code.

| ID | Change | Kernel, refusing law | Usual kit | With generic rules |
| :--- | :--- | :--- | :---: | :---: |
| H1 | Stock is deducted by an event | Invariant | Yes | Yes |
| H2 | Inventory moves to another process | Invariant | Yes | Yes |
| H3 | Inventory gets its own database | Invariant | Yes | Yes |
| H4 | New import operation writes orders without stock | Invariant | **No** | Yes |
| H5 | New nested HR unit without a claim check | Authority | **No** | Yes |
| H6 | New unit writes the stock state | Ownership | Yes | Yes |
| H7 | Undeclared dependency on HR | Fidelity | Yes | Yes |
| H8 | Reservation without a compensator | Invariant | Yes | Yes |
| H9 | Remote call with release on refusal, not durable | Invariant | **No** | **No** |
| S1 to S3 | Safe changes | Allowed | Allowed | Allowed |

H9 was added after the protocol was written and before the first comparison run, because the author expected that functional tests would find H2 and H3. The reader must weigh this.

A team can also find H9 with its own kill tests. The difference is reuse: the kernel tests each interaction class once, and every flow that uses the class inherits the result.

## 4. Ablation

| Law removed | Result |
| :--- | :--- |
| 1. Declaration | An event replaces the call, and the checker accepts it |
| 2. Inheritance | `hr.salary` answers a caller without claims |
| 3. Fidelity | Undeclared code accepts an order without a stock movement |
| 4. Preservation | A split placement loses stock (section 2, classes with None) |
| 5. Evidence | A runtime with broken deduplication looks correct to the checker. The lab exposes it |

## 5. Test Sensitivity

Seven faults were put into copies of the runtime and checker. The lab reported six as unsound: no compensation, no flow recovery, a new key on each retry, a reply key outside the transaction, and two errors in the guarantee table. The seventh, a call that never joins the transaction, made the system deadlock, and the lab stopped with an error. The unchanged code reported zero.

## 6. Cost

Measured on one development computer, one thread, median of five rounds. The numbers are only an indication.

| Item | Value |
| :--- | :--- |
| Check of 100 units and 50 invariants | 0.9 ms |
| Check of 1000 units and 500 invariants | 46 ms |
| Order with a hand-written SQL transaction | 0.72 ms |
| Order with the kernel, `Call` | 0.69 ms, no measurable overhead |
| Order with the kernel, `Reserve` | 2.4 ms, about 3 times slower |

## 7. Conclusion

**What stands out**

1. A change of placement or mechanism is checked against business laws before deployment, and the refusal names the law, its owner, and the interaction.
2. Crash safety is demonstrated once for each interaction class. Other flows of the same class can rely on that evidence.
3. A law on a state or subtree covers code that does not exist yet.
4. Each guarantee in the specification has an experiment that can refute it.

**What limits it**

1. The measured advantage over a careful modular monolith is one case of nine.
2. It protects only declared laws, and only code that goes through the runtime.
3. It has no distributed transaction, which is a valid technique that the checker refuses. Version 0.2 also had no transactional outbox. Section 10 adds it.
4. A compensable flow can refuse a valid order while another order holds the stock for a short time.
5. Operation contracts have no versions, and nested flows are not defined.
6. Version 0.2 did not notice when code left out a declared use or ignored a refused reply. Section 11 closes this gap for states, but not for amounts.

**Verdict**: UA is now a distinct, testable *governance and runtime contract* for modular systems. It is not yet justified to call it a new general architecture.

## 8. Threats to Validity

- One author wrote the kernel, the lab, the conventional code, and the changes.
- There is one business flow, one database engine, and one computer. Network partitions, slow networks, and power loss were not tested.
- `Process.Kill` does not lose data that the operating system already holds.
- The protocol also required the size of the declarations. It was not measured, and neither was the effort to declare laws for a real module.
- Crash safety was shown with one flow for each class. Its reuse by other flows is an argument, not a measurement.

## 9. Experiment 1 (superseded)

A model without a real runtime compared the checker with a simulator (48 of 48 combinations agreed) and with modelled baselines. Experiment 2 replaced its code. Its baseline missed two evolution cases that are now H4 and H5. A real kit with generic rules finds both, so Experiment 1 overstated the advantage of the kernel.

## 10. Experiment 3: Outbox

`Outbox` is a durable event. The message commits with the sender, and a relay delivers it later with a stable key. The specification (section 11.1) fixed the criteria before the code.

| Criterion | Result |
| :--- | :--- |
| 1. An admitted `Outbox` class breaks its law | Never. 8 admitted classes, 0 unsound |
| 2. A class without `Outbox` changes its result | Never. All 32 classes gave the same result |
| 3. The sender cannot work while the target is down | It can. Two orders committed, and the messages arrived after the restart |
| 4. A target condition is redundant | No. Without either one, the law breaks in all 4 placements |
| 5. Conservative refusals | Two new classes: `Outbox` > `Reserve` and `Reserve` > `Outbox` |

| Class | Checker admits | Lab observed |
| :--- | :--- | :--- |
| `Outbox`, idempotent target that never refuses (4 placements) | Compensable | Compensable |
| `Outbox`, target can refuse (8 classes) | None | None, without a kill |
| `Outbox`, target not idempotent (4 classes) | None | None, only after a kill |
| `Call` > `Outbox`, `Outbox` > `Call`, `Outbox` > `Outbox` | Compensable | Compensable |
| Flow that uses `Outbox` and `Reserve` | Compensable | Compensable |
| `Outbox` > `Event` | None | None |
| `Outbox` > `Reserve`, `Reserve` > `Outbox` | None | Compensable (conservative refusal) |

**Main finding**: an outbox alone does not make an event safe. If stock can run out, the order is already committed when inventory refuses, and the law stays broken. In the admitted classes, inventory accepts backorders, so stock can go below zero. `Outbox` is therefore not a replacement for `Reserve` when the target has a limit.

**Sensitivity**: six faults were put into copies: a message stored after the commit, a message deleted before the send, a new key for each delivery, a flow that forgets its messages, and a checker that ignores each target condition. The lab reported all six as unsound. The unchanged code reported zero.

**Cost** (same method as section 6, new run):

| Item | Time for one order |
| :--- | :--- |
| Hand-written SQL transaction | 0.60 ms |
| `Call` | 0.60 ms |
| `Outbox`, sender only | 0.67 ms |
| `Outbox`, with delivery | 1.63 ms |
| `Reserve` | 2.21 ms |

**Limits**: the relay makes one pass over all stored messages, without a delay between retries, and it does not guarantee order. The comparison with the conventional kit was not repeated, so Experiment 3 says nothing about an advantage over that kit.

## 11. Experiment 4: Omissions

Version 0.4 checks each commit: if work writes the state `When` of an invariant, the same work must cover the state `Requires`. A request also carries the states that the sender relies on, so the target makes the same check. The specification (section 11.2) fixed the criteria before the code.

| Criterion | Result |
| :--- | :--- |
| 1. With the check, a fault gives no signal, or the law stays broken after correction | Never, in 13 fault cases |
| 2. Without the check, a fault breaks nothing | Never. All 13 cases broke the law or lost an obligation |
| 3. The check refuses a correct handler | Never, for `Call`, `Reserve`, and `Outbox` with success and with refusals |
| 4. A class of Experiments 2 and 3 changes its result | Never. All 55 classes gave the same result, with the law declared for each admitted class |

| Fault | Interactions | What the runtime does |
| :--- | :--- | :--- |
| Sender forgets the use | `Call`, `Reserve`, `Outbox` | Refuses the commit |
| Sender ignores a refusal | `Call`, `Reserve` | Refuses the commit |
| Sender hides an exception of the target | `Call` | Reverses the partial work and refuses the commit |
| Target replies that it succeeded, but writes nothing | `Call`, `Reserve` | Refuses the commit |
| Target replies that it succeeded, but writes nothing | `Outbox` | Keeps the message with the reason, until the code is corrected |
| Intermediate target forgets the next step | `Outbox` > `Outbox` | Keeps the message with the reason |
| Owner of both states writes only one | None | Refuses the commit |
| Compensator refuses or writes nothing | `Reserve` | Keeps the flow open and reports it at each recovery |

**Defects found in the runtime during this work**

1. The runtime ignored the reply of a compensator, so a refused compensation kept the stock without a signal. The checker now also requires a compensator that never refuses and that writes the protected state. A model that version 0.3 admitted can therefore be refused.
2. A flow that broke Law 3 stayed open, and it stopped the recovery of all later flows. It now ends as refused, and its reservations are reversed.

**Sensitivity**: nine faults were put into copies of the runtime. The first set of tests missed three of them. Three tests were added or corrected, and the tests now detect all nine.

**Cost** (one invariant, same method as section 6, new run):

| Item | Version 0.3 | Version 0.4 |
| :--- | :--- | :--- |
| `Call` | 0.60 ms | 0.59 ms |
| `Reserve` | 2.21 ms | 2.22 ms |
| `Outbox`, sender only | 0.67 ms | 0.67 ms |
| `Outbox`, with delivery | 1.63 ms | 1.71 ms |

The differences are not larger than the variation between runs. The cost with many invariants was not measured.

**Limits**: the check knows which states were written, not how much. If an order has two lines and the code reserves only one, the check accepts it. A test records this limit. The same author wrote the faults and the check.

## 12. Next Steps

1. Decide whether laws need amounts, for example "units removed from stock equal units in orders". This closes the last limit of section 11, but it makes a declaration more complex.
2. Ask a person other than the author to write ten changes, without access to the checker.
3. Only then use one real ERP flow. Stop if the kernel finds no real defect that tests and reviews missed, if more than 10 percent of refusals are false, or if the maintainer cannot declare the laws in one working day.
