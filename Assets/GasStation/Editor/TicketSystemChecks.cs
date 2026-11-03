using System;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Checks run against the production ticket code, with isolated wallets so player progress is untouched.</summary>
public static class TicketSystemChecks
{
    public sealed class MemoryStore : ITicketStore
    {
        public string json;
        public bool fail;
        public string Read() => json;
        public void Write(string value) { if (fail) throw new IOException("Simulated disk failure"); json = value; }
    }
    static void Check(bool ok, string message) { if (!ok) throw new Exception("Ticket check failed: " + message); }
    static MemoryStore Seed(long money = 100000, int rep = 24) => new MemoryStore { json = JsonUtility.ToJson(new TicketSave { money = money, reputation = rep }) };
    static TicketWallet Load(MemoryStore store) => new TicketWallet(TicketCatalog.Load(), store, new System.Random(123));
    static Ticket Buy(TicketWallet w, string id, string request = null)
    {
        Check(w.Purchase(id, request ?? Guid.NewGuid().ToString("N"), true, out var t, out var error), "purchase: " + error);
        return t;
    }
    static void Finish(TicketWallet w, Ticket t)
    {
        Check(w.RevealAll(t.id, out var error), "reveal all: " + error);
        Check(w.Collect(t.id, out _, out error), "collect: " + error);
    }

    [MenuItem("Little City/Scratch Tickets/Check Rules and Saves")]
    public static void RunRulesMenu() => Debug.Log(RunRules());

    // Command-line entry point. Opening the scene is confined to a disposable batch-mode editor.
    public static void RunBatch()
    {
        Check(Application.isBatchMode, "RunBatch requires -batchmode; use the check menus in an open editor");
        Debug.Log(RunRules());
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/GasStation/Scenes/GasStation_Walk.unity");
        StationWorkChecks.CheckMovement();
        Debug.Log("PASS: batch checks complete.");
    }

    public static string RunRules()
    {
        var cat = TicketCatalog.Load(); cat.Validate();
        int generated = 0;
        var culture = CultureInfo.CurrentCulture;
        try
        {
            // The UI always prints dollar notation, independent of the machine's locale.
            foreach (string locale in new[] { "en-US", "fr-FR", "de-DE" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(locale);
                foreach (long cents in new long[] { 0, 1, 99, 100, 150, 99999, 100000, -125 })
                    Check(TicketGenerator.ParseMoney(TicketGenerator.Money(cents)) == cents, "money round trip: " + locale);
                foreach (var def in cat.tickets)
                {
                    var face = TicketArt.Get(def.id);
                    Check(face.paper != null && face.closed != null, "native art textures are valid");
                    Check(face.totals.Length == def.field_ids.Length && face.totals.All(n => n > 100), "complete art regions: " + def.id);
                    foreach (var o in def.outcomes)
                        for (int seed = 0; seed < 128; seed++)
                        {
                            long payout = long.Parse(o.payout_cents, CultureInfo.InvariantCulture);
                            var t = TicketGenerator.Build(def, payout, new System.Random(seed));
                            Check(TicketGenerator.Evaluate(t) == payout, "layout value: " + def.id);
                            Check(!t.Ready && t.fields.Length == face.totals.Length, "issued concealed");
                            if (def.id == "big_maybe")
                            {
                                var nums = t.fields.Skip(1).Select(f => f.Split('\n')[0]).ToArray();
                                Check(nums.Distinct().Count() == 6, "unique candidate numbers");
                                Check(nums.Count(n => n == t.fields[0]) == (payout > 0 ? 1 : 0), "one matching number only when winning");
                            }
                            if (def.id == "gold_teeth") Check(t.fields.All(f => f == "GOLD" || f == "GAP"), "tooth symbols");
                            if (def.id == "luck_ish" && payout == 0) Check(t.fields.Take(4).All(f => f == "$0"), "zero leaves even with a multiplier");
                            generated++;
                        }
                }
            }
        }
        finally { CultureInfo.CurrentCulture = culture; }

        var store = new MemoryStore(); var w = Load(store);
        Check(w.State.money == 500, "one-time $5 start");
        Check(!w.Purchase("gold_teeth", "locked", true, out _, out _), "rep lock");
        Check(!w.Purchase("double_oops", "far", false, out _, out _), "counter range");
        var bought = Buy(w, "double_oops", "same-request");
        string layout = string.Join("|", bought.fields); long payoutBefore = bought.payout;
        Check(w.Purchase("double_oops", "same-request", true, out var replay, out _) && replay.id == bought.id && w.State.money == 400, "purchase retry does not debit twice");
        Check(!w.Purchase("gold_teeth", "same-request", true, out _, out _), "request cannot change family");
        Check(!w.Collect(bought.id, out _, out _) && w.State.money == 400, "early collection rejected");
        Check(w.Reveal(bought.id, 0, out _), "first region saved");
        w = Load(store); bought = w.Find(bought.id);
        Check(bought.revealed[0] && string.Join("|", bought.fields) == layout && bought.payout == payoutBefore && w.State.money == 400, "reload retains payout, layout, revealed region and debit");
        Check(w.RevealAll(bought.id, out _), "reveal all"); w = Load(store); bought = w.Find(bought.id);
        Check(bought.Ready, "ready state survives reload");
        Check(w.Collect(bought.id, out _, out _), "settlement");
        long paid = w.State.money; int earnedRep = w.State.reputation;
        w = Load(store);
        Check(w.Collect(bought.id, out _, out _) && w.State.money == paid && w.State.reputation == earnedRep && w.Settlements("double_oops") == 1, "reload/repeated collect pays once");
        Check(w.Purchase("double_oops", "same-request", true, out replay, out _) && replay.settled && w.State.money == paid, "settled purchase replay");

        store = Seed(); w = Load(store);
        for (int i = 0; i < 5; i++) Buy(w, "double_oops");
        long fullBalance = w.State.money;
        Check(!w.Purchase("double_oops", "sixth", true, out _, out _) && w.State.money == fullBalance, "full pockets never charge");

        store = Seed(); w = Load(store); Check(w.ChoosePerk(StationPerk.Regular, out _), "Regular unlocked");
        var regular = Buy(w, "gold_teeth"); Check(regular.rebate == 20, "Regular 10 percent");
        Check(w.BuyClub(out _), "club purchase");
        var club = Buy(w, "luck_ish"); Check(club.rebate == 150, "Club raises Regular to 15 percent, not 25");
        Check(w.ChoosePerk(StationPerk.Collector, out _), "Collector choice");
        var collector = Buy(w, "gold_teeth"); Check(collector.rebate == 0 && collector.repAward == 2, "Collector has no cash rebate");
        Check(regular.rebate == 20 && regular.repAward == 1, "issued perk snapshot does not change");
        Finish(w, regular); Finish(w, club); Finish(w, collector);
        Check(w.Settlements("gold_teeth") == 2, "Collector does not double album progress");
        for (int family = 0; family < cat.tickets.Length; family++)
            while (w.Settlements(cat.tickets[family].id) < 5) Finish(w, Buy(w, cat.tickets[family].id));
        Check(w.HasPlaque, "four complete family stamps");

        store = Seed(500, 0); w = Load(store);
        Check(w.MoveSavings(500, true, out _), "deposit");
        Check(!w.Purchase("double_oops", "saved-cash", true, out _, out _) && w.State.savings == 500, "purchases cannot spend protected savings");
        Check(w.StartJob(out _), "zero-cash free job");
        Check(!w.WorkStep(false, out _, out _) && w.State.money == 0, "cannot work remotely");
        for (int i = 0; i < 4; i++)
        {
            Check(w.WorkStep(true, out bool done, out _), "job step");
            Check(done == (i == 3), "rep only after two stocked boxes");
            Check(w.State.money == ((i + 1) / 2) * 100, "each delivery pays $1; pickups do not pay");
            w = Load(store);
        }
        Check(w.State.money == 200 && w.State.reputation == 2 && w.ClockedIn && w.State.jobBoxesStocked == 2, "shift continues after a stocking round");
        Check(w.StartJob(out _) && w.State.jobShiftEarnings == 200, "duplicate clock-in preserves shift progress");
        Check(w.ClockOut(out _) && w.ClockOut(out _) && !w.WorkStep(true, out _, out _) && w.State.money == 200, "clock-out prevents work and duplicate wages");
        Check(w.MoveSavings(500, false, out _) && w.State.money == 700, "withdrawal");
        Check(w.StartJob(out _) && w.State.jobShiftEarnings == 0 && w.State.jobBoxesStocked == 0, "new shift resets its totals only");
        Check(w.WorkStep(true, out _, out _), "pick up before interrupted shift");
        w = Load(store);
        Check(w.State.jobCarrying && w.ClockedIn, "carried box and shift survive reload");
        store.fail = true;
        Check(!w.WorkStep(true, out _, out _) && w.State.money == 700 && w.State.jobCarrying, "failed wage write rolls back delivery");
        Check(!w.ClockOut(out _) && w.ClockedIn && w.State.jobCarrying, "failed clock-out preserves shift");
        store.fail = false;
        Check(w.WorkStep(true, out _, out _) && w.State.money == 800, "retry pays a delivery once");
        Check(w.WorkStep(true, out _, out _) && w.State.money == 800, "next pickup cannot repeat delivery payout");
        Check(w.ClockOut(out _) && !w.State.jobCarrying && w.State.money == 800, "clock-out returns unfinished box without pay");

        var legacyStore = new MemoryStore { json = "{\"version\":1,\"money\":0,\"jobTripsLeft\":1,\"jobCarrying\":true,\"tickets\":[]}" };
        var legacy = Load(legacyStore);
        string unpaidShift = legacyStore.json;
        legacyStore.fail = true;
        Check(!legacy.WorkStep(true, out bool roundFinished, out _) && !roundFinished, "failed final delivery does not finish the round");
        Check(legacy.State.money == 0 && legacy.State.reputation == 0 && legacy.State.jobCarrying
            && legacy.State.jobTripsLeft == 1 && legacy.State.jobWageVersion == 0
            && legacy.State.jobBoxesStocked == 0 && legacy.State.jobShiftEarnings == 0
            && legacyStore.json == unpaidShift, "failed legacy payment restores wages, migration and round progress");
        legacyStore.fail = false;
        Check(legacy.WorkStep(true, out roundFinished, out _) && roundFinished
            && legacy.State.money == 200 && legacy.State.reputation == 2
            && legacy.State.jobWageVersion == 1 && legacy.State.jobBoxesStocked == 2
            && legacy.State.jobShiftEarnings == 200 && legacy.State.jobTripsLeft == TicketWallet.JobTrips,
            "retry retains both boxes' wages and starts the next round once");
        legacy = Load(legacyStore);
        Check(legacy.ClockOut(out _) && legacy.State.money == 200, "legacy wages never replay on reload");
        legacyStore.json = "{\"version\":1,\"money\":0,\"jobTripsLeft\":1,\"tickets\":[]}";
        legacy = Load(legacyStore);
        Check(legacy.ClockOut(out _) && legacy.State.money == 100, "legacy completed work is paid on early clock-out");

        store = Seed(); w = Load(store); store.fail = true;
        Check(!w.Purchase("double_oops", "disk-full", true, out _, out _) && w.State.money == 100000 && w.Pocket.Length == 0, "failed issue rolls back");
        store.fail = false; bought = Buy(w, "double_oops", "disk-full"); w.RevealAll(bought.id, out _); store.fail = true;
        long before = w.State.money;
        Check(!w.Collect(bought.id, out _, out _) && w.State.money == before && !w.Find(bought.id).settled, "failed settlement rolls back");
        store.fail = false; Finish(w, w.Find(bought.id));
        var corrupted = new MemoryStore { json = "{\"version\":99}" };
        bool refused = false; try { Load(corrupted); } catch (Exception) { refused = true; }
        Check(refused && corrupted.json == "{\"version\":99}", "invalid save preserved");

        string testPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/scratch-save-check-" + Guid.NewGuid().ToString("N") + ".json"));
        try
        {
            var disk = new TicketFileStore(testPath); w = new TicketWallet(cat, disk, new System.Random(42));
            bought = Buy(w, "double_oops"); w.RevealAll(bought.id, out _); w.Collect(bought.id, out _, out _);
            var reloaded = new TicketWallet(cat, disk);
            Check(reloaded.Find(bought.id).settled && reloaded.State.money == w.State.money, "real atomic file replacement and reload");
        }
        finally { foreach (string suffix in new[] { "", ".tmp", ".bak" }) if (File.Exists(testPath + suffix)) File.Delete(testPath + suffix); }
        return $"PASS: {generated} layouts across all 25 payout buckets and 3 locales; masks; purchase/settlement retries; save/reload; disk failure rollback; unlocks/perks/club; savings; clock-in/out; per-box wages; legacy shifts; collection; atomic file storage.";
    }

    [MenuItem("Little City/Scratch Tickets/Check Play Loop")]
    public static void RunPlayMenu() => Debug.Log(RunPlayChecks());
    public static string RunPlayChecks()
    {
        Check(Application.isPlaying, "enter Play mode first");
        var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
        Check(hud != null, "GameHud exists");
        var previous = hud.UseWalletForChecks(Load(Seed()));
        var walker = hud.walker; var cc = walker.GetComponent<CharacterController>();
        var start = walker.transform.position;
        try
        {
            cc.enabled = false; walker.transform.position = hud.rackPoint.position; cc.enabled = true;
            foreach (var def in TicketCatalog.Load().tickets)
            {
                long balance = hud.Money;
                Check(hud.Buy(def), "buy " + def.id); var t = hud.HeldTicket;
                hud.Collect(t); Check(!t.settled, "HUD rejects early collect");
                hud.StartScratching();
                var screen = UnityEngine.Object.FindAnyObjectByType<ScratchScreen>();
                var face = TicketArt.Get(def.id); Vector2 center = Vector2.Scale(face.centers[0], new Vector2(512, 768));
                Check(face.paper != null && face.closed != null && TicketIcons.For("GOLD") != null, "textures survive entering Play mode");
                screen.PaintLine(center, center); screen.Flush(); hud.CloseScratch();
                int cleared = t.scratchMask.Count(a => a == 0);
                hud.StartScratching(); hud.CloseScratch();
                Check(cleared == t.scratchMask.Count(a => a == 0), "partial foil survives pocketing: " + def.id);
                hud.StartScratching();
                for (float y = 0; y < 768; y += 12) screen.PaintLine(new Vector2(0, y), new Vector2(511, y));
                screen.Flush();
                Check(t.Ready, "manual scratching completes every field: " + def.id);
                hud.Collect(t); long after = hud.Money; hud.Collect(t);
                Check(after == balance - t.price + t.Total && hud.Money == after, "manual payment once: " + def.id);
                Check(t.scratchMask == null, "settled tickets release their scratch buffers");
                Check(hud.Buy(def), "buy for instant reveal"); t = hud.HeldTicket; balance = hud.Money;
                hud.StartScratching(); screen.RevealAll(); Check(t.Ready, "instant reveal"); hud.Collect(t);
                Check(hud.Money == balance + t.Total, "instant payout");
            }
            return "PASS: all four tickets buy, reject early collection, keep partial scratches, manually reveal all regions, instant reveal, and collect exactly once in Unity Play mode.";
        }
        finally
        {
            hud.UseWalletForChecks(previous); cc.enabled = false; walker.transform.position = start; cc.enabled = true;
        }
    }

    static TicketWallet previewWallet;
    public static string Preview(string id, long payout, bool revealed)
    {
        var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
        var store = Seed(); var w = Load(store);
        var t = TicketGenerator.Build(TicketCatalog.Load().Get(id), payout, new System.Random(7));
        t.rulesVersion = w.Catalog.balance_version; t.purchaseRequestId = "preview"; t.repAward = 1;
        w.State.tickets.Add(t);
        var old = hud.UseWalletForChecks(w); if (previewWallet == null) previewWallet = old;
        hud.StartScratching();
        if (revealed) UnityEngine.Object.FindAnyObjectByType<ScratchScreen>().RevealAll();
        return id + (revealed ? " revealed" : " intact");
    }
    public static void EndPreview()
    {
        if (previewWallet == null) return;
        UnityEngine.Object.FindAnyObjectByType<GameHud>().UseWalletForChecks(previewWallet); previewWallet = null;
    }
}
