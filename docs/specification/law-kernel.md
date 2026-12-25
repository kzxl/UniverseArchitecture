# Universe Architecture: Law Kernel Specification

**Status**: Draft 0.4, research. Not adopted.
**Scope**: Defines the constraints that make Universe Architecture (UA) a distinct architectural style. It does not replace the v4.1 engine.
**Keywords**: MUST, MUST NOT, SHOULD, and MAY have the meanings of RFC 2119.

## 1. Thesis

> An architecture is a set of enforceable laws. A law binds a unit wherever the unit runs, and a change is legal only if every law still holds after it.

Most styles describe a valid *structure*. The Law Kernel decides whether a *change* is valid: a move to another process, a split of a database, or a switch from a call to an event.

## 2. Terms

| Term | Definition |
| :--- | :--- |
| **Unit** | A boundary that owns state and exposes operations. A unit can contain units. |
| **State** | A named data set with exactly one owner unit, for example `shop.sales.orders`. |
| **Operation** | A named entry point of a unit. It declares the states it reads and writes, and the operations it uses. |
| **Interaction** | The mechanism of one use: `Call`, `Event`, `Outbox`, or `Reserve`. |
| **Compensator** | An operation of the same unit that reverses the effect of a reservation. |
| **Relay** | The part of the runtime that delivers outbox messages after the sender has committed. |
| **Flow** | An operation that uses `Reserve`. Its progress is durable. |
| **Law** | A constraint declared on a unit. It binds that unit and all of its descendants. |
| **Placement** | The assignment of each unit to a host (process) and a store (transaction scope). |
| **Runtime** | The software that executes operations and provides the guarantees in section 5. |

## 3. The Five Laws

The laws form one chain: declare, bind, keep the code honest, check each change, and prove the runtime.

### Law 1: Declaration
Every architectural rule MUST be data that a checker can evaluate. A rule that exists only in prose is guidance, not a law.

### Law 2: Inheritance
The effective law of a unit is the combination of its own laws and the laws of all ancestors. Claims are united, budgets take the minimum, and strengths take the maximum. A descendant MUST NOT declare a looser value.

A unit MUST NOT declare an invariant over state outside its own subtree. A law that spans two units therefore belongs to a common ancestor.

### Law 3: Fidelity
Code MUST NOT do what its operation does not declare. The runtime MUST refuse an undeclared use, read, or write.

Code MUST NOT leave out what a law obliges. If work writes the state `When` of an invariant, the runtime MUST refuse the commit unless the same work also covers the state `Requires`. Work covers a state in one of three ways:

1. It writes the state in the same transaction.
2. It has a successful `Reserve` whose target covers the state.
3. It stores an `Outbox` message whose target must cover the state.

### Law 4: Preservation
A placement or interaction is admissible only if every effective law holds under the guarantees of section 5. A refusal MUST name the law, the unit that declared it, and the interaction that breaks it.

### Law 5: Evidence
A runtime MUST NOT claim a guarantee that it has not demonstrated. It MUST pass the evidence procedure in section 7 for each interaction and placement class that it supports.

## 4. Law Kinds

| Kind | Meaning | Combination |
| :--- | :--- | :--- |
| **Ownership** | Only the owner unit reads or writes a state directly. Built in. | Fixed |
| **Authority** | Claims that a caller must hold. | Union |
| **Invariant** | A write to state `When` obliges a coordinated write to state `Requires`. | Maximum strength |
| **Latency** | Maximum synchronous network budget of an operation. | Minimum |

Invariant strengths:

- **Strict**: no committed state ever breaks the invariant.
- **Compensable**: a committed state can break the invariant for a time, but recovery always restores it.

## 5. Interactions and Guarantees

| Interaction | Condition | Guarantee |
| :--- | :--- | :--- |
| `Call` | Same host and same store | Strict |
| `Call` | Any other placement | None |
| `Event` | Any | None |
| `Outbox` | Target is idempotent and never refuses | Compensable |
| `Outbox` | Any other target | None |
| `Reserve` | Target is idempotent. Its compensator is idempotent, never refuses, and writes the protected state | Compensable |
| `Reserve` | Any other target | None |

Rules for a chain of uses:

1. A chain is Strict if every link is Strict.
2. A chain is Compensable if the first link is a compensable `Reserve` and every later link is Strict.
3. A chain is Compensable if every link is Strict or a compensable `Outbox`, with at least one `Outbox`. Every target after the first `Outbox` MUST be an operation that never refuses.
4. Every other chain gives no guarantee. Nested flows are not defined. A nested class can pass the evidence procedure, and the checker still refuses it.

An operation MUST NOT use both `Reserve` and `Call`, because a flow has no open transaction that a call could join. A flow MAY use `Outbox`. The runtime stores the message in the last commit of the flow.

**Why the target must never refuse**: the sender commits before the target runs. The target cannot take back the work of the sender, so a refusal breaks the invariant permanently. An operation declares this property as `NeverRefuses`. The default is that an operation can refuse.

**Choice between `Outbox` and `Reserve`**:

| Question | `Reserve` | `Outbox` |
| :--- | :--- | :--- |
| Can the target say no? | Yes | No |
| Does the sender wait for the target? | Yes | No. It works while the target is down |
| What is visible for a time? | The obligation without its cause, for example a stock hold without an order | The cause without its obligation, for example an order without a ledger entry |
| Example | Stock, credit limit | Ledger entry, shipment request, notification |

## 6. Supporting Parts

### 6.1 Runtime obligations

| ID | Obligation |
| :--- | :--- |
| R1 | A co-located `Call` joins the transaction of the caller. A refusal reverses the work of the target. |
| R2 | A transaction is serializable within one store. |
| R3 | A flow records its intent before the first reservation, and records each reply before it continues. |
| R4 | A reservation carries a stable key. An idempotent target stores the key in the transaction that does the work. |
| R5 | If the caller refuses, the runtime runs the compensators of all successful reservations in reverse order. |
| R6 | After a restart, the runtime completes every open flow before it accepts new work for the same flow. |
| R7 | The runtime checks effective claims on every operation, including nested and internal ones. |
| R8 | An outbox message is stored in the transaction that does the work of the sender. A refusal by the sender removes it. |
| R9 | The relay deletes a message only after the target accepts it. Each delivery of one message carries the same key. |
| R10 | The runtime checks the claims for the target before the sender commits. |
| R11 | If the target refuses or fails, the message stays, together with the reason. The relay MUST NOT drop it. |
| R12 | Delivery does not run on the path of the caller. |
| R13 | Before each commit, the runtime checks that the work covers each obliged state (Law 3). Work that a refusal or an exception reversed does not count. |
| R14 | A `Reserve` or `Outbox` request carries the states that the sender relies on. The target MUST cover them before it commits. |
| R15 | A flow that breaks a law is refused, and its reservations are reversed. If a compensator fails, the flow stays open and the runtime reports it. One such flow does not stop the recovery of the others. |

### 6.2 Change procedure

1. Edit the declaration: unit, operation, law, or placement.
2. Run the checker. Stop if it refuses.
3. If the change needs an interaction or placement class without evidence, run the evidence procedure.
4. Deploy.

To loosen a law, change it at the unit that declares it. This makes the decision visible to the owner of that unit.

### 6.3 Conformance profiles

| Profile | Laws | Suitable for |
| :--- | :--- | :--- |
| **UA-Core** | 1, 2, 3 | One process and one store |
| **UA-Managed** | 1 to 4 | Several stores, or changes between interactions |
| **UA-Distributed** | 1 to 5 | Several processes |

## 7. Evidence Procedure

For each interaction and placement class:

1. Run concurrent work that includes success, refusal by the target, and refusal by the caller. Record every commit and message point that the processes reach.
2. For each point, start from a clean state and kill the process at that point.
3. Read the committed state. The class is a candidate for Strict only if the invariant holds here.
4. Restart, recover, and read the state again. The class is a candidate for Compensable only if the invariant holds here.
5. In a run without a kill, valid work MUST succeed. A runtime that refuses everything proves nothing.

## 8. Soundness Argument

If the declarations are correct (Law 1) and bind the whole subtree (Law 2), and the code does only what is declared (Law 3), then the checker sees every path that writes a protected state. If each path has the needed guarantee (Law 4) and the runtime provides it (Law 5), then every declared invariant holds. This is an argument, not a mechanized proof.

The argument also needs the code to do everything that a law obliges. Versions 0.2 and 0.3 did not check this. Version 0.4 checks it at each commit (R13, R14), at the level of a state. Section 12 lists what this level does not detect.

## 9. When Not to Use It

- The system has one unit, or no invariant spans two units.
- The team cannot name its invariants. The kernel then has nothing to protect.
- All state shares one database and one process permanently. Ordinary transactions are sufficient.

## 10. Prior Art

| Idea | Prior art | Position of UA |
| :--- | :--- | :--- |
| Enforced laws, and hierarchies in which a subordinate law conforms to its superior | Law-Governed Interaction (Minsky) | **Laws 1 and 2 are not novel.** UA adopts them. |
| Refinement of component contracts | Assume/guarantee contracts (Benveniste et al.) | Adopted in a reduced form. |
| Which invariants need coordination | Invariant confluence (Bailis et al.) | Theory behind Law 4. UA uses a coarser, declared version. |
| Detection at design time of anomalies that a decomposition causes | MAD (arXiv 2505.17927) | **Closest to Law 4.** MAD analyzes SQL transactions for anomalies. UA checks declared business laws, and includes compensation and later changes. |
| One codebase, several deployments | Service Weaver, Sliceable Monolith | They make relocation possible. They were not found to gate it on declared invariants. |
| Partitioning that preserves isolation | Operation Partitioning (Eliá) | Preserves serializability by analysis, not declared business laws. |
| Automated architecture checks | Fitness functions (Ford, Parsons, Kua) | Law 4 is a derived fitness function. |

**Candidate contribution**: the combination of inherited business laws, a gate on each change of placement or interaction, and a runtime whose guarantees are demonstrated by kill tests. A short web survey found no exact match. A systematic literature review is still required.

## 11. Protocol of Experiment 2

The criteria in this section were written before the code of Experiment 2.

**Setup**: real processes, SQLite stores, named pipes, concurrent orders, and `Process.Kill` at each recorded point. The comparison uses real C# code with a kit of ArchUnitNET rules and functional tests. The kit includes generic rules, but ArchUnitNET cannot see deployment data.

**Changes**: eight harmful changes (H1 to H8) and three safe changes (S1 to S3). The code defines each one.

**Amendment before the first comparison run**: H9 was added. H2 and H3 also fail without a crash, so ordinary functional tests can find them. H9 is the version that a developer reaches after fixing those tests: a remote call with a release on refusal, but without a durable flow. The report states criterion 3 with and without H9.

**Stop the research if any of these is true:**

1. A class that the checker admits breaks its law in a real run.
2. The kernel misses a harmful change or refuses a safe change.
3. The conventional kit detects every harmful change.

**Change the specification if any of these is true:**

4. A law can be removed without a counterexample. That law is redundant.
5. The checker refuses a class that never fails in a run. Report it as a conservative refusal.

**Measure without a threshold**: size of declarations, check time, and runtime overhead.

### 11.1 Protocol of Experiment 3: Outbox

These criteria were written before the code of Experiment 3.

**Setup**: the lab of Experiment 2, with `Outbox` in four placements, with and without an idempotent target, and with and without a target that never refuses. The chains are `Call` > `Outbox`, `Outbox` > `Call`, `Outbox` > `Outbox`, `Outbox` > `Event`, `Outbox` > `Reserve`, `Reserve` > `Outbox`, and a flow that uses `Outbox`.

**Remove `Outbox` from the specification if any of these is true:**

1. An admitted class with `Outbox` breaks its law in a real run.
2. A result of Experiment 2 changes for a class without `Outbox`.
3. The sender cannot finish work while the host of the target is down.

**Change the specification if any of these is true:**

4. A class without one of the two target conditions never fails. That condition is redundant.
5. The checker refuses a class that never fails. Report it as a conservative refusal.

### 11.2 Protocol of Experiment 4: Omissions

These criteria were written before the code of Experiment 4.

**Setup**: handlers that leave out an obligation, each with and without the check. The sender forgets a use, ignores a refusal, or hides an exception. The target replies that it succeeded, but writes nothing. An owner of both states writes only one. A compensator refuses or writes nothing. After each fault, the code is corrected and the runtime recovers.

**The gap is not closed if any of these is true:**

1. With the check, a fault gives no signal, or the invariant is still broken after correction and recovery.
2. Without the check, a fault breaks nothing. That case proves nothing and must be replaced.

**Remove the check if any of these is true:**

3. It refuses a correct handler.
4. A class of Experiments 2 and 3 changes its result when the lab declares the law, or it accepts no valid order.

**Measure without a threshold**: time for one order.

## 12. Known Limits

- The check of obligations works at the level of a state. It does not compare amounts, keys, or the number of writes. If an order has two lines and the code reserves only one of them, the check accepts it.
- The kernel trusts declared laws. A missing invariant is not detected.
- An invariant is directed. It binds writes to `When`, not separate writes to `Requires`.
- Defects inside one unit are out of scope, for example acceptance of a negative quantity.
- Code that bypasses the runtime, for example with its own database connection, is not visible to Law 3.
- Versions of operation contracts are not defined.
- A distributed transaction is a valid technique, but 0.4 does not model it. The checker refuses it.
- `Outbox` does not guarantee the order of messages.
- A stored message keeps the claims of its sender. A later removal of a claim does not stop the message.
- A compensable flow can refuse valid work while another flow holds a reservation.

## 13. Results

See [`law-kernel-experiment.md`](../research/law-kernel-experiment.md) and [`architecture-comparison.md`](../research/architecture-comparison.md).
