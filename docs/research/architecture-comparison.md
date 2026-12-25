# Comparison of Universe Architecture with Existing Architectures

**Date**: 2026-12-25
**UA version**: Law Kernel 0.4, see [`law-kernel.md`](../specification/law-kernel.md)
**Basis**: "Measured" comes from [`law-kernel-experiment.md`](law-kernel-experiment.md). "Documented" comes from the linked source. "Judgment" is the opinion of the author.

## 1. What Each Style Decides

| Style | Main question | Checked by tools | Cross-unit business law | Effect of moving a unit |
| :--- | :--- | :--- | :--- | :--- |
| Layered, Clean, Hexagonal | Which way do dependencies point? | Yes, dependency rules | Not addressed | Not addressed |
| Modular monolith | Where are the module boundaries? | Yes, for example ArchUnitNET (measured) and Spring Modulith ([documented](https://docs.spring.io/spring-modulith/reference/verification.html)) | Shared transaction, or durable events with a publication registry ([documented](https://docs.spring.io/spring-modulith/reference/events.html)) | Left to tests |
| Microkernel, plugin | How are features added? | Plugin contract | Not addressed | Not addressed |
| Microservices with sagas | How do services deploy independently? | Contract tests | Saga written for each flow | The move is the default, and consistency is manual |
| Virtual actors (Orleans) | How does state scale out? | Type system | Distributed ACID transactions ([documented](https://learn.microsoft.com/en-us/dotnet/orleans/grains/transactions)) | Transparent to the caller |
| Service Weaver | How is one binary deployed in several ways? | Component interfaces | Not found | Configuration. The project is [archived since March 2026](https://github.com/ServiceWeaver/weaver) |
| Law-Governed Interaction | Who may exchange which messages? | Yes, enforced laws in a hierarchy ([documented](https://arxiv.org/abs/1403.4988)) | Possible as interaction laws | Not found |
| MAD | Which anomalies does a decomposition cause? | Yes, at design time ([documented](https://arxiv.org/abs/2505.17927)) | Anomalies of SQL transactions | Analyzed before the migration |
| **UA Law Kernel** | Is this change legal under the declared laws? | Yes (measured) | Declared once, inherited (measured) | Accepted or refused with a reason (measured) |

Cells without a mark are judgment. "Not found" means that a short survey found no such feature. Only the UA row and ArchUnitNET were run in this research.

## 2. Strengths and Weaknesses (Judgment)

| Style | Better than UA at | Weaker than UA at |
| :--- | :--- | :--- |
| Clean, Hexagonal | Testable domain code, wide knowledge | Placement and consistency |
| Modular monolith | Simplicity, maturity, no special runtime | Crash-only defects such as H9 |
| Microservices with sagas | Independent teams and scaling | Finding a missing or wrong saga before production |
| Orleans | Production maturity. Transactions do not depend on location, so many moves need no gate | A visible reason and owner for each rule |
| Law-Governed Interaction | Theory, decentralized enforcement | Placement and crash evidence |
| MAD | Works from existing transactions, needs no declared laws | Compensation, runtime enforcement, later changes |

## 3. Position

UA does not replace Clean Architecture or a modular monolith. It fits on top of a modular monolith, at the moment when the team starts to split stores or processes.

| Situation | Recommended choice |
| :--- | :--- |
| One process and one database, with no plan to split | Modular monolith with ArchUnitNET. UA adds little |
| Monolith that is being split step by step | Modular monolith plus the UA gate. This is the best fit |
| Many independent teams | Microservices with a mature workflow engine |
| High scale and stateful entities in .NET | Orleans |
| Strict invariants across processes | Orleans transactions or one shared store. UA 0.4 can only refuse this case |
| Obligations that the target cannot refuse, for example a ledger entry | Transactional outbox, for example the event publication registry of Spring Modulith. UA adds a check that the target is idempotent and never refuses |

## 4. Is It New?

| Part | Assessment |
| :--- | :--- |
| Declared laws and inheritance | Not new (Law-Governed Interaction) |
| Refusal of undeclared behavior | Not new (capability and sandbox systems) |
| Design-time detection of decomposition anomalies | Not new (MAD) |
| Durable flow, idempotency, compensation | Not new (sagas, workflow engines) |
| Transactional outbox | Not new (a known pattern, and a feature of Spring Modulith) |
| One gate that joins inherited business laws, placement, mechanism, and kill-test evidence | No exact match was found in a short web survey |

The candidate novelty is the combination, not a part. A systematic literature review is necessary before a public claim.
