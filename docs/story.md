# Story and job progression

Winter Together mirrors selected **host** variables in the loaded My Winter Car world. Use the host for major decisions and keep a separate co-op save while testing. A guest action changes the shared world only when the game or the base mod also applies it on the host. A later host snapshot can overwrite a guest-only change.

## What the extension sends

| Area | Shared values | Count |
| --- | --- | ---: |
| Corris inspection | Standard inspection, registration stamp, museum registration, inspection date counter and the player database's vehicle inspection flag | 5 |
| Uncle and the church | Outing stage, timer, patience, conversation flag and pending funeral | 5 |
| Jokke | Job branch, story stage, timer, availability, kilju and party flags, hockey outcome, buyer mood and price deduction | 10 |
| Taxi | Job stage, appointment day and inactivity timer | 3 |
| Futufon | Employment status, letter timer, application flag, boss conversation stages, contract flag and factory tour step | 7 |
| Advertising | Job stage, delivery count, sheets and 28 entries in the game's mailbox ledger | 31 |
| Firewood and septic jobs | Order, surplus and penalty at four wood customers and the call flag at five wells | 17 |
| Rally | Rally day, three stage flags, current stage and its opening and closing hours | 7 |
| Hockey season | Standings for 12 teams, including points, wins, ties, losses and goals scored | 60 |
| World changes | Remaining rental days for the flea market table and two farm door damage flags | 3 |

The [field catalog](../src/Sync/Story.cs) has 60 individual variables and 88 entries across six lists. A local check compiled the catalog and compared all 148 entries with the Windows **27330002** build's PlayMaker globals and gameplay scene. Each matched a unique target of the expected type and all lists matched the expected lengths. A separate test sent all 60 team statistics through the packet codec and wrote them to test objects, leaving a separate set of individual skater statistics untouched. Later scene changes can move, rename or destroy objects.

## Boundaries

The base mod handles events such as picking up the phone, placing an order, paying and starting a race. Winter Together synchronizes the values used by subsequent decisions. It does not force an active conversation to jump to a different line, repeat a payment, run a cutscene, award achievements or replay an NPC's movement. It leaves paychecks, personal working hours, apartment debt and eviction, survival needs and individual skater statistics to the game and the base mod. The base mod translates ice race numbers for each driver and retains control of race results and registration. Intro playback, exact dialogue timing, active call handoff, all scripted endings and guest-initiated branches remain unverified.

The [live milestone tests](milestones.md) cover two specific transitions. A newly joined guest can resume the taxi appointment and flea-market stall waiting states after receiving their host values. The checks target the tested game and multiplayer builds.

## Two-player checks to run

The [live milestone tests](milestones.md) covered selected values, including the effects of the taxi appointment and stall rental events. The full scenarios below remain unverified. Back up the host's test save before each branch.

1. Join after an inspection, then after Uncle's first invitation. Check both the registration stamp and call eligibility. Compare against a save without a stamp.
2. Have the host accept a taxi appointment and advance Jokke's story. Join midway, then reconnect after the next stage. Verify that earlier offers stay closed.
3. Visit Futufon together. Leave and return during the interview, then finish the tour. Verify that only the worker who clocks in gains hours.
4. Deliver an ad, unload the area and return. Check that the same mailbox cannot be credited twice. Repeat with a guest making the delivery and verify the host received it.
5. Accept one job of each service type, then rejoin before collecting payment. Check that completion and payment happen once.
6. Join during a rally weekend. Check that both players see the same active stage and retain independent start times and results.
7. Compare the hockey standings before and after the next round. Rejoin after a new day and verify the same remaining rental time for the market stall. Check that the seller receives their own payment.

For any mismatch, record which player acted, game day and time, both players' build numbers, and the session status shown with **Ctrl+F9**. Try **Ctrl+Shift+F9** on the guest to request a fresh host snapshot and record whether it resolves the mismatch.
