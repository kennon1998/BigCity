using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>Exercises work input, reachability and payments with a disposable wallet in the real scene.</summary>
public static class StationWorkChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Station work check failed: " + message); }

    [MenuItem("Little City/Work/Check Movement and Animation")]
    public static void CheckMovement()
    {
        var walker = UnityEngine.Object.FindAnyObjectByType<FirstPersonWalker>();
        Check(walker != null, "open GasStation_Walk first");
        Check(Mathf.Abs(walker.walkSpeed - 2.865f) < .001f && Mathf.Abs(walker.runSpeed - 5.763225f) < .001f, "scene movement is 50 percent faster");
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/GasStation/Animation/Player.controller");
        var tree = (BlendTree)controller.layers[0].stateMachine.defaultState.motion;
        Check(Mathf.Abs(tree.children[1].threshold - walker.walkSpeed) < .001f && Mathf.Abs(tree.children[1].timeScale - 1.5f) < .001f, "walk stride matches movement");
        Check(Mathf.Abs(tree.children[2].threshold - walker.runSpeed) < .001f && Mathf.Abs(tree.children[2].timeScale - 1.725f) < .001f, "run stride matches movement");
        Check(Mathf.Abs(tree.children[0].timeScale - 1) < .001f, "idle keeps its natural speed");
        Debug.Log("PASS: 50% faster scene movement with matching walk/run animations.");
    }

    [MenuItem("Little City/Work/Check Clock-in Play Loop")]
    public static void RunPlayMenu() => Debug.Log(RunPlay());

    public static string RunPlay()
    {
        Check(Application.isPlaying, "enter Play mode first");
        var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
        Check(hud != null && hud.Work != null, "work UI and props initialized");
        var store = new TicketSystemChecks.MemoryStore { json = JsonUtility.ToJson(new TicketSave { money = 0 }) };
        var wallet = new TicketWallet(TicketCatalog.Load(), store);
        var previous = hud.UseWalletForChecks(wallet);
        var walker = hud.walker;
        var cc = walker.GetComponent<CharacterController>();
        var start = walker.transform.position;
        var work = hud.Work;
        void At(Vector3 point) { cc.enabled = false; walker.transform.position = point; cc.enabled = true; Physics.SyncTransforms(); }
        try
        {
            hud.OpenShop(false);
            At(new Vector3(13, .2f, -24));
            hud.StartJob();
            Check(!hud.JobActive, "cannot clock in from the street");
            At(StationWork.ClockPoint);
            hud.StartJob();
            Check(hud.JobActive && wallet.State.money == 0, "clock in costs nothing");
            var box = work.Boxes[0];
            At(box.Point);
            Check(work.CanReachTarget && work.NearBox != null, "stock wall is reachable");
            Check(work.HoldWork(true, 0) && work.Carrying && wallet.State.money == 0, "one press picks up without paying");
            Check(wallet.State.jobProduct == work.NearBox.Product, "the box matches the stack it came from");
            Check(!work.HoldWork(true, 5f) && wallet.State.money == 0, "holding key cannot repeat a pickup");
            work.HoldWork(false, 0);
            hud.StartScratching();
            Check(!hud.ScratchOpen, "box must be put down before scratching");
            At(hud.JobTarget);
            var spot = work.Target;
            Check(spot != null && work.CanReachTarget, "the marker leads to a reachable shelf spot");
            Check(spot.Section.sku == wallet.State.jobProduct, "the spot takes this product");
            int before = wallet.UnitsOn(spot.Id);
            Check(work.HoldWork(true, StationWork.PlaceSeconds), "holding places an item");
            Check(wallet.UnitsOn(spot.Id) == before + 1 && wallet.State.money == 0, "one item goes on the shelf and pay waits");
            At(new Vector3(13, .2f, -24));
            Check(!work.HoldWork(true, 2f), "leaving the shelf stops work");
            At(spot.Point);
            hud.OpenShop(true);
            work.Tick(null, true);
            hud.OpenShop(false);
            int guard = 0;
            while (work.Carrying && guard++ < TicketWallet.BoxUnits + 1) { work.HoldWork(true, StationWork.PlaceSeconds); At(work.Target?.Point ?? spot.Point); }
            Check(!work.Carrying && wallet.State.money == 100, "the emptied box pays $1");
            At(new Vector3(7.3f, .2f, 10.5f));
            hud.ClockOut();
            Check(hud.JobActive, "clock-out requires the manager");
            At(StationWork.ClockPoint);
            hud.ClockOut();
            Check(!hud.JobActive && wallet.State.money == 100 && wallet.State.jobShiftEarnings == 100, "clock out keeps earned wages");
            Check(!work.HoldWork(true, 5f), "off-clock work cannot pay");
            hud.StartJob();
            Check(hud.JobActive && wallet.State.jobShiftEarnings == 0 && wallet.State.money == 100, "clock in for another shift");
            int exercised = 0;
            foreach (var position in work.StockingPositions)
            {
                var sample = new TicketWallet(TicketCatalog.Load(), new TicketSystemChecks.MemoryStore { json = JsonUtility.ToJson(new TicketSave {
                    jobTripsLeft = TicketWallet.JobTrips, jobWageVersion = 1, jobCarrying = true, jobBoxId = "approach", jobProduct = position.Section.sku, jobUnits = 6 }) });
                hud.UseWalletForChecks(sample);
                At(position.Point);
                Check(work.CanReachTarget, "reachable " + position.Id);
                Check(work.TargetSectionId == position.Id || StockingLayout.ProductFor(work.TargetSectionId) == position.Section.sku, "the right product at " + position.Id);
                exercised++;
            }
            Debug.Log("PASS: " + exercised + " shelf spots reachable, each taking its own product.");
            return "PASS: clock-in/out, reachable job points, interrupted holds, release gating, menus, per-box pay, repeat shifts and range checks in Play mode.";
        }
        finally
        {
            work.ResetHold();
            hud.OpenShop(false);
            hud.UseWalletForChecks(previous);
            At(start);
        }
    }
}
