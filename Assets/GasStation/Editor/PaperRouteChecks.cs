using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Exercises the paper round: its pure rules anywhere, and the real stand, doorsteps and pay in Play mode with a disposable wallet.</summary>
public static class PaperRouteChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Paper route check failed: " + message); }

    [MenuItem("Little City/Work/Check Paper Route Rules")]
    public static void RunRulesMenu() => Debug.Log(RunRules());

    public static string RunRules()
    {
        Check(PaperRules.Doors.Length == 28, "every Area 1 house has a door");
        Check(PaperRules.Doors.All(d => Mathf.Abs(d.Out.magnitude - 1) < .001f), "doors face along one axis");
        Check(PaperRules.GradeFor(0) == PaperRules.Grade.Perfect && PaperRules.GradeFor(PaperRules.PerfectReach) == PaperRules.Grade.Perfect, "perfect includes its edge");
        Check(PaperRules.GradeFor(PaperRules.PerfectReach + .01f) == PaperRules.Grade.Good, "just past perfect is good");
        Check(PaperRules.GradeFor(PaperRules.YardReach + .01f) == PaperRules.Grade.Miss, "past the yard is a miss");
        Check(PaperRules.Pay(PaperRules.Grade.Perfect, 1) == 100 && PaperRules.Pay(PaperRules.Grade.Perfect, 3) == 150, "a streak raises perfect pay");
        Check(PaperRules.Pay(PaperRules.Grade.Perfect, 99) == 175, "the streak bonus has a cap");
        Check(PaperRules.Pay(PaperRules.Grade.Miss, 5) == 0, "a miss never pays");
        Check(PaperRules.FinishBonus(true, 6, 6, 0) == 200 && PaperRules.FinishBonus(false, 6, 6, 1) == 0 && PaperRules.FinishBonus(true, 5, 6, 0) == 0, "bonus needs every doorstep");
        Check(PaperRules.RouteSize(0) == 6 && PaperRules.RouteSize(100) == 10, "routes grow to a limit");
        var stand = PaperRoute.StandPoint;
        for (int seed = 0; seed < 200; seed++)
        {
            int done = seed % 12;
            var route = PaperRules.PickRoute(done, stand, new System.Random(seed));
            Check(route.Count == PaperRules.RouteSize(done) && route.Distinct().Count() == route.Count, "a route has distinct houses of the right count");
            Check(PaperRules.TimeAllowed(route, stand) >= 45, "every route allows a real amount of time");
        }
        var first = PaperRules.PickRoute(0, stand, new System.Random(1));
        Check(first.All(i => PaperRules.Flat(PaperRules.Doors[i].Point, stand) < 90), "a first route stays near the station");
        return "PASS: paper route rules.";
    }

    [MenuItem("Little City/Work/Check Paper Route Play Loop")]
    public static void RunPlayMenu() => Debug.Log(RunPlay());

    public static string RunPlay()
    {
        Check(Application.isPlaying, "enter Play mode first");
        var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
        Check(hud != null && hud.Paper != null, "the paper route is built");
        var paper = hud.Paper;
        Check(!paper.Active, "finish your own route before running this check");
        var store = new TicketSystemChecks.MemoryStore { json = JsonUtility.ToJson(new TicketSave { money = 0 }) };
        var wallet = new TicketWallet(TicketCatalog.Load(), store);
        var previous = hud.UseWalletForChecks(wallet);
        var walker = hud.walker;
        var cc = walker.GetComponent<CharacterController>();
        var start = walker.transform.position;
        void At(Vector3 point) { cc.enabled = false; walker.transform.position = point; cc.enabled = true; Physics.SyncTransforms(); }
        var problems = new List<string>();
        try
        {
            At(new Vector3(13, .2f, -24));
            Check(!paper.StartRoute() && !paper.Active, "a route cannot start away from the stand");
            At(PaperRoute.StandPoint + new Vector3(0, .2f, -1.2f));
            Check(paper.NearStand, "the stand can be reached from the forecourt");
            Check(paper.StartRoute() && paper.Active, "a route starts at the stand for free");
            Check(wallet.State.money == 0 && paper.PapersLeft == paper.Stops.Count + PaperRules.Spares, "two spare papers and no fee");
            foreach (var stop in paper.Stops)
                if (stop.Doorstep.y < -.5f || stop.Doorstep.y > 1.6f) problems.Add($"door {stop.Door} doorstep height {stop.Doorstep.y:F2}");
            var one = paper.Stops[0];
            Check(paper.Score(one.Doorstep, true) == PaperRules.Grade.Miss && wallet.State.money == 0 && paper.Wasted == 1, "a roof pays nothing and costs a paper");
            Check(paper.Score(one.Doorstep, false) == PaperRules.Grade.Perfect && wallet.State.money == 100 && one.Done, "a perfect landing pays at once");
            Check(store.json.Contains("\"money\":100"), "pay is saved straight away");
            var two = paper.Stops[1];
            var behind = PaperRules.Doors[two.Door].Point - two.Facing * 3;
            int before = paper.Delivered;
            paper.Score(behind, false);
            Check(paper.Delivered == before || !two.Done, "a paper behind the house does not count for that house");
            foreach (var stop in paper.Stops) if (!stop.Done) paper.Score(stop.Doorstep, false);
            Check(paper.Delivered == paper.Stops.Count, "every doorstep can be delivered");
            long paid = wallet.State.money;
            paper.EndRoute();
            Check(!paper.Active && wallet.State.paperRoutes == 1, "a completed route counts towards longer routes");
            Check(wallet.State.money == paid + PaperRules.OnTimeBonus, "a route finished in time earns only the on-time bonus when papers were wasted");
        }
        finally
        {
            if (paper.Active) paper.EndRoute();
            hud.UseWalletForChecks(previous);
            At(start);
        }
        // Every doorstep in the town, not just the ones this route picked: the ring must sit on ground the player can stand beside.
        foreach (var door in PaperRules.Doors)
        {
            var spot = PaperRules.Doorstep(door);
            if (!Physics.Raycast(new Vector3(spot.x, 12, spot.z), Vector3.down, out var hit, 24, ~0, QueryTriggerInteraction.Ignore)) problems.Add($"no ground at {spot}");
            else if (hit.point.y > 1.6f) problems.Add($"doorstep at {spot} lands on {hit.collider.name} at {hit.point.y:F2}");
        }
        Check(problems.Count == 0, string.Join("; ", problems));
        return "PASS: paper route play loop and all 28 doorsteps.";
    }
}
