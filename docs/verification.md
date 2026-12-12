# Winter Together 0.2.0 test report

Tested 12 December 2026 on Windows x64 with [Steam build 27330002](https://steamdb.info/app/4164420/depots/), game changelog v.261209-05, multiplayer engine 1.15.95, lobby 1.16.38 and MSCLoader 1.4.2. The tested plugin's SHA-256 was `424DACC8459B42AAF824E6CFE22D050344D9EAF8CDC88507BCE0752D9362AE6B`.

## Live multiplayer

The tests ran real host and guest game processes on one PC over localhost. Every process had its own game copy and disposable save profile. The test harness verified the original save inventory before and after. These tests use controlled inputs in the game. No test probes ship with the installer.

| Scenario | Result |
| --- | --- |
| [Joining and reconnecting](peer-tests.md) | Two guests joined at different times. One process was terminated and then rejoined with the same profile. The remaining guest kept receiving updates. Each of three transfers matched the host's vehicle parts, items and mesh files. |
| [World replication](peer-tests.md) | All 237 configured values matched on each guest visit after controlled initialization of the auction lists. The observers matched 816 individual values across 204 incremental packets. Each of three resyncs restored 71 altered guest values. |
| Partial snapshot | The old receiver confirmed a snapshot with 22 auction entries missing. The fixed receiver withheld acknowledgment at 215/237 and confirmed after all 237 matched. Both partial snapshots went unacknowledged. All 21 complete snapshots were acknowledged. |
| [Gameplay](gameplay.md) | 19 checks passed. Coverage includes driver handoff, passenger and door state, a guest purchase and inventory, Corris assembly and bolt adjustment, rope towing, tractor hitching, loose cargo and the effects of marking auction lots paid. |
| [Job milestones](milestones.md) | Two host events and eleven controlled value edits produced 14 changes and restorations on the guest. Taxi appointment and stall rental values arrived. The guest's active job states stayed idle during the observation. |
| [Game startup](compatibility.md) | The four game logs from the three-player test had no exception traces. Early Steam callbacks, an absent paint record, empty mesh paths and premature hand checks had caused exceptions in the control runs. |

**Open issues.** The base game with the multiplayer dependencies also emits list-index messages, disposed-sound errors, input-device warnings and unsuccessful Steam achievement lookups when Winter Together is absent. These remain visible. Their gameplay impact is unresolved. The three-player test recorded 100 list-index messages and 37 disposed-sound errors. The startup fixes leave Steam achievement records and normal save data alone.

These runs did not cover separate Steam accounts, remote invitations, a host crash, a long-running campaign, every mission or story branch, dialogue timing, manual engine startup, racing, actual auction payment or driving the purchased hydrocopter. The [story](story.md) and [December](december.md) checklists document additional scenarios. The 237 values include list slots. Matching them does not prove complete gameplay synchronization.

## Automated and installation tests

- 28 protocol checks, 10 binding and lot checks and 25 installer checks passed. Tests exercise version rejection, malformed data, stale packets, missing fields, resync, ambiguous references, unsafe archive names, cache damage, signed updates and Steam detection.
- An in-memory simulation exercised 15 guests over 1,000 half-second ticks with 1,523 dropped messages, 1,385 duplicates, 2,868 delays and reconnects. All guests matched all 237 fields after recovery. This is separate from the live player count.
- A fresh install using the packaged setup code downloaded and verified the three pinned dependencies. Removing one library and replacing the plugin with invalid bytes triggered successful repair without changing the test save.
- The release test checks the unversioned installer and the versioned update against the signed descriptor. [Publishing and verification instructions](releases.md) include the public download checks.

Run the [test commands](../README.md#build-and-test) on a trusted network. Raw logs, game files and private profiles stay local.
