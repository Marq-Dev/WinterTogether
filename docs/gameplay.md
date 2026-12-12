# Winter Together gameplay checks

## Local two-player runs on December 12, 2026

We ran Winter Together 0.2.0 on Steam build 27330002 with base mod 1.15.95. The tested plugin's SHA-256 was `BB026BFB440B8F081309156B36AC955F645B6CBEEAA0B26967FEB19ACE72D533`. Both peers matched all 215 active fields. The remaining 22 belong to the inactive auction database. The player's original saves were unchanged. Distances below use sampled positions rounded to the nearest centimetre.

The first run passed **18 of 19 checks**. The towing test placed the host next to the Gifu's front hook. The host logged a push and a 15 km/h collision with the road. The truck moved about 3.55 m before the second click. Both games saw the held rope and then its removal, but the host never formed the joint. A repeat with the same setup passed 19 of 19, with the hooks 3.07 m apart when connected.

**Both runs with the updated towing test passed all 19 checks.** The test now positions the host near the parked truck first, gives its physics time to settle and stands the host between the hooks before clicking. The host recorded 2.04 m between the hooks before each click in both runs. The gameplay plugin was identical in all four runs. The table gives measurements from the first run with the updated test.

| Scenario | Observed in both game processes |
| --- | --- |
| Player position | The guest's avatar for the host was 0.25 m below the host controller, with the same horizontal coordinates. |
| Driver and passenger | The host drove the Sorbet while the guest occupied seat 0. The host opened the right rear door to 80° and the guest closed it. The car moved 5.28 m. |
| Driver handoff | Both players exited. The guest then took the wheel and drove another 4.96 m. Final positions matched to the centimetre. |
| Store | The guest reserved two packs of sausages. Both shelves showed 10 remaining from 12. The guest's balance fell from 2,140 to 2,120 mk while the host kept 2,140 mk. The same shopping bag appeared at the register in both games. |
| Corris | The host installed the steering column, VIN2110, and tightened its first bolt three steps. Both sockets held VIN2110 and each game's first bolt read 3. |
| Paid auction outcomes | Both previously disabled vehicles became active root objects, registered for vehicle sync and had matching paid flags. The guest received the hydrocopter key. |
| Towing | A rope linked the Sorbet's rear hook to the Gifu's front hook. Both games reported a joint and subsequently no rope or remaining hook endpoints. |
| Tractor hitch | Both games started unhitched, then reported a physical joint between the Kekmet and the flatbed. The flatbed moved 30.18 m and its final positions differed by about 2 cm. The joint remained connected. |
| Loose cargo | Both games tracked the same spanner set on the moving flatbed. Its position differed by 4 cm in motion and 2 cm at the final sample. |

Unity also logged list index messages on both peers and disposed sound errors on the host. [Verification](verification.md) tracks those diagnostics separately from the gameplay assertions.

## Reproduce on Windows

Start with a local Steam copy of My Winter Car. Close the game and launcher. Use a trusted private network. The guest connects to 127.0.0.1 and the base mod's IP host listens on all interfaces on a temporary UDP port.

```powershell
.\Build.ps1
.\scripts\Dependencies.ps1 -Full
.\tests\Gameplay.ps1
```

For another Steam library, pass `-Game 'D:\SteamLibrary\steamapps\common\My Winter Car'` to both build and gameplay scripts. The optional `-Plugin` selects another Winter Together DLL. Allow about four minutes for the run.

The harness compiles [a test-only mod](../tests/GameplayProbe.cs) and uses [the session runner](../tests/Session.ps1) to launch a new host and guest from temporary game copies with separate profiles. It waits for the initial save transfer and an acknowledged snapshot before starting the scenario. Each process reads its own objects, physics and game variables. A pair of local marker files starts the test and enables hitching once both peers have the correct vehicle. All gameplay state passes through the normal multiplayer connection. The probe stays out of the installer.

The runner checks the original save inventory, removes the temporary copies and keeps diagnostics in `.tools\gameplay\<run>`. See `plugin.sha256`, `gameplay.json` and each peer's `diagnostics\GameplayProbe.log`. Any failed check exits with an error. To recheck a saved pair of logs, run `.\tests\Gameplay.ps1 -Analyze .\.tools\gameplay\<run>` with the printed run ID.

## What this exercises

The probe stages interactions through the base mod's test methods and reads back the resulting scene. It positions players near vehicles or the store, sets velocities to move vehicles and uses the in-game part and shop logic. The new world determines which loose Corris part is available. The host simulates an already paid auction outcome and grants the hydrocopter key. The guest must see those changes and the newly available vehicles.

The scenario does not exercise manual controls, engine startup, the bidding or payment sequence at auction, driving the purchased vehicles, long-term persistence, a full campaign, Steam matchmaking or a remote network. Some assertions read text from the tested base mod build. If a later build changes its test messages, compare the raw logs before interpreting failures.
