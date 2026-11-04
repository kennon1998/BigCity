using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Static print, variable symbols, and independently scratchable foil. Only completed regions
/// become durable; partial strokes also survive putting a ticket back in the pocket.</summary>
public class ScratchScreen : MonoBehaviour
{
    const int W = TicketArt.Width, H = TicketArt.Height;
    const float ClearAt = .65f;
    GameHud hud;
    GameObject root;
    RectTransform cardRect, coin;
    UnityEngine.UI.RawImage printLayer, foilLayer;
    TextMeshProUGUI title, result, help;
    UnityEngine.UI.Button collect, helpButton, effectsButton, brushButton;
    Transform labelParent;
    RectTransform[] fieldViews;
    float[] pulses;
    AudioSource scrape, ding;
    TicketThrills thrills;
    TicketRush rush;
    RectTransform glowParent;
    UnityEngine.UI.Image[] glows;
    TextMeshProUGUI[] printedLabels;
    float[] hot;
    int streak;
    AudioClip neutralSound;
    Ticket ticket;
    TicketArt.Face face;
    Texture2D foil;
    Color32[] foilPixels;
    int[] regionCleared;
    Vector2 lastPaint, padCursor;
    bool painting, dirty, announced, padActive, textHelp, reducedEffects;
    int brushIndex = 1;
    static readonly int[] Brushes = { 12, 20, 30 };
    int Brush => Brushes[brushIndex];
    public bool IsOpen => root != null && root.activeSelf;

    public void Build(GameHud owner, Transform parent)
    {
        hud = owner;
        textHelp = PlayerPrefs.GetInt("Scratch.TextHelp", 0) != 0;
        reducedEffects = PlayerPrefs.GetInt("Scratch.ReducedEffects", 0) != 0;
        brushIndex = Mathf.Clamp(PlayerPrefs.GetInt("Scratch.Brush", 1), 0, 2);
        root = GameHud.Panel("Scratch", parent, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color(.025f, .035f, .045f, .99f)).gameObject;
        root.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
        cardRect = GameHud.Rect("Card", root.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-390, 0), new Vector2(640, 960));
        printLayer = cardRect.gameObject.AddComponent<UnityEngine.UI.RawImage>(); printLayer.raycastTarget = false;
        labelParent = GameHud.Rect("Values", cardRect, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
        foilLayer = GameHud.Rect("Foil", cardRect, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject.AddComponent<UnityEngine.UI.RawImage>();
        foilLayer.raycastTarget = false;
        glowParent = GameHud.Rect("Tease", cardRect, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
        var side = GameHud.Rect("Side", root.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, .5f), new Vector2(20, 0), new Vector2(720, 960));
        title = GameHud.Label("Title", side, new Vector2(0, 1), Vector2.one, new Vector2(.5f, 1), Vector2.zero, new Vector2(0, 145), "", 30, Color.white, TextAlignmentOptions.TopLeft);
        result = GameHud.Label("Result", side, new Vector2(0, 1), Vector2.one, new Vector2(.5f, 1), new Vector2(0, -170), new Vector2(0, 215), "", 35, new Color(1, .9f, .6f), TextAlignmentOptions.TopLeft);
        help = GameHud.Label("Help", side, new Vector2(0, 1), Vector2.one, new Vector2(.5f, 1), new Vector2(0, -405), new Vector2(0, 145), "", 25, new Color(.85f, .87f, .9f), TextAlignmentOptions.TopLeft);
        GameHud.Label("Keys", side, Vector2.zero, Vector2.right, new Vector2(.5f, 0), new Vector2(0, 275), new Vector2(0, 100),
            "Hold and drag to scratch. Areas finish at 65%.\nMouse / touch · Stick + A\nR / X reveal all · E / Y collect · Esc / B put back", 24, new Color(.75f, .78f, .82f), TextAlignmentOptions.BottomLeft);
        var blue = new Color(.18f, .3f, .4f);
        GameHud.Button("RevealAll", side, new Vector2(-185, 220), new Vector2(350, 64), "REVEAL ALL", blue, RevealAll, new Vector2(.5f, 0));
        GameHud.Button("PutBack", side, new Vector2(185, 220), new Vector2(350, 64), "PUT BACK IN POCKET", blue, hud.CloseScratch, new Vector2(.5f, 0));
        helpButton = GameHud.Button("TextHelp", side, new Vector2(-245, 140), new Vector2(230, 54), "", blue, () => { textHelp = !textHelp; PlayerPrefs.SetInt("Scratch.TextHelp", textHelp ? 1 : 0); UpdateResult(); }, new Vector2(.5f, 0));
        effectsButton = GameHud.Button("Effects", side, new Vector2(0, 140), new Vector2(230, 54), "", blue, () => { reducedEffects = !reducedEffects; PlayerPrefs.SetInt("Scratch.ReducedEffects", reducedEffects ? 1 : 0); SyncRush(); UpdateResult(); }, new Vector2(.5f, 0));
        brushButton = GameHud.Button("Brush", side, new Vector2(245, 140), new Vector2(230, 54), "", blue, () => { brushIndex = (brushIndex + 1) % 3; PlayerPrefs.SetInt("Scratch.Brush", brushIndex); UpdateResult(); }, new Vector2(.5f, 0));
        collect = GameHud.Button("Collect", side, new Vector2(0, 48), new Vector2(720, 80), "COLLECT", new Color(.13f, .45f, .28f), () => hud.Collect(ticket), new Vector2(.5f, 0));
        var c = GameHud.Panel("Coin", root.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(46, 46), new Color(.85f, .68f, .3f, .95f));
        coin = (RectTransform)c.transform; c.sprite = CircleSprite();
        scrape = gameObject.AddComponent<AudioSource>(); scrape.clip = NoiseClip(); scrape.loop = true; scrape.volume = 0; scrape.spatialBlend = 0; scrape.playOnAwake = false;
        ding = gameObject.AddComponent<AudioSource>(); ding.playOnAwake = false; ding.spatialBlend = 0;
        neutralSound = ResultClip(false);
        rush = gameObject.AddComponent<TicketRush>();
        rush.Build(root.transform, cardRect);
        thrills = gameObject.AddComponent<TicketThrills>();
        thrills.Build(root.transform, cardRect);
        root.SetActive(false);
    }

    public void Open(Ticket t)
    {
        if (IsOpen) Close();
        ticket = t;
        face = TicketArt.Get(t.definitionId);
        if (face.totals.Length != t.fields.Length) throw new InvalidOperationException("Ticket art and rules disagree.");
        announced = t.Ready;
        root.SetActive(true);
        printLayer.texture = face.paper;
        regionCleared = new int[t.fields.Length];
        foilPixels = new Color32[W * H];
        for (int i = 0; i < foilPixels.Length; i++)
        {
            int r = face.regions[i] - 1;
            bool covered = r >= 0 && !t.revealed[r] && (t.scratchMask == null || t.scratchMask[i] != 0);
            foilPixels[i] = TicketArt.Foil(i % W, i / W);
            if (!covered) { foilPixels[i].a = 0; if (r >= 0) regionCleared[r]++; }
        }
        foil = TicketArt.Texture("Scratch foil", foilPixels, W, H); foilLayer.texture = foil;
        BuildLabels();
        title.text = $"<size=50><b>{t.def.name.ToUpperInvariant()}</b></size>\n{GameHud.ShortRule(t.definitionId)}";
        padCursor = RectTransformUtility.WorldToScreenPoint(null, cardRect.position);
        painting = dirty = padActive = false;
        scrape.volume = 0; scrape.Play();
        SyncRush();
        UpdateResult();
    }
    void SyncRush()
    {
        if (ticket == null) return;
        rush.Stop();
        if (!reducedEffects && !ticket.Ready) rush.Begin(Enumerable.Range(0, ticket.fields.Length).Count(i => ticket.revealed[i] && ticket.highlight[i]));
    }
    public void Close()
    {
        thrills.Stop();
        rush.Stop();
        if (ticket != null && !ticket.settled && foilPixels != null)
        {
            ticket.scratchMask = new byte[foilPixels.Length];
            for (int i = 0; i < foilPixels.Length; i++) ticket.scratchMask[i] = foilPixels[i].a;
        }
        ticket = null; painting = false;
        scrape.Stop(); root.SetActive(false);
        foilLayer.texture = null;
        if (foil != null) Destroy(foil);
        foil = null;
    }

    void BuildLabels()
    {
        foreach (Transform old in labelParent) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
        fieldViews = new RectTransform[ticket.fields.Length]; pulses = new float[ticket.fields.Length];
        foreach (Transform old in glowParent) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
        var slots = TicketArt.PrintedSlots(ticket.definitionId);
        printedLabels = new TextMeshProUGUI[slots.Length];
        for (int i = 0; i < slots.Length; i++)
        {
            var at = new Vector2(slots[i].center.x / 1024f, 1f - slots[i].center.y / 1536f);
            var size = Vector2.Scale(new Vector2(slots[i].width / 1024f, slots[i].height / 1536f), cardRect.sizeDelta);
            printedLabels[i] = GameHud.Label("Printed" + i, labelParent, at, at, new Vector2(.5f, .5f), Vector2.zero, size, "", size.y * .72f, Color.white);
            printedLabels[i].fontStyle = FontStyles.Bold;
        }
        glows = new UnityEngine.UI.Image[ticket.fields.Length]; hot = new float[ticket.fields.Length];
        for (int i = 0; i < glows.Length; i++)
        {
            Vector2 glowSize = Vector2.Scale(face.sizes[i], cardRect.sizeDelta) + Vector2.one * 14;
            glows[i] = GameHud.Panel("Glow" + i, glowParent, face.centers[i], face.centers[i], new Vector2(.5f, .5f), Vector2.zero, glowSize, Color.clear);
        }
        for (int i = 0; i < ticket.fields.Length; i++)
        {
            Vector2 size = Vector2.Scale(face.sizes[i], cardRect.sizeDelta);
            var field = GameHud.Rect("Field" + i, labelParent, face.centers[i], face.centers[i], new Vector2(.5f, .5f), Vector2.zero, size);
            fieldViews[i] = field;
            string value = ticket.fields[i];
            bool leaf = ticket.definitionId == "luck_ish" && i < 4;
            var icon = TicketIcons.For(leaf ? (value == "$0" ? "EMPTY" : "STACK") : value);
            if (icon != null)
            {
                float s = Mathf.Min(size.x, size.y) * (leaf ? .52f : .82f);
                var ra = GameHud.Rect("Symbol", field, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, leaf ? size.y * .22f : 0), new Vector2(s, s)).gameObject.AddComponent<UnityEngine.UI.RawImage>();
                ra.texture = icon; ra.raycastTarget = false;
                if (!leaf) continue; // Pictograms carry the play fields; names are in optional help.
            }
            float font = ticket.definitionId == "big_maybe" ? (i == 0 ? size.y * .68f : size.y * .39f)
                : leaf ? size.y * .34f : size.y * .66f;
            var label = GameHud.Label("Value", field, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), new Vector2(0, leaf ? -size.y * .25f : 0),
                leaf ? new Vector2(0, -size.y * .45f) : new Vector2(-6, -4), value.Replace("x", "×"), font, new Color(.045f, .075f, .12f));
            label.fontStyle = FontStyles.Bold; label.enableAutoSizing = true; label.fontSizeMax = font; label.fontSizeMin = font * .7f;
        }
    }

    void Update()
    {
        if (!IsOpen || ticket == null) return;
        var kb = Keyboard.current; var pad = Gamepad.current; var mouse = Mouse.current;
        if ((kb?.escapeKey.wasPressedThisFrame ?? false) || (pad?.buttonEast.wasPressedThisFrame ?? false)) { hud.CloseScratch(); return; }
        if (thrills.Playing)
        {
            scrape.volume = 0;
            Tease();
            if ((mouse?.leftButton.wasPressedThisFrame ?? false) || (kb?.spaceKey.wasPressedThisFrame ?? false) || (kb?.eKey.wasPressedThisFrame ?? false)
                || (kb?.enterKey.wasPressedThisFrame ?? false) || (pad?.buttonSouth.wasPressedThisFrame ?? false) || (pad?.buttonNorth.wasPressedThisFrame ?? false)) thrills.Skip();
            return;
        }
        if ((kb?.rKey.wasPressedThisFrame ?? false) || (pad?.buttonWest.wasPressedThisFrame ?? false)) RevealAll();
        if (ticket == null) return;
        if (ticket.Ready && ((kb?.eKey.wasPressedThisFrame ?? false) || (kb?.enterKey.wasPressedThisFrame ?? false) || (pad?.buttonNorth.wasPressedThisFrame ?? false))) { hud.Collect(ticket); return; }
        if (mouse != null && mouse.delta.ReadValue().sqrMagnitude > 1) padActive = false;
        if (pad != null && pad.leftStick.ReadValue().sqrMagnitude > .01f) { padActive = true; padCursor += pad.leftStick.ReadValue() * (Screen.width * .65f * Time.unscaledDeltaTime); }
        padCursor = new Vector2(Mathf.Clamp(padCursor.x, 0, Screen.width), Mathf.Clamp(padCursor.y, 0, Screen.height));
        Vector2 pointer = padActive ? padCursor : mouse?.position.ReadValue() ?? padCursor;
        bool pressed = padActive ? pad.buttonSouth.isPressed : (mouse?.leftButton.isPressed ?? false);
        var touch = Touchscreen.current?.primaryTouch;
        if (touch != null && touch.press.isPressed) { pointer = touch.position.ReadValue(); pressed = true; }
        RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.transform, pointer, null, out var rootLocal);
        coin.anchoredPosition = rootLocal;
        coin.gameObject.SetActive(RectTransformUtility.RectangleContainsScreenPoint(cardRect, pointer));
        if (pressed && RectTransformUtility.RectangleContainsScreenPoint(cardRect, pointer))
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(cardRect, pointer, null, out var local);
            var p = new Vector2((local.x / cardRect.rect.width + .5f) * W, (local.y / cardRect.rect.height + .5f) * H);
            bool before = dirty;
            dirty = false;
            PaintLine(painting ? lastPaint : p, p); lastPaint = p; painting = true;
            if (dirty && !reducedEffects) rush.Scratch(rootLocal);
            dirty |= before;
        }
        else painting = false;
        scrape.volume = Mathf.MoveTowards(scrape.volume, dirty && !reducedEffects ? .24f : 0, Time.unscaledDeltaTime * 3);
        if (dirty && ticket != null) Flush();
        if (ticket != null) Tease();
        if (fieldViews != null)
            for (int i = 0; i < fieldViews.Length; i++)
            {
                pulses[i] = Mathf.Max(0, pulses[i] - Time.unscaledDeltaTime * 4);
                fieldViews[i].localScale = Vector3.one * (1 + (reducedEffects ? 0 : Mathf.Sin(pulses[i] * Mathf.PI) * .08f));
            }
    }

    public void PaintLine(Vector2 a, Vector2 b)
    {
        if (ticket == null) return;
        a = new Vector2(Mathf.Clamp(a.x, -Brush, W + Brush), Mathf.Clamp(a.y, -Brush, H + Brush));
        b = new Vector2(Mathf.Clamp(b.x, -Brush, W + Brush), Mathf.Clamp(b.y, -Brush, H + Brush));
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / (Brush * .5f)));
        for (int s = 0; s <= steps && ticket != null; s++) PaintDot(Vector2.Lerp(a, b, s / (float)steps));
    }
    void PaintDot(Vector2 p)
    {
        int cx = Mathf.RoundToInt(p.x), cy = Mathf.RoundToInt(p.y);
        for (int y = Mathf.Max(0, cy - Brush); y <= Mathf.Min(H - 1, cy + Brush); y++)
            for (int x = Mathf.Max(0, cx - Brush); x <= Mathf.Min(W - 1, cx + Brush); x++)
            {
                int dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy > Brush * Brush) continue;
                if (dx * dx + dy * dy > Brush * Brush * .6f && ((x * 7 + y * 13) ^ (x * y)) % 3 == 0) continue;
                int i = y * W + x, r = face.regions[i] - 1;
                if (r < 0 || foilPixels[i].a == 0) continue;
                foilPixels[i].a = 0; dirty = true; regionCleared[r]++;
                if (!ticket.revealed[r] && regionCleared[r] >= face.totals[r] * ClearAt)
                {
                    if (!hud.RevealRegion(ticket, r)) { hud.CloseScratch(); return; }
                    ClearVisualRegion(r);
                    if (!reducedEffects)      // each find climbs in pitch, so a good run sounds like it's building
                    {
                        ding.pitch = 1 + ticket.revealed.Count(v => v) * .07f;
                        ding.PlayOneShot(neutralSound, .55f);
                        if (ticket.highlight[r]) rush.Hit(FieldOnScreen(r), HitLabel(r));
                    }
                }
            }
    }
    Vector2 FieldOnScreen(int r) => cardRect.anchoredPosition + Vector2.Scale(face.centers[r] - Vector2.one * .5f, cardRect.sizeDelta);

    // The prize itself when this spot shows one, otherwise a plain cheer.
    string HitLabel(int r)
    {
        string value = ticket.fields[r];
        int money = value.IndexOf('$');
        return money >= 0 ? "+" + value.Substring(money) : "HIT!";
    }

    void ClearVisualRegion(int r)
    {
        regionCleared[r] = face.totals[r];
        for (int i = 0; i < foilPixels.Length; i++) if (face.regions[i] == r + 1) foilPixels[i].a = 0;
        pulses[r] = 1; dirty = true;
    }
    public void RevealAll()
    {
        if (ticket == null) return;
        if (!hud.RevealAll(ticket)) { hud.CloseScratch(); return; }
        for (int r = 0; r < ticket.fields.Length; r++) ClearVisualRegion(r);
        Flush();
    }
    public void Flush()
    {
        if (ticket == null || foil == null) return;
        foil.SetPixels32(foilPixels); foil.Apply(); dirty = false; UpdateResult();
    }

    // Crossword letters light as they're found, and go green once their whole word is done.
    void RefreshPrinted()
    {
        if (printedLabels.Length == 0) return;
        var words = ticket.printed.Take(TicketGenerator.CrossWordCount).ToArray();
        var doneLetters = new string(words.Where(w => w.All(FoundLetter)).SelectMany(w => w).ToArray());
        for (int i = 0; i < printedLabels.Length; i++)
        {
            var row = new System.Text.StringBuilder("<mspace=1.25em>");
            foreach (char c in ticket.printed[TicketGenerator.CrossWordCount + i])
            {
                if (c == '.') row.Append(' ');
                else if (doneLetters.IndexOf(c) >= 0) row.Append("<color=#7CFFA0>").Append(c).Append("</color>");
                else if (FoundLetter(c)) row.Append("<color=#FFD23F>").Append(c).Append("</color>");
                else row.Append("<color=#5F7FA8>").Append(c).Append("</color>");
            }
            printedLabels[i].text = row.ToString();
        }
    }
    bool FoundLetter(char letter)
    {
        for (int i = 0; i < ticket.fields.Length; i++)
            if (ticket.revealed[i] && ticket.fields[i][0] == letter) return true;
        return false;
    }

    void UpdateResult()
    {
        if (ticket == null) return;
        RefreshPrinted();
        helpButton.GetComponentInChildren<TextMeshProUGUI>().text = "TEXT HELP: " + (textHelp ? "ON" : "OFF");
        effectsButton.GetComponentInChildren<TextMeshProUGUI>().text = "EFFECTS: " + (reducedEffects ? "LOW" : "ON");
        brushButton.GetComponentInChildren<TextMeshProUGUI>().text = "BRUSH: " + new[] { "SMALL", "MEDIUM", "LARGE" }[brushIndex];
        collect.gameObject.SetActive(ticket.Ready && !thrills.Playing);
        int revealed = ticket.revealed.Count(v => v);
        if (!ticket.Ready)
            result.text = $"<b>{revealed} / {ticket.fields.Length} AREAS REVEALED</b>\n<size=28>{LiveProgress()}</size>";
        else
        {
            long net = ticket.Total - ticket.price;
            string heading = net > 0 ? $"NET +{TicketGenerator.Money(net)}" : net == 0 ? "STAKE RETURNED" : ticket.Total > 0 ? "PARTIAL RETURN" : "NO PRIZE THIS TIME";
            result.text = $"<b>{heading}</b>\n<size=27>Prize {TicketGenerator.Money(ticket.Total)}\nTicket cost {TicketGenerator.Money(ticket.price)} · Net {(net < 0 ? "-" : "+")}{TicketGenerator.Money(Math.Abs(net))}\n+1 album progress</size>";
            collect.GetComponentInChildren<TextMeshProUGUI>().text = $"COLLECT {TicketGenerator.Money(ticket.Total)} / FINISH TICKET";
            if (!announced)
            {
                announced = true;
                streak = net > 0 ? streak + 1 : 0;
                ding.pitch = 1;
                rush.Stop();
                if (!reducedEffects) { thrills.Play(ticket.Total, ticket.price, streak, UpdateResult); collect.gameObject.SetActive(false); }
            }
        }
        help.text = textHelp ? TextHelp()
            : ticket.definitionId == "gold_teeth" ? "GOLD TEETH / PRIZE\n0–2: $0    3: $2    4: $4    5: $8\n6: $20    7: $50    8: $100\nThe tiers do not stack."
            : "Results are fixed when you buy.\nScratch order and Reveal All pay the same.\nPut it back at any time. Finished areas are saved.";
        help.fontSize = textHelp ? 22 : 25;
    }
    // Glows the foil that could pay off next, judged only from what the player has already uncovered.
    void Tease()
    {
        for (int i = 0; i < glows.Length; i++) hot[i] = 0;
        if (!reducedEffects && !ticket.Ready)
        {
            MarkHot();
            rush.Report(ticket.revealed.Count(v => !v), hot.Any(h => h > 0));
        }
        float beat = .5f + .5f * Mathf.Sin(Time.unscaledTime * 7);
        for (int i = 0; i < glows.Length; i++)
            glows[i].color = new Color(1, .75f, .15f, ticket.revealed[i] ? 0 : hot[i] * (.14f + .3f * beat));
    }

    void MarkHot()
    {
        bool Seen(int i) => ticket.revealed[i];
        var f = ticket.fields;
        switch (ticket.definitionId)
        {
            case "double_oops":
                for (int row = 0; row < 6; row += 3)
                {
                    if (Seen(row) != Seen(row + 1)) hot[Seen(row) ? row + 1 : row] = 1;
                    else if (Seen(row) && f[row] == f[row + 1]) hot[row + 2] = 1;
                }
                break;
            case "gold_teeth":
                if (f.Where((v, i) => Seen(i) && v == "GOLD").Count() >= 3) for (int i = 0; i < f.Length; i++) hot[i] = 1;
                break;
            case "big_maybe":
                if (Seen(0)) for (int i = 1; i < f.Length; i++) hot[i] = .6f;
                break;
            case "luck_ish":
                if (Enumerable.Range(0, 4).Any(i => Seen(i) && f[i] != "$0")) hot[4] = 1;
                break;
            case "stash_house":
                if (Enumerable.Range(3, 5).Any(Seen)) for (int i = 8; i < 20; i++) hot[i] = .5f;
                break;
            case "spin_the_block":
                if (Seen(0)) for (int i = 1; i < f.Length; i++) hot[i] = .5f;
                break;
            case "cross_town":
                foreach (var word in ticket.printed.Take(TicketGenerator.CrossWordCount))
                    if (word.Count(c => !FoundLetter(c)) == 1) for (int i = 0; i < f.Length; i++) hot[i] = .5f;
                break;
            case "redline_sevens":
                for (int row = 0; row < 20; row += 4)
                {
                    var open = new[] { row, row + 1, row + 2 }.Where(Seen).ToArray();
                    if (open.Length == 2 && f[open[0]] == f[open[1]]) hot[new[] { row, row + 1, row + 2 }.First(i => !Seen(i))] = 1;
                    if (open.Length == 3 && f[row] == f[row + 1] && f[row + 1] == f[row + 2]) hot[row + 3] = 1;
                }
                var nitroOpen = new[] { 20, 21, 22 }.Where(Seen).ToArray();
                if (nitroOpen.Length > 0 && nitroOpen.Length < 3 && nitroOpen.All(i => f[i] == "BOLT"))
                    foreach (int i in new[] { 20, 21, 22 }) if (!Seen(i)) hot[i] = 1;
                break;
        }
    }

    string TextHelp()
    {
        var entries = ticket.fields.Select((v, i) => $"{i + 1}. {(ticket.revealed[i] ? Friendly(v) : "Covered")}").ToArray();
        return string.Join("\n", Enumerable.Range(0, (entries.Length + 1) / 2).Select(row =>
            entries[row * 2] + (row * 2 + 1 < entries.Length ? "    |    " + entries[row * 2 + 1] : "")));
    }
    static string Friendly(string value)
    {
        switch (value) { case "GOLD": return "Gold tooth"; case "GAP": return "Empty socket"; case "COIN": return "Coin"; case "STAR": return "Star"; case "BOLT": return "Lightning bolt"; case "BELL": return "Bell"; default: return value.Replace("\n", " / ").Replace("x", "×"); }
    }
    string LiveProgress()
    {
        bool Seen(int i) => ticket.revealed[i];
        switch (ticket.definitionId)
        {
            case "double_oops":
                var rows = new string[2];
                for (int row = 0; row < rows.Length; row++)
                {
                    int firstSymbol = row * 3;
                    string prefix = $"Row {row + 1}: ";
                    if (!Seen(firstSymbol) || !Seen(firstSymbol + 1))
                        rows[row] = prefix + "reveal both symbols";
                    else if (ticket.fields[firstSymbol] != ticket.fields[firstSymbol + 1])
                        rows[row] = prefix + "no pair";
                    else if (Seen(firstSymbol + 2))
                        rows[row] = prefix + "pair! " + ticket.fields[firstSymbol + 2];
                    else
                        rows[row] = prefix + "pair! Reveal the prize";
                }
                return string.Join("\n", rows);
            case "gold_teeth":
                return $"{ticket.fields.Where((value, i) => Seen(i) && value == "GOLD").Count()} gold teeth uncovered";
            case "big_maybe":
                if (!Seen(0)) return "Reveal the big number to compare your finds.";
                bool matchRevealed = Enumerable.Range(1, 6)
                    .Any(i => Seen(i) && ticket.fields[i].Split('\n')[0] == ticket.fields[0]);
                string progress = matchRevealed ? "Matching number uncovered!" : "Keep looking for the match.";
                return $"Target: {ticket.fields[0]}\n{progress}";
            case "cross_town":
                return $"Words finished: {ticket.printed.Take(TicketGenerator.CrossWordCount).Count(w => w.All(FoundLetter))} of 6\n{ticket.revealed.Count(v => v)} of 16 letters found";
            case "stash_house":
                return $"Cash boxes open: {Enumerable.Range(0, 3).Count(i => Seen(i) && ticket.fields[i] != "EMPTY")}\nWinning spots show as you uncover them.";
            case "spin_the_block":
                return Seen(0) ? $"The wheel: {ticket.fields[0].Replace('\n', ' ')}\nDo your bets fit?" : "Uncover the wheel to see where it landed.";
            case "redline_sevens":
                int spinsWon = 0;
                for (int row = 0; row < 20; row += 4)
                    if (Seen(row) && Seen(row + 1) && Seen(row + 2) && ticket.fields[row] == ticket.fields[row + 1] && ticket.fields[row + 1] == ticket.fields[row + 2]) spinsWon++;
                return $"Winning spins: {spinsWon}\nThree bolts in Nitro double it all.";
            default:
                long sum = Enumerable.Range(0, 4).Where(Seen).Sum(i => TicketGenerator.ParseMoney(ticket.fields[i]));
                return $"Uncovered leaves: {TicketGenerator.Money(sum)}\nMultiplier: {(Seen(4) ? ticket.fields[4].Replace("x", "×") : "covered")}";
        }
    }
    static Sprite CircleSprite()
    {
        const int s = 64;
        var t = new Texture2D(s, s, TextureFormat.RGBA32, false);
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = new Vector2(x - s / 2f + .5f, y - s / 2f + .5f).magnitude;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(s / 2f - d)) * (d > s / 2f - 6f ? new Color(.8f, .8f, .8f, 1f) : Color.white));
            }
        t.Apply();
        return Sprite.Create(t, new Rect(0, 0, s, s), new Vector2(.5f, .5f));
    }

    static AudioClip NoiseClip()
    {
        // Dry, papery scratch: filtered noise with a quick rough flutter
        const int rate = 44100;
        var d = new float[rate];
        var r = new System.Random(4);
        float low = 0f;
        for (int i = 0; i < d.Length; i++)
        {
            float n = (float)r.NextDouble() * 2f - 1f;
            low += (n - low) * .35f;
            float flutter = .6f + .4f * Mathf.Sin(i * .0041f) * Mathf.Sin(i * .0173f);
            d[i] = (n - low) * flutter * .5f;
        }
        var c = AudioClip.Create("Scrape", d.Length, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

    static AudioClip ResultClip(bool win)
    {
        const int rate = 44100;
        var notes = win ? new[] { 660f, 880f, 1320f } : new[] { 330f };
        int len = rate / 8;
        var d = new float[len * notes.Length + rate / 6];
        for (int n = 0; n < notes.Length; n++)
            for (int i = 0; i < len + rate / 6 && n * len + i < d.Length; i++)
                d[n * len + i] += Mathf.Sin(2f * Mathf.PI * notes[n] * i / rate) * Mathf.Exp(-i / (rate * .09f)) * .28f;
        var c = AudioClip.Create("Result", d.Length, 1, rate, false);
        c.SetData(d, 0);
        return c;
    }

}
