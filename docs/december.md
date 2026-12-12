# December mechanics

The Windows Steam install used for development reported build `27330002` and changelog version `v.261209-05`. All 89 field locations and types in `December.Register` matched that build's serialized PlayMaker data in `level2` and `resources.assets`. This checks the field definitions. It does not establish that each event completes correctly in a live co-op session.

## What the host shares

| System | Fields | Scope |
| --- | ---: | --- |
| Rentable garage | 1 | The exterior lock flag on the door controlled by the rental contract. |
| Corris rear axle | 2 | Installed final gear ratio and limited-slip flag, including the result of a Fleetari gear change. |
| Auction desk | 4 | Current value, expected value, cumulative cost and player win flag. |
| Auction bidders | 48 | Each of the 16 bidders' budget, preferred lot and risk setting. |
| Auction lots | 33 | Final price, winner flag and paid flag for each of 11 lots. |
| Hydrocopter | 1 | The shared ignition key flag. |

For now, **have the host bid and pay at the auction**. The plugin mirrors the host's results. Bidders still run local timers and random decisions, so the spoken bid, animation and current lot can differ. Guest bids have no dedicated forwarding or arbitration. The plugin leaves payment, achievements, rent debt, bank balances, shop orders and invoices to the game and the base mod. Never pay for the same lot twice.

When a paid flag changes to true, the guest can release the existing lot from the game's disabled inventory parent and hide the corresponding preview. The code checks the local list sizes, object identity, item name and hierarchy before doing so. It leaves already moved items alone. It skips the car audio spawner, which would create new items. An absent or ambiguous object can therefore leave a paid flag without a visible item. Check again after a host save and rejoin.

The base mod handles the base vehicle, item and job systems. These bindings do not implement trailer joints, hydrocopter physics, in-progress workshop orders or a complete auction event timeline.

## Trailer and hydrocopter compatibility

**Kekmet flatbed fix for base version 1.15.95.** The initial host and guest logs identified `SORBET(190-200psi)/Trailer/Hook` as the tractor flatbed hook. [Jobs.FindHitch](https://github.com/Parricidium/MWCoop/blob/ecb4eb88793f25ce203e9d3d2e5ad55387bfe775/src/MWCoop/Sync/Jobs.cs#L1997-L2058) uses `FLATBED` for the other end. Both Sorbet and Kekmet have a `Trailer/Hook` child.

[FlatbedCompatibility.cs](../src/Sync/FlatbedCompatibility.cs) checks the game and the base mod assembly module IDs, then corrects the cached hook, body and distance check only if it recognizes this exact mismatch. This is the sole adapter that uses private fields from the base mod. A different game or base mod module skips it automatically. The base log still records its first selection. The Winter Together log recorded the correction on both players in the two-client test. See the [gameplay tests](gameplay.md) for the hitch and driver checks.

The game's new trailer attaches through `Database/Trailers` and its `Couplers` list. The Sorbet or Corris hook picks a nearby coupler, sets its `AttachVehicle` reference and sends `ATTACH`. The trailer's `Detach` state machine changes the physical joint and switches between the car and its own resting support. The saved numeric ID alone cannot perform this operation. [VehicleSync.HitchScan](https://github.com/Parricidium/MWCoop/blob/ecb4eb88793f25ce203e9d3d2e5ad55387bfe775/src/MWCoop/Sync/VehicleSync.cs#L221-L261) already detects joints between registered vehicles for motion updates. Winter Together leaves these operations to the game and the base mod to avoid attaching a second time while positions disagree.

The hydrocopter has `CarDynamics`, `AxisCarController`, a `DriveTriggerX` and a starter with a `Running` state. These match the [upstream vehicle scan](https://github.com/Parricidium/MWCoop/blob/ecb4eb88793f25ce203e9d3d2e5ad55387bfe775/src/MWCoop/Sync/VehicleSync.cs#L641-L733). The released trailer also has `CarDynamics` and becomes a root object, so both should be eligible at the next scan. The hydrocopter uses a separate `HydroV6` simulation for propeller thrust. Its belt force and engine-hour counter are absent from [the upstream simulation field list](https://github.com/Parricidium/MWCoop/blob/ecb4eb88793f25ce203e9d3d2e5ad55387bfe775/src/MWCoop/Sync/VehicleSync.cs#L162-L181). The public API does not identify which peer controls a particular vehicle. A host-only override could overwrite the guest driver's simulation. Propeller behavior, hour readings and control handoff need a live test.

## Two-player checks

Use disposable profiles on the same game and mod builds. On a fresh host, the 22 `FinalPrices` and `PlayerWins` slots were unavailable while `AuctionDB` was inactive. The plugin retries automatically after activation. Record both players' field counts and any skipped bindings. If the counts remain low once the auction has started, use Ctrl+Shift+F9 to rescan and request a fresh snapshot.

1. Rent the garage as host, test entry from outside as guest, then repeat after cancellation.
2. Change the rear axle ratio at Fleetari. Compare the installed result after the job and again after a guest reconnect. Verify that the guest did not receive a duplicate invoice.
3. At auction, buy one ordinary lot, the trailer and the hydrocopter as host. Have the guest check that each appears once and that the key works. Move a paid item, resync twice and confirm it stays put.
4. Try hitching and detaching with both Sorbet and Corris, driving the hydrocopter, and reconnecting before and after saving. Treat any disagreement about ownership, position, controls, attachment or payment as a separate failure.
