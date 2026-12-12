# Game startup compatibility

On Windows build **27330002**, a fresh host and guest running the base mod and MSCLoader reproduced three errors during world loading. Some occurred before the normal mod load callback. Winter Together installs [three in-memory checks](../src/Sync/GameCompatibility.cs) during mod setup, before the first scene actions run. They require the tested game and Easy Save 2 assembly IDs, a co-op profile and an active session. They make no edits to the installed game or its save files.

| Error | What happens | Winter Together response |
| --- | --- | --- |
| `ES2FilenameData.PathIsFolder` | An automatic mesh writer can run on disable after its destination has been cleared. Easy Save tries to read the last character of an empty path. | Skip that mesh write only when both mesh saving and save-on-disable are enabled and the destination is empty. The base mod still writes body and part meshes to `meshsave.txt`. |
| `ES2Reader.Read_Color` | The racing grille's paint action checks an empty `UTColorCode` field, which tests the entire parts file. A fresh save can have that file without any grille color. | If `carparts.txt` lacks `RACEGRILLEa0RGB`, keep the default paint color and let the state machine proceed to the material step. Existing records still go through the game's normal reader. |
| `GameObjectIsChildOf.DoIsChildOf` | The apartment and factory heater plugs can check whether the player holds them before the global hand pivot exists. | Only during the cable plug's **Data → Check parent** action with a missing `ItemPivot`, look up the player's actual hand transform and check whether it holds the plug. Treat an absent hand as empty. Leave the global reference alone. |

## What was checked

The [Steam callback check](../src/Sync/SteamStartup.cs) also handles a stats response that can arrive before the second game's achievement table has been created. On the tested game module it ignores only premature callbacks. Once initialized, the game sends its normal request. The guest log showed a subsequent callback running after initialization. No Steam stats or achievements are synthesized.

A fresh local host and guest loaded with all three checks active. Both logs showed the cable checks resolving to false. The host used the default grille paint, then saved three meshes and sent the world to the guest. Vehicle parts, items and mesh files matched on both sides. Both game logs were free of the three errors. The original save files kept their hashes and modification times.

Check `WinterTogether.log` in the co-op profile's logs folder for each installed check and any fallback it used. The checks leave other save and PlayMaker errors visible. They do not repair damaged saves. A repaint and reload on a long-running world and plugging in a heater during a join remain unverified.
