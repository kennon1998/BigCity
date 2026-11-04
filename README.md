# Little City Unity prototype

## Run locally

1. Install **Unity 6000.6.6f1** through Unity Hub (the version in `ProjectSettings/ProjectVersion.txt`).
2. Add this directory, `BigCity`, as a project in Hub and open it. Unity restores the packages listed in `Packages/manifest.json` and `packages-lock.json`; the first import can take several minutes.
3. Open `Assets/GasStation/Scenes/GasStation_Walk.unity` and press Play. The default SampleScene is not the prototype.

WASD moves, mouse looks, Shift runs, E interacts, and F opens the selected ticket. See [SCRATCH_TICKETS.md](SCRATCH_TICKETS.md) for the full controls, work loop, and save behavior.

The committed models and textures are enough to run the game. Blender is needed only to rebuild assets. `GasStationSetup` regenerates the scene from those exports; do not run it just to start the game, since it overwrites generated assets and scene setup.

## Checks

Close this project in Unity, then run from this directory on Windows:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools/check.ps1
```

The execution-policy override applies only to this process. For a nonstandard editor installation, append `-UnityPath "D:\Unity\6000.6.6f1\Editor\Unity.exe"`.

The script reads the pinned editor version, runs Unity in the background, prints the check results, and fails if Unity exits unsuccessfully or never reaches the completion marker. Each run writes a separate log under `Logs/`. It checks 9,600 ticket layouts in three locales, currency parsing, saves, transaction retries, failed writes, perks, stocking wages, legacy shifts, and saved scene movement/animation tuning. Test wallets are isolated from player progress.

On other platforms, the same entry point works with the installed Unity executable:

```sh
"/path/to/Unity" -batchmode -nographics -quit -projectPath "$PWD" -executeMethod TicketSystemChecks.RunBatch -logFile checks.log
```

For scene interaction checks, open the walk scene and enter Play mode, then run:

- **Little City > Scratch Tickets > Check Play Loop**
- **Little City > Work > Check Clock-in Play Loop**

These use disposable wallets and restore the previous wallet and player position. They exercise scratch masks, collection, work range, interrupted holds, and release gating. They do not simulate physical gamepads/touchscreens or verify rendered appearance. The rules and movement checks also have separate editor menu entries for quick iteration without closing Unity.

## Where to work

| Component | Responsibility |
| --- | --- |
| `Scripts/FirstPersonWalker.cs` | Movement, camera, character selection and animation |
| `Scripts/Game/GameHud.cs` | Starts the local wallet and UI; routes world/shop input |
| `Scripts/Game/TicketLogic.cs` | Catalog loading, ticket layouts, payout evaluation and dollar notation |
| `Scripts/Game/TicketWallet.cs` | Purchases, settlement, savings, work payments and atomic save storage |
| `Scripts/Game/StationWork.cs`, `StockingLayout.cs` | Product bays, nearest accessible stocking positions, hold input, carried box and task markers |
| `Scripts/Game/ScratchScreen.cs` | Scratch input, foil masks and reveal feedback |
| `Scripts/Game/TicketArt.cs`, `TicketIcons.cs`, `TicketRackArt.cs`, `HeldTicket.cs` | Ticket textures, symbols, displays and carried card |
| `Editor/TicketSystemChecks.cs`, `StationWorkChecks.cs` | Rule/save checks and scene checks |
| `Editor/GasStationSetup.cs` | Regenerates the walk scene from Blender exports |

All paths in the table are relative to `Assets/GasStation`. Balance inputs live in `Assets/GasStation/Resources/Tickets/ticket-catalog.json`.

Keep payment rules in `TicketWallet` and interaction rules in the HUD/work components. `ITicketStore` exists so the same wallet can use atomic disk storage or an in-memory store that simulates failed writes. `Commit` saves before reporting success and restores the serialized state on failure; callers must reacquire tickets from the wallet after a rollback. Serialized field names and catalog IDs are part of the existing save format.

Ticket results are fixed at purchase. Scratching only reveals them. Completed regions are saved; partial strokes live in memory until the session ends. The stocking save retains legacy wage fields so old unfinished shifts can be paid exactly once. Keep those compatibility paths until there is an explicit save migration.

## Working together

This directory is its own Git repository; the parent Blender/design repository ignores `BigCity/`. Check status, review diffs and commit from the repository you changed. Cloning only the parent does not provide this Unity project.

Keep Unity `.meta` files with their assets, and keep `Packages/` and `ProjectSettings/` in version control. `Library/`, `Temp/`, and `Logs/` are disposable and ignored. Prefer focused script edits; coordinate scene/controller edits and asset regeneration to avoid competing serialized changes.
