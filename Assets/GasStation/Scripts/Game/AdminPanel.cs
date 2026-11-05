#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>F10 test panel: money, fly, no-clip, free tickets with a chosen result, and quick travel. Left out of release builds.</summary>
public sealed class AdminPanel : MonoBehaviour
{
    GameHud hud;
    bool open;
    string message = "";
    Vector2 scroll;

    public void Build(GameHud owner) => hud = owner;

    void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || hud.AnyMenuOpen) return;
        if (keyboard.f8Key.wasPressedThisFrame) ToggleFly();
        if (keyboard.f9Key.wasPressedThisFrame) ToggleNoClip();
        if (!keyboard.f10Key.wasPressedThisFrame) return;
        open = !open;
        hud.walker.inputLocked = open;
        hud.walker.SetCursorFree(open);
    }

    void ToggleFly()
    {
        if (hud.walker.NoClip) hud.walker.SetNoClip(false);
        else hud.walker.flying = !hud.walker.flying;
    }

    void ToggleNoClip() => hud.walker.SetNoClip(!hud.walker.NoClip);

    void OnGUI()
    {
        if (!open) return;
        GUI.matrix = Matrix4x4.Scale(Vector3.one * Mathf.Max(1, Screen.height / 1080f));
        GUILayout.BeginArea(new Rect(20, 20, 520, 860), "ADMIN PANEL (F10 closes)", GUI.skin.window);
        scroll = GUILayout.BeginScrollView(scroll);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button((hud.walker.flying ? "Fly: ON" : "Fly: OFF") + " (F8)")) ToggleFly();
        if (GUILayout.Button((hud.walker.NoClip ? "No-clip: ON" : "No-clip: OFF") + " (F9)")) ToggleNoClip();
        GUILayout.EndHorizontal();
        GUILayout.Label("Flying: Space goes up, Left Ctrl goes down, Shift goes faster.");
        GUILayout.Space(10);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Player model:", GUILayout.Width(110));
        var bodies = hud.walker.characters;
        for (int i = 0; i < bodies.Length; i++)
        {
            string label = bodies[i].name.Replace("Player_", "");
            if (GUILayout.Button(hud.walker.ActiveBody == bodies[i].transform ? "[" + label + "]" : label)) hud.walker.Select(i);
        }
        GUILayout.EndHorizontal();
        GUILayout.Space(10);
        var wallet = hud.Wallet;
        if (wallet == null)
            GUILayout.Label("The save didn't load, so money and tickets are unavailable.");
        else
        {
            GUILayout.Label("Cash: " + TicketGenerator.Money(wallet.State.money) + "    Pockets: " + wallet.Pocket.Length + "/" + GameHud.Slots);
            GUILayout.BeginHorizontal();
            foreach (long dollars in new long[] { 10, 50, 100, 1000 })
                if (GUILayout.Button("+$" + dollars)) Report(wallet.AdminSetMoney(wallet.State.money + dollars * 100, out var error), error);
            if (GUILayout.Button("Cash to $0")) Report(wallet.AdminSetMoney(0, out var error), error);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Empty pockets (no refund)")) Report(wallet.AdminClearPockets(out var error), error);

            GUILayout.Space(10);
            GUILayout.Label("Free ticket with a chosen result, then press F to scratch:");
            foreach (var def in wallet.Catalog.tickets)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(def.name, GUILayout.Width(150));
                var payouts = def.outcomes.Select(o => long.Parse(o.payout_cents, CultureInfo.InvariantCulture)).OrderBy(p => p).ToArray();
                foreach (long payout in payouts)
                    if (GUILayout.Button(TicketGenerator.Money(payout))) Give(def, payout);
                GUILayout.EndHorizontal();
            }
        }

        GUILayout.Space(10);
        GUILayout.Label("Go to:");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Manager")) Travel(StationWork.ClockPoint);
        if (GUILayout.Button("Ticket counter")) Travel(new Vector3(-6.2f, .2f, 3.3f));
        if (GUILayout.Button("Stockroom")) Travel(GameHud.BoxPoint);
        if (GUILayout.Button("Paper stand")) Travel(PaperRoute.StandPoint + new Vector3(0, .2f, -1.2f));
        if (GUILayout.Button("Fries in Bag clock")) Travel(FibJob.SpotOf(FibJob.Station.Clock) + Vector3.up * .2f);
        if (GUILayout.Button("Parking lot")) Travel(new Vector3(13f, .2f, -24f));
        GUILayout.EndHorizontal();
        GUILayout.Space(10);
        GUILayout.Label(message);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    void Report(bool ok, string error)
    {
        message = ok ? "Done." : error ?? "That didn't work.";
        hud.RefreshAll();
    }

    void Give(TicketDef def, long payout)
    {
        bool ok = hud.Wallet.AdminIssueTicket(def, payout, out var ticket, out var error);
        if (ok) hud.Select(System.Array.IndexOf(hud.Wallet.Pocket, ticket));
        message = ok ? $"{def.name} worth {TicketGenerator.Money(payout)} is in your pocket." : error;
        hud.RefreshAll();
    }

    void Travel(Vector3 point)
    {
        var controller = hud.walker.GetComponent<CharacterController>();
        controller.enabled = false;
        hud.walker.transform.position = point;
        controller.enabled = !hud.walker.NoClip;
        Physics.SyncTransforms();
        message = "Moved.";
    }
}
#endif
