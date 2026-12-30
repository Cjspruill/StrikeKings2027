# Final integration and acceptance audit

**Baseline:** 7,435 tests confirmed by the user; 7,450 projected with 11.3.13.  
**Gate:** 7,459 projected after these 9 new cases, subject to Unity compilation and full regression execution.

GitHub was inspected read-only at `0e33d187271745536847ecc2c76eb18dcd5afea7`. It does not yet contain Phase 11; the cumulative local ZIPs, including both hotfixes, are the later source of truth for this audit. Phase 11.2 source is not in the retrieved repository or package set; its interface is inferred from cumulative code and earlier implementation context, not independently compiled here.

## Findings and changes

1. The 43 distinct production event names in the cumulative packages all appear in existing integration tests. See EVENT_COVERAGE.md for the individual source and test mapping. The new enum acceptance test checks the actual installed schema against this explicit list (excluding a non-event None sentinel if defined). Static references alone are not proof of behavioral test success.
2. Match publication has one guarded gateway, a private dispatcher, and a final-event latch. Prior terminal tests cover victory, abort, deferred reaction drain, resource victory retries, deck exhaustion and Now or Never. The new mixed-category test compares an observed match against an identical unobserved control, through two complete turns and terminal resolution.
3. **Cached deck RNG bypass:** 11.3.13 guarded acquisition but a previously acquired Random could still advance the match-owned stream. The replacement wraps the two deck streams in a guarded delegate over the original seeded System.Random. Seed allocation and actual random generation remain unchanged. Ordinary non-observer calls use the same overloads on the same seeded implementation. Tests compare all common overloads against the old seeded stream, then exercise cached handles inside notifications.
4. **Retained attack authority bypass:** direct resolver operations and session/chain/attempt mutation could bypass the controller command guard. Guard each of the resolver's four attempt/sequence operations and session creation, session state and evidence setters, chain mutation, attempt completion and finisher evidence. Rejected Try operations return existing rejection outcomes; direct property/evidence mutation throws before writing. The existing gameplay state machine and outcomes are preserved outside notification. The new test attempts these operations at declared, attempted and landed notifications and then completes and retries the sequence.
5. **Retained reaction window bypass:** protect the raw window's state-transition methods in addition to the 11.3.13 manager/scheduler protection. Test the raw window during an actual resource-event notification, verify no clock/claim/decline/cancel changes, then demonstrate legitimate operations work afterward.
6. No change to the event schema, match rules, terminal cleanup ordering, reaction timing, AI formulas or participant visibility. No new public observer API.

## Acceptance checklist

| Gate | Static evidence / regression target | Runtime status |
| --- | --- | --- |
| AC01: schema coverage | 43 production names matched to 43 test references; explicit enum acceptance | Pending |
| AC02: commit-only publication | Existing card, resource, attack, effect, reaction, fighter and Now-or-Never tests | Pending |
| AC03: rejected commands are silent | Existing category-specific tests; wrong-owner and repeated draw in mixed scenario | Pending |
| AC04: duplicate prevention | Existing identity and retry tests; attack finalization replay in acceptance scenario | Pending |
| AC05: sequence continuity | Mixed scenario checks every sequence number and append-before-delivery | Pending |
| AC06: participant attribution | Existing indexed participant tests; mixed scenario checks both source and target against control | Pending |
| AC07: observer exception isolation | Faulting observer registered before healthy observer; both streams compared against history | Pending |
| AC08: mutation protection | Prior 11.3.13 tests; new guards on retained attack/session and raw window state | Pending |
| AC09: deterministic isolation | Cached RNG protection; exact seed/overload parity; observed/control complete histories | Pending |
| AC10: victory vs abort | Existing terminal suites; both endings in mixed scenario | Pending |
| AC11: terminal event is final | Mixed scenario checks exactly one terminal and no new records on repeated abort or disposal | Pending |
| AC12: regression | Run all installed Edit Mode tests, including both hotfixes and previous phases | Pending |

## Limits

The guard is a synchronous main-thread engine invariant, not a security boundary. Reflection, arbitrary externally supplied Random objects in legacy fixtures, unauthorized mutable Unity assets, arbitrary callbacks and asynchronous/cross-thread work are outside scope. The new deck wrapper protects cached handles originating in the match-owned RandomService, not unrelated Random instances. The Phase 11.2 dispatcher implementation and enum declaration were not available in the inspected repository/packages; the new test runs against the user's installed declaration. The user must run Unity to establish the acceptance baseline. No runtime pass is claimed here.

## New case count

- Installed enum coverage: 1.
- Original seeded stream parity: 2.
- Cached deck stream mutation rejection: 2.
- Mixed two-turn observed/control histories (victory and abort): 2.
- Retained reaction window: 1.
- Retained attack authority: 1.
- **Total: 9.**
