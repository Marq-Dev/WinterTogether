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

The first run recorded the complete guest change 167 ms after the host log entry and restoration 420 ms after the host restore entry. The second run took 152 ms and 424 ms respectively. The second test also required the changed values and the restored values to stay stable on the guest for at least one second. Both runs used the same plugin with a SHA-256 digest starting with `424DACC8459B42AA`. These are observations on one PC. The original save files retained their hashes and modification times.

**The guest's active job states stayed idle during the observation.** While the host's taxi and stall had entered `Delay 2` and `Wait trigger`, the guest still showed `Off` and `State 1`. The numbers synchronized. A guest may still need the host to perform the next step of either job.

## Reproduction and limits

After [preparing the test dependencies](../README.md#build-and-test), run `./tests/Milestones.ps1` from PowerShell on a trusted network. The base mod's IP host listens on all interfaces. The script compiles the test mod for disposable copies only, starts a fresh host and one localhost guest, checks their save paths and initial synchronization, then runs the events and verifies recovery. Each run keeps diagnostic logs and the exact plugin SHA-256 digest after cleanup. The test mod makes no Steam calls and sends no payment or achievement events.

The tests exercise the state changes downstream of a phone call and a rental transaction. Phone input, money movement, earning the job, completing a route, selling an item, NPC dialogue, playing a hockey season and progression across a campaign remain unverified. See [story coverage](story.md) for the other scenarios.
