# Story and job milestones

On 12 December 2026 a local Windows host and guest ran Winter Together 0.2.0 with Steam build **27330002**. The [test mod](../tests/Milestones.cs) watches the game's own PlayMaker variables and list entries in both processes. It has no reference to Winter Together and never writes on the guest. It only runs under the test harness in a disposable profile.

## What the guest saw

On the host, the test sent two native PlayMaker events. The game itself decided the taxi appointment and rental duration. The remaining eleven inputs were temporary host-side changes to native data. The guest received all 14 values in the table, then saw them return to their original values.

| Area | Input | Observed change |
| --- | --- | --- |
| Taxi | Game event `JOB` | Job stage advanced from 0 to 1. The meeting day changed from 0 to 2. |
| Flea market | Game event `RENT` | The stall went from unrented to seven days remaining. |
| Jokke | Two field edits | Story stage increased by one and the angry kilju flag switched on. |
| Futufon | Two field edits | The secretary's application flag switched on and the factory tour stage advanced by one. |
| Firewood | One field edit | Customer 1's penalty went from –100 to –100.5. |
| Advertising | Two list edits | Mailbox slots 3 and 24 changed from false to true. |
| Hockey | Four list edits | The raw standings value for team slot 0 increased by two. Its wins and goals increased by one each. Team slot 11 gained one loss. |

## Timing and active jobs

The first tests exposed two guest problems. The engine can miss taxi events during its initial registration window. The stall could have seven days left but stay idle even after the engine's registration pass. We compared the same events immediately after joining and after a 20-second wait.

[ProgressCompatibility](../src/Sync/ProgressCompatibility.cs) recognizes the two tested game and engine modules. When a guest receives a new appointment or rental and its controller is still idle, the fix enters the waiting state directly after applying the packet. It leaves a running controller alone and uses the engine's replay guard to prevent feedback. It never sends a second rental, recalculates the meeting date or sends money.

| Test timing | Before the fix | After the fix |
| --- | --- | --- |
| Immediate | Guest remained idle on both jobs | Guest entered the same taxi appointment and stall waiting states as the host. All 14 values arrived after 400 ms. |
| 20 seconds after the first snapshot | Taxi transitioned but the stall stayed idle | The engine handled the taxi and the fix woke the stall. All 14 values arrived after 439 ms. |

These timings compare single observations on one PC, using the plugin whose SHA-256 starts with `BB026BFB440B8F08`. Both guests showed the same appointment day and exactly seven rental days. Each of the 14 changed values and then its original value held for at least one second. The original saves retained their hashes and modification times.

## Reproduction and limits

After [preparing the test dependencies](../README.md#build-and-test), run `.\tests\Milestones.ps1` from PowerShell on a trusted network. Repeat with `.\tests\Milestones.ps1 -Settled` for the 20-second delay. The test verifies both guest transitions, looks for a duplicate rental or an echo back to the host, and lets the stall recheck its own lease after eight seconds before verifying both jobs are idle again.

The script compiles the test mod for disposable copies only, starts a fresh host and one localhost guest, checks their save paths and initial synchronization, then runs the events and verifies recovery. The IP host listens on all interfaces. The test mod makes no Steam calls and sends no payment or achievement events.

The tests exercise state changes downstream of a call and a rental transaction. Phone input, money movement, earning the job, completing a route, selling an item, NPC dialogue, playing a hockey season and progression across a campaign remain unverified. See [story coverage](story.md) for other scenarios.
