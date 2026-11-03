# Scratch tickets in the Unity prototype

Implemented from the final November 2 "Design scratch ticket system" packet, including its symbol-led artwork. Open `Assets/GasStation/Scenes/GasStation_Walk.unity` in Unity 6000.6.6f1 and enter Play mode.

## Play

- Movement: **WASD**, mouse look, **Shift** to run, **Space** to jump, **V** for first/third person, **C** to change character. Walking and running are 50% faster (about 2.87 / 5.76 m/s for the taller character), with matching animation rates.
- At the counter: **E** opens the shop, **1–4** buys, **5** clocks in/out. You can also press **E** beside the green staff time clock at the far end of the counter.
- While clocked in, follow the task marker to the stockroom. Stand still and **hold E for 1.25 seconds** to pick up a box, then take it to the marked shelf and hold **E** again. Release E between actions. Moving out of reach, releasing the key, or opening a menu cancels an unfinished hold.
- Each stocked box immediately adds **$1** to your wallet; every two boxes earn **2 reputation**. Keep working for as long as you like, then return to the time clock or shop to clock out. There is no entry fee or cash requirement. Clocking out keeps earned wages and returns an unfinished box without paying for it.
- **1–5** or the wheel selects a pocket; **F** opens its ticket. Drag the mouse or touch to scratch; **R** reveals all; **E/Enter** collects a completed ticket; **Esc** puts it back.
- In the scratch view, a gamepad uses the stick + **A** to scratch, **X** to reveal, **Y** to collect and **B** to put back. The existing world movement remains keyboard/mouse.
- Text help, three brush sizes and reduced effects are free controls in the scratch view.

Double Oops ($1) starts unlocked. Gold Teeth ($2), Big Maybe ($5) and Luck-ish ($10) unlock at 4, 12 and 24 reputation. Outcomes use the packet's exact weights. Results are committed at purchase; manual scratching and Reveal All share the same settlement.

The shop's station panel offers the Regular/Collector choice at 6 reputation, the $25 Counter Club at 24 reputation, protected savings in $5 increments, and family album progress. Regular returns 10% of price on settlement; Club raises it to 15%. Collector awards 2 reputation instead of 1, with no rebate. Issued tickets retain their original perk. Five settlements per family earn its stamp; the four-stamp plaque entitlement is recorded/displayed in the album. A separate physical plaque prop is not placed yet.

## Artwork and saves

The four Resources PNGs are the unchanged latest revealed references. `TicketArt` covers their example fields with separate paper and foil layers. Symbols/amounts are generated for each ticket, so reference prizes are never used as live results. The same closed faces appear in the shop, pockets, hand, rack and wall display. `TicketRackArt` updates only the four established atlas UV slots at runtime; its positions match `blender/scripts/build_props.py`.

The local profile is `scratch-tickets-v1.json` under Unity's `Application.persistentDataPath`. Wallet, savings, job, perks, ticket layouts, completed regions and settlements are written together through a temporary file and atomic replacement; the previous file is retained as `.bak`. Clock-in state, carried boxes, completed work and shift earnings survive reloads. Old saves with an unfinished two-box shift retain unpaid completed work, which is settled once on the next delivery or clock-out. Invalid saves are preserved and purchases disabled instead of resetting cash. Starter cash is granted only when no save exists. Fine scratch strokes survive pocketing in-session; after a reload, completed regions stay open while unfinished regions regain foil.

This is the existing single-player Unity prototype. Host/guest ownership, network commands and per-world/player profiles still need the game's multiplayer layer. This change does not claim network or hostile-host protection.

## Verification

Use **Little City → Scratch Tickets → Check Rules and Saves** in the editor, then **Check Play Loop** in Play mode. Checks use isolated wallets and restore the player's wallet afterward.

For work, use **Little City → Work → Check Movement and Animation**, then **Check Clock-in Play Loop** in Play mode. These verify the saved movement/animation tuning, clock-in range, pickup and delivery reachability, interrupted holds, release gating, menu cancellation, individual wages and repeat shifts. The wallet checks also cover saved shifts, failed wage writes, early clock-out and legacy unpaid work.

- 9,600 generated layouts, covering every one of the 25 payout buckets under US, French and German locales; unique Big Maybe candidates and zero Luck-ish leaves.
- Duplicate purchase/collect calls, premature collection, inventory/funds/unlock/range rejection, save/reload at pending/ready/settled states, simulated failed writes and real atomic file replacement.
- Perk snapshots, 15% Club math, Collector rep vs album progress, savings isolation, free-job completion and four-family collection.
- All four tickets bought, pocketed with partial scratches, manually finished, instantly revealed and collected once in the live Unity scene. Runtime texture validity is checked after entering Play mode.

Screens were visually reviewed in the live editor. Gamepad/touch input paths are implemented; physical device testing remains. Existing unrelated PerfProbe API warnings and the URP layer-culling warning are outside this change.
