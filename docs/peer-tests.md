# Winter Together peer tests

The tests ran on Windows x64 on 12 December 2026 with Steam build **27330002**, the base mod 1.15.95, its launcher 1.16.38, and MSCLoader 1.4.2. The Winter Together 0.2.0 DLL tested here had SHA-256 **424DACC8459B42AAF824E6CFE22D050344D9EAF8CDC88507BCE0752D9362AE6B** and field schema **4914A3C1**.

## What the checks measure

The [session runner](../tests/Session.ps1) starts real game processes from separate physical copies. Each has a unique test profile. The host creates a disposable world. Both guests join by loopback IP. The second guest joins after the first has already received and acknowledged a snapshot.

The [progress probe](../tests/ProgressProbe.cs) changes an inactive bidder's budget and an inactive conversation flag on the host. Each guest independently reads its own PlayMaker variables to detect the change and reversal. The probe also activates just the auction data object to initialize the two 11-entry lists. It disables child objects and bidding logic before activation, then restores the original hierarchy.

The [field probe](../tests/FieldProbe.cs) subscribes after the production receiver. It uses the plugin's packet decoder and field catalog, then reads the game's native variables and list slots directly to compare them with each received value. A full match checks the current values of 237 catalog entries. A value may already have been correct before delivery.

For a stronger recovery check, the probe deliberately changes **71 inactive fields** on one guest at a time. These comprise three fields on each of 16 bidders, 11 final prices, 11 winning flags and Uncle's conversation flag. The probe calls the same session resync method used by the plugin. The host must send a fresh snapshot, the guest must recover all 71 original values, and the host must receive an acknowledgment.

## Observed results

The original two-player scenario passed with the same binary. Host and guest matched vehicle parts, item and mesh files. Both resolved 215 initial fields and then all 237. The guest observed both test changes and their reversal. The host logged the guest's acknowledgments. The run is archived locally under **0db70e98b3**.

The three-player run **a4de782852** transferred 20 files on each of three connections. The first guest joined as player 1. The late guest joined as player 2. After the test stopped player 2's process, the host removed its subscription 135 seconds after the preceding save transfer. Player 1 stayed connected and recovered all 71 changed fields while alone with the host. The late guest then reconnected from the same disposable profile as player 3.

| Three-player run | Player 1 | Player 2 | Player 3 after restart |
| --- | ---: | ---: | ---: |
| Host snapshots matched at 215/215 | 2 | 2 | 0 |
| Partial 215/237 matches | 1 | 0 | 1 |
| Host snapshots matched at 237/237 | 12 | 2 | 3 |
| Acknowledgments logged by host | 14 | 4 | 3 |
| Distinct native fields verified | 237 | 237 | 237 |
| Incremental packets verified | 176 | 4 | 24 |
| Incremental values compared | 704 | 16 | 96 |
| Deliberate changes recovered | 71/71 | 71/71 | 71/71 |

The two guests saw the host change the bidder's budget from 0 to 1 and Uncle's flag from false to true in 267 ms and 214 ms respectively. They saw the originals return in 310 ms and 495 ms. These are single observations on one PC. All 816 incremental value comparisons succeeded.

The host recorded **21 acknowledgments for 21 complete matches**. Neither partial match triggered an acknowledgment. During the first list activation, player 1's native slots already held the expected values when the plugin still had 22 unbound slots. On reconnect, player 3 initially lacked the 22 slots entirely. The host sent a full snapshot at 13:40:15 and received no acknowledgment for that partial match. After the lists initialized, the next full snapshot was acknowledged at 13:40:20. An earlier test binary had acknowledged incomplete snapshots. The reconnect check now fails if that behavior returns.

The test verified matching SHA-256 hashes for the vehicle parts, item and mesh files on every transfer and checked that the user's original save files retained their hashes and modification times. The four Unity logs contained no exception traces. They still contained 100 list-index messages and 37 disposed-sound errors. The cause and gameplay impact of those messages remain unresolved.

## Reproduction

Use a trusted network. Guests target 127.0.0.1 and the base IP host listens on all interfaces. Close any regular game instance and follow the [build instructions](../README.md#build-and-test). Run the following commands from the project root in PowerShell.

~~~powershell
.\tests\Session.ps1 -Plugin .\dist\WinterTogether.dll -Probe -Auction -ObserveSeconds 25
.\tests\Session.ps1 -Plugin .\dist\WinterTogether.dll -Peers -ObserveSeconds 20
~~~

The three-player test includes the progress and auction probes. The base mod can allow a silent peer 120 seconds after a save transfer plus a 15-second timeout. The test waits for the actual disconnect before restarting that guest. It records logs and a DLL checksum locally under **.tools/session** and removes the test copies and temporary profiles. Only the test runner compiles the probes.

This exercise does not play through an auction, purchase a lot, complete a conversation or finish a campaign. It does not measure internet latency, Steam invitations, host migration or recovery from a host crash.
