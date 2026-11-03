using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>The close-up scratch view. Three layers: printed ticket with paper under the foil, the hidden values as text, and a foil
/// layer the mouse wears away. A region uncovers itself once about 65% of it is gone. Scratching never affects the prize.</summary>
public class ScratchScreen : MonoBehaviour
{
    const int W = 512, H = 768;
    const float ClearAt = .65f;
    const int Brush = 19;

    GameHud hud;
    GameObject root;
    RectTransform cardRect;
    UnityEngine.UI.RawImage printLayer, foilLayer;
    TextMeshProUGUI title, result;
    UnityEngine.UI.Button collect;
    TextMeshProUGUI[] labels = new TextMeshProUGUI[0];
    Transform labelParent;
    RectTransform coin;
    AudioSource scrape, ding;
    bool announced;
    float scrapeLevel;

    Ticket ticket;
    Texture2D print, foil;
    Color32[] foilPixels, artPixels;
    byte[] regionOf;
    int[] regionTotal, regionCleared;
    Vector2 lastPaint;
    bool painting, dirty;

    public bool IsOpen => root != null && root.activeSelf;

    public void Build(GameHud owner, Transform parent)
    {
        hud = owner;
        root = GameHud.Panel("Scratch", parent, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color(.04f, .05f, .06f, .93f)).gameObject;
        root.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
        // A 2:3 card, as tall as the screen allows
        cardRect = GameHud.Rect("Card", root.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-250, 0), new Vector2(680, 1020));
        printLayer = cardRect.gameObject.AddComponent<UnityEngine.UI.RawImage>();
        printLayer.raycastTarget = false;
        labelParent = GameHud.Rect("Values", cardRect, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
        foilLayer = GameHud.Rect("Foil", cardRect, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero).gameObject.AddComponent<UnityEngine.UI.RawImage>();
        foilLayer.raycastTarget = false;

        var side = GameHud.Rect("Side", root.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, .5f), new Vector2(130, 0), new Vector2(600, 900));
        title = GameHud.Label("Title", side, new Vector2(0, 1), new Vector2(1, 1), new Vector2(.5f, 1), Vector2.zero, new Vector2(0, 300), "", 30f, Color.white, TextAlignmentOptions.TopLeft);
        result = GameHud.Label("Result", side, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(.5f, .5f), new Vector2(0, -20), new Vector2(0, 240), "", 46f, new Color(1f, .9f, .55f), TextAlignmentOptions.Left);
        GameHud.Label("Keys", side, new Vector2(0, 0), new Vector2(1, 0), new Vector2(.5f, 0), new Vector2(0, 110), new Vector2(0, 110), "<b>Hold left mouse</b> and scrub the foil\n<b>R</b> reveal all    <b>E</b> collect    <b>Esc</b> put it back", 26f, new Color(.8f, .8f, .8f), TextAlignmentOptions.BottomLeft);
        collect = GameHud.Button("Collect", side, new Vector2(0, 40), new Vector2(600, 84), "COLLECT", new Color(.16f, .55f, .25f), () => { if (ticket != null) hud.Collect(ticket); }, new Vector2(.5f, 0f));
        collect.GetComponentInChildren<TextMeshProUGUI>().fontSize = 34f;

        var c = GameHud.Panel("Coin", root.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(46, 46), new Color(.85f, .68f, .3f, .95f));
        coin = (RectTransform)c.transform;
        c.sprite = CircleSprite();
        scrape = gameObject.AddComponent<AudioSource>();
        scrape.clip = NoiseClip();
        scrape.loop = true;
        scrape.volume = 0f;
        scrape.spatialBlend = 0f;
        scrape.playOnAwake = false;
        ding = gameObject.AddComponent<AudioSource>();
        ding.playOnAwake = false;
        ding.spatialBlend = 0f;
        root.SetActive(false);
    }

    public void Open(Ticket t, Texture2D art)
    {
        ticket = t;
        announced = System.Array.TrueForAll(t.revealed, v => v);
        root.SetActive(true);
        scrape.Play();
        LoadLayers(t, art);
        BuildLabels(t);
        title.text = $"<size=48><b>{t.def.name}</b></size>\n{t.def.rule}";
        UpdateResult();
    }

    public void Close()
    {
        if (ticket != null && foil != null && Application.isPlaying) ticket.scratchedFoil = foil;   // keep progress on the ticket
        ticket = null;
        painting = false;
        scrape.Stop();
        root.SetActive(false);
    }

    void LoadLayers(Ticket t, Texture2D art)
    {
        // Downsample the printed art to the paint size, then paper over the foil areas for the bottom layer
        var src = art.GetPixels32();
        artPixels = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                artPixels[y * W + x] = src[(y * art.height / H) * art.width + x * art.width / W];
        var mask = Resources.Load<Texture2D>($"Tickets/{t.def.id}_regions").GetPixels32();
        regionOf = new byte[W * H];
        var printPixels = (Color32[])artPixels.Clone();
        var paper = new Color32(238, 228, 200, 255);
        int regionCount = 0;
        for (int i = 0; i < mask.Length; i++)
        {
            regionOf[i] = mask[i].r;
            if (mask[i].r > 0) { printPixels[i] = paper; regionCount = Mathf.Max(regionCount, mask[i].r); }
        }
        regionTotal = new int[regionCount + 1];
        regionCleared = new int[regionCount + 1];
        for (int i = 0; i < regionOf.Length; i++) regionTotal[regionOf[i]]++;

        print = new Texture2D(W, H, TextureFormat.RGBA32, false);
        print.SetPixels32(printPixels);
        print.Apply();
        printLayer.texture = print;

        foilPixels = new Color32[W * H];
        var keep = t.scratchedFoil != null ? t.scratchedFoil.GetPixels32() : null;
        for (int i = 0; i < foilPixels.Length; i++)
        {
            bool present = regionOf[i] > 0 && (keep == null || keep[i].a > 0);
            foilPixels[i] = new Color32(artPixels[i].r, artPixels[i].g, artPixels[i].b, present ? (byte)255 : (byte)0);
            if (regionOf[i] > 0 && !present) regionCleared[regionOf[i]]++;
        }
        foil = new Texture2D(W, H, TextureFormat.RGBA32, false);
        foil.SetPixels32(foilPixels);
        foil.Apply();
        foilLayer.texture = foil;
    }

    void BuildLabels(Ticket t)
    {
        foreach (Transform old in labelParent) Destroy(old.gameObject);
        labels = new TextMeshProUGUI[t.fields.Length];
        var sumX = new float[regionTotal.Length];
        var sumY = new float[regionTotal.Length];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int r = regionOf[y * W + x];
                if (r > 0) { sumX[r] += x; sumY[r] += y; }
            }
        for (int i = 0; i < t.fields.Length && i + 1 < regionTotal.Length; i++)
        {
            int r = i + 1;
            var pos = new Vector2(sumX[r] / regionTotal[r] / W, sumY[r] / regionTotal[r] / H);
            float size = t.def.mechanic == "match_target_number" ? (i == 0 ? 92f : 40f) : t.def.mechanic == "count_gold_teeth" ? 36f : t.def.mechanic == "sum_times_multiplier" ? 60f : 38f;
            var col = t.highlight[i] ? new Color(.72f, .1f, .08f) : new Color(.13f, .13f, .16f);
            var icon = TicketIcons.For(t.fields[i]);
            bool tooth = t.def.mechanic == "count_gold_teeth";
            var textPos = icon == null ? Vector2.zero : tooth ? new Vector2(0, -32) : new Vector2(26, 0);
            if (icon != null)
            {
                var ra = GameHud.Rect("Icon" + r, labelParent, pos, pos, new Vector2(.5f, .5f), tooth ? new Vector2(0, 16) : new Vector2(-54, 0), tooth ? new Vector2(70, 70) : new Vector2(66, 66)).gameObject.AddComponent<UnityEngine.UI.RawImage>();
                ra.texture = icon;
                ra.raycastTarget = false;
                size = tooth ? 25f : 30f;
            }
            var l = GameHud.Label("V" + r, labelParent, pos, pos, new Vector2(.5f, .5f), textPos, new Vector2(230, 150), t.fields[i], size, col);
            l.fontStyle = FontStyles.Bold;
            labels[i] = l;
        }
    }

    void Update()
    {
        if (!IsOpen || ticket == null) return;
        var mouse = Mouse.current;
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) RevealAll();
        if (Keyboard.current != null && collect.gameObject.activeSelf && (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.spaceKey.wasPressedThisFrame))
        {
            hud.Collect(ticket);
            return;
        }
        if (mouse != null)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.transform, mouse.position.ReadValue(), null, out var rootLocal);
            coin.anchoredPosition = rootLocal;
            if (mouse.leftButton.isPressed)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle(cardRect, mouse.position.ReadValue(), null, out var local);
                var size = cardRect.rect.size;
                var p = new Vector2((local.x / size.x + .5f) * W, (local.y / size.y + .5f) * H);
                PaintLine(painting ? lastPaint : p, p);
                lastPaint = p;
                painting = true;
            }
            else painting = false;
        }
        scrapeLevel = Mathf.MoveTowards(scrapeLevel, dirty ? .3f : 0f, Time.deltaTime * (dirty ? 3f : 2f));
        scrape.volume = scrapeLevel;
        if (dirty)
        {
            foil.SetPixels32(foilPixels);
            foil.Apply();
            dirty = false;
            UpdateResult();
        }
    }

    /// <summary>Scratches from a to b in texture pixels. Public so the automated checks can drive it.</summary>
    public void PaintLine(Vector2 a, Vector2 b)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / (Brush * .5f)));
        for (int s = 0; s <= steps; s++) PaintDot(Vector2.Lerp(a, b, s / (float)steps));
    }

    void PaintDot(Vector2 p)
    {
        int cx = Mathf.RoundToInt(p.x), cy = Mathf.RoundToInt(p.y);
        for (int y = Mathf.Max(0, cy - Brush); y <= Mathf.Min(H - 1, cy + Brush); y++)
            for (int x = Mathf.Max(0, cx - Brush); x <= Mathf.Min(W - 1, cx + Brush); x++)
            {
                int dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy > Brush * Brush) continue;
                // Rough, broken edge so it reads as scraped foil rather than a clean circle
                if (dx * dx + dy * dy > Brush * Brush * .55f && ((x * 7 + y * 13) ^ (x * y)) % 3 == 0) continue;
                int i = y * W + x;
                if (regionOf[i] == 0 || foilPixels[i].a == 0) continue;
                foilPixels[i].a = 0;
                dirty = true;
                int r = regionOf[i];
                regionCleared[r]++;
                if (!ticket.revealed[r - 1] && regionCleared[r] >= regionTotal[r] * ClearAt) ClearRegion(r);
            }
    }

    void ClearRegion(int r)
    {
        ticket.revealed[r - 1] = true;
        for (int i = 0; i < foilPixels.Length; i++)
            if (regionOf[i] == r) foilPixels[i].a = 0;
        dirty = true;
    }

    public void RevealAll()
    {
        for (int r = 1; r < regionTotal.Length; r++) ClearRegion(r);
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

    void UpdateResult()
    {
        int left = System.Array.FindAll(ticket.revealed, v => !v).Length;
        bool done = left == 0;
        if (done && !announced)
        {
            announced = true;
            ding.PlayOneShot(ResultClip(ticket.payout > 0));
        }
        collect.gameObject.SetActive(done);
        if (!done) { result.text = $"<size=32><color=#cccccc>{left} area{(left == 1 ? "" : "s")} left</color></size>"; return; }
        result.text = ticket.payout > 0
            ? $"<size=30><color=#dddddd>{ticket.summary}</color></size>\nYOU WIN {TicketGenerator.Money(ticket.payout)}"
            : $"<size=30><color=#dddddd>{ticket.summary}</color></size>\nNo prize";
    }
}
