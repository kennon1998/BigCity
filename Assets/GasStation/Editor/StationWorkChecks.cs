using System;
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
            At(GameHud.BoxPoint);
            Check(work.CanReachTarget, "stockroom pickup point is reachable");
            Check(!work.HoldWork(true, .5f) && !work.Carrying, "short hold cannot pick up");
            work.HoldWork(false, 0);
            Check(!work.HoldWork(true, .9f), "released hold resets progress");
            Check(work.HoldWork(true, .4f) && work.Carrying && wallet.State.money == 0, "full hold picks up without paying");
            Check(!work.HoldWork(true, 5f) && wallet.State.money == 0, "holding key cannot repeat actions");
            Check(!hud.TryJobStep(), "cannot stock a shelf from the stockroom");
            hud.StartScratching();
            Check(!hud.ScratchOpen, "box must be put down before scratching");
            At(GameHud.ShelfPoint);
            Check(work.CanReachTarget, "stocking point is reachable");
            Check(!work.HoldWork(true, 2f), "new target still requires release");
            work.HoldWork(false, 0);
            Check(!work.HoldWork(true, .5f), "begin stocking");
            At(new Vector3(13, .2f, -24));
            Check(!work.HoldWork(true, 2f), "leaving target cancels stocking");
            At(GameHud.ShelfPoint);
            Check(!work.HoldWork(true, .8f), "returning starts a fresh hold");
            hud.OpenShop(true);
            work.Tick(null, true);
            hud.OpenShop(false);
            Check(!work.HoldWork(true, .8f), "opening a menu resets work progress");
            Check(work.HoldWork(true, .5f) && !work.Carrying && wallet.State.money == 100, "shelf delivery earns $1");
            Check(!work.HoldWork(true, 3f) && wallet.State.money == 100, "delivery cannot pay twice");
            At(new Vector3(7.3f, .2f, 10.5f));
            Check(!work.CanReachTarget, "cannot pick up through the stockroom wall");
            hud.ClockOut();
            Check(hud.JobActive, "clock-out requires the counter");
            At(StationWork.ClockPoint);
            hud.ClockOut();
            Check(!hud.JobActive && wallet.State.money == 100 && wallet.State.jobShiftEarnings == 100, "clock out keeps earned wages");
            Check(!work.HoldWork(true, 5f), "off-clock work cannot pay");
            hud.StartJob();
            Check(hud.JobActive && wallet.State.jobShiftEarnings == 0 && wallet.State.money == 100, "clock in for another shift");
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
