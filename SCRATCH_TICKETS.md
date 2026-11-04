# Scratch tickets in the Unity prototype

Implemented from the final November 2 "Design scratch ticket system" packet, including its symbol-led artwork. Open `Assets/GasStation/Scenes/GasStation_Walk.unity` in Unity 6000.6.6f1 and enter Play mode.

## Play

- Movement: **WASD**, mouse look, **Shift** to run, **Space** to jump, **V** for first/third person, **C** to change character. Walking and running are 50% faster (about 2.87 / 5.76 m/s for the taller character), with matching animation rates.
- At the counter: **E** opens the shop, **1–4** buys. To clock in or out, stand on the floor ring facing the manager behind the counter and press **E**.
- While clocked in, labeled boxes sit on the stockroom shelves, one for each product. The marker names the product running lowest, but any box is fine. Press **E** at a box to pick it up, with 6 items inside.
- Each product has its own shelf spots. The marker and a green glow lead to the right one. Stand in front of it and hold **E**: items appear one at a time. Emptying a box pays **$1**.
- If a spot is full, the box can go back to the shelves with no pay. Clocking out also returns an open box. Customers buy stock during your shift, so shelves keep needing work.
- **1–5** or the wheel selects a pocket; **F** opens its ticket. Drag the mouse or touch to scratch; **R** reveals all; **E/Enter** collects a completed ticket; **Esc** puts it back.
- In the scratch view, a gamepad uses the stick + **A** to scratch, **X** to reveal, **Y** to collect and **B** to put back. The existing world movement remains keyboard/mouse.
- Text help, three brush sizes and reduced effects are free controls in the scratch view.

While scratching, foil throws sparks, winning spots pop with their prize and shake the card, and a heat bar and heartbeat build as wins stack up, with a drum roll on the last spot. Finishing a ticket spins three reels to a win banner, a rolling total and, on big wins, falling coins. The result is still fixed at purchase, any press skips the show, and reduced effects turns it off. While scratching, foil that could pay off next glows, judged only from what is already uncovered.

Press **Tab** in the shop for the new tickets: Cross Town ($3), Spin the Block ($5), Stash House ($10) and Redline 7s ($20). They don't count toward the album or plaque.

Double Oops ($1), Gold Teeth ($2), Big Maybe ($5) and Luck-ish ($10) are available immediately, subject to spending cash and pocket capacity. Outcomes use the packet's exact weights. Results are committed at purchase; manual scratching and Reveal All share the same settlement.

The shop's station panel offers the optional Regular cash rebate, the $25 Counter Club, protected savings in $5 increments, and family album progress. Regular returns 10% of price on settlement; Club raises it to 15%. Issued tickets retain their original cash rebate. Five settlements per family earn its stamp; the four-stamp plaque entitlement is recorded/displayed in the album. A separate physical plaque prop is not placed yet.

## Artwork and saves

The four Resources PNGs are the unchanged latest revealed references. `TicketArt` covers their example fields with separate paper and foil layers. Symbols/amounts are generated for each ticket, so reference prizes are never used as live results. The same closed faces appear in the shop, pockets, hand, rack and wall display. `TicketRackArt` updates only the four established atlas UV slots at runtime; its positions match `blender/scripts/build_props.py`.

The local profile is `scratch-tickets-v1.json` under Unity's `Application.persistentDataPath`. Wallet, savings, job, perks, ticket layouts, completed regions and settlements are written together through a temporary file and atomic replacement; the previous file is retained as `.bak`. Clock-in state, carried boxes, completed work and shift earnings survive reloads. Old saves with an unfinished two-box shift retain unpaid completed work, which is settled once on the next delivery or clock-out. Invalid saves are preserved and purchases disabled instead of resetting cash. Starter cash is granted only when no save exists. Fine scratch strokes survive pocketing in-session; after a reload, completed regions stay open while unfinished regions regain foil.

This is the existing single-player Unity prototype. Host/guest ownership, network commands and per-world/player profiles still need the game's multiplayer layer. This change does not claim network or hostile-host protection.

## Verification

Use **Little City → Scratch Tickets → Check Rules and Saves** in the editor, then **Check Play Loop** in Play mode. Checks use isolated wallets and restore the player's wallet afterward.

For work, use **Little City → Work → Check Movement and Animation**, then **Check Clock-in Play Loop** in Play mode. These verify the saved movement/animation tuning, clock-in range, pickup and delivery reachability, interrupted holds, release gating, menu cancellation, individual wages and repeat shifts. The wallet checks also cover saved shifts, failed wage writes, early clock-out and legacy unpaid work.

- 9,600 generated layouts, covering every one of the 25 payout buckets under US, French and German locales; unique Big Maybe candidates and zero Luck-ish leaves.
- Duplicate purchase/collect calls, premature collection, inventory/funds/unlock/range rejection, save/reload at pending/ready/settled states, simulated failed writes and real atomic file replacement.
- Perk snapshots, 15% Club math, album progress, savings isolation, free-job completion and four-family collection.
- All four tickets bought, pocketed with partial scratches, manually finished, instantly revealed and collected once in the live Unity scene. Runtime texture validity is checked after entering Play mode.

Screens were visually reviewed in the live editor. Gamepad/touch input paths are implemented; physical device testing remains. Existing unrelated PerfProbe API warnings and the URP layer-culling warning are outside this change.
