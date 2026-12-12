# Winter Together

[**Download Winter Together for Windows**](https://github.com/Marq-Dev/WinterTogether/releases/latest/download/WinterTogether.exe) · [Release notes](https://github.com/Marq-Dev/WinterTogether/releases/latest) · [Live test report](docs/verification.md)

Winter Together is a co-op mod for My Winter Car. It adds shared progression, compatibility fixes and a one-click installer to an existing multiplayer engine. **0.2.0 is an alpha** for Windows x64 and [Steam build 27330002](https://steamdb.info/app/4164420/depots/) (v.261209-05). Full story and gameplay parity are still in development. Use a separate save and play with trusted friends.

## Host or join

1. Each player needs a Steam copy of My Winter Car, Steam running, about 2 GB of free space and internet access for installation. Close the game and any open multiplayer lobby.
2. Run [WinterTogether.exe](https://github.com/Marq-Dev/WinterTogether/releases/latest/download/WinterTogether.exe). Setup prepares a private game copy, installs the mod and opens the multiplayer lobby. Use the **Winter Together** desktop shortcut for future launches.
3. Leave **My Winter Car** selected and MSCLoader enabled. The initial configuration uses Steam, a private lobby and a separate co-op save named **Winter Together**. Keep the same mod versions on every PC.
4. One player selects **Host** and invites friends. Other players join through Steam or the lobby with the launcher open. Only accept executable mods from a host you trust. The host owns the persistent world. Allow about 20 seconds after everyone loads before starting jobs. Have the host make story decisions, bid and pay at auctions.

| Controls | Action |
| --- | --- |
| **Ctrl+F9** | Show the session, field count and guest acknowledgments |
| **Ctrl+Shift+F9** | Refresh field bindings and request a full update |
| **F10** | Open the multiplayer menu |

Launch the original game through Steam to play solo. Use the desktop shortcut for co-op so the lobby opens with its isolated configuration.

## What syncs

| System | Coverage |
| --- | --- |
| [Multiplayer engine](https://github.com/Parricidium/MWCoop#features) | Lobby, host save transfer, movement, vehicles, parts, items, weather, shops and many world interactions, calls and jobs. Coverage varies by mechanic. |
| [Story and jobs](docs/story.md) | Corris inspection, Uncle, Jokke, taxi and factory milestones, service orders, deliveries, rally schedule, hockey standings, flea market rent and farm doors. |
| [December mechanics](docs/december.md) | Garage lock, rear axle settings, auction state, paid lots, hydrocopter key and a fix for the tractor's flatbed hitch. |
| [Startup compatibility](docs/compatibility.md) | Checks for early Steam callbacks, missing paint data, empty mesh destinations and a hand pivot that loads late. |

Winter Together tracks **237 values**, including individual list entries. A fresh world usually exposes 215. The remaining 22 become available when the auction desk initializes its lists. The host checks for changes twice per second and sends full snapshots every 15 seconds and on request. A guest only acknowledges a full snapshot after accepting every value it contains. An acknowledgment cannot establish whether an entire mission played correctly.

**Known limits** include dialogue and cutscene timing, guest-only story decisions, simultaneous auction bids, new trailer coupling and hydrocopter controls. The next host update may overwrite a guest-only change. Personal needs, wallets, paychecks and race participation follow the game and the base mod.

## Updates, files and removal

- Each launch checks [GitHub Releases](https://github.com/Marq-Dev/WinterTogether/releases) for a newer version. The installer verifies the RSA signature over the version and SHA-256 digest before running an update. No GitHub account or CLI is required to play. The initial Windows executable lacks an Authenticode certificate.
- Setup retrieves the [multiplayer engine 1.15.95](https://github.com/Parricidium/MWCoop/releases/tag/mwc-1.15.95), [lobby 1.16.38](https://github.com/Parricidium/MWCoop/releases/tag/lanceur-1.16.38) and [MSCLoader 1.4.2](https://github.com/piotrulos/MSCModLoader/releases/tag/v1.4.2) directly from their publishers and checks [pinned SHA-256 hashes](dependencies.txt). The lobby has its own automatic updates. Changes to those components can affect compatibility.
- Setup writes to `%LOCALAPPDATA%\WinterTogether` and records progress in `install.log`. Each Steam build gets its own physical copy in `Game\<build>\My Winter Car`. A new build triggers a compatibility warning. Old copies are retained.
- Back up the entire `MWCoop\MWC\MWCoop\profils` directory within the installation before changing it. Each co-op slot has a `logs\WinterTogether.log` file. The third-party lobby retains its original branding and filenames.
- To remove Winter Together, close the game and lobby, back up the profiles and move the installation folder and desktop shortcut to the Recycle Bin. Avoid following directory junctions in the launch mirror during cleanup.

## Build and test

Use Windows with .NET Framework 4.8 and PowerShell 7. The portable suite runs without a game install. The full build uses the locally installed Unity and game references. Pass `-Game 'D:\SteamLibrary\steamapps\common\My Winter Car'` for another library.

```powershell
.\Test.ps1 -Portable
.\Build.ps1
.\Test.ps1
.\scripts\Dependencies.ps1 -Full
.\tests\Session.ps1 -Plugin .\dist\WinterTogether.dll -Peers -ObserveSeconds 20
.\tests\Gameplay.ps1
.\tests\Milestones.ps1
.\tests\Milestones.ps1 -Settled
```

Live tests create isolated physical game copies and disposable profiles. They compare the original save inventory before and after. Clients use localhost, but the host listens on all interfaces. Run them on a trusted network. Test output stays in `.tools`. To compare against the base mod, use `.\tests\Session.ps1 -Baseline`.

Run `.\tests\FreshInstall.ps1` on an official signed build to exercise setup and repair in isolation. Run `.\tests\Installed.ps1` with the game closed to verify an existing installation against the local build. For noninteractive setup, use the `--install-only` argument.

See [publishing releases](docs/releases.md) for signing, custom feeds and verifying public downloads. The Windows [GitHub Actions suite](https://github.com/Marq-Dev/WinterTogether/actions) uses a temporary signing fixture and needs no game files.

## Credits

Winter Together builds on [Parricidium's multiplayer API](https://github.com/Parricidium/MWCoop/blob/main/docs/API.md) and [MSCLoader](https://github.com/piotrulos/MSCModLoader). We also evaluated [MWCMP](https://github.com/HugoMskn/my-winter-car-mp-mod) and [My Winter Car Online](https://mywintercar.online/). The selected API provides reliable messaging, host save transfer and broad world synchronization. The installer contains our own code and downloads unmodified dependencies separately. No game assemblies or upstream packages are redistributed here.
