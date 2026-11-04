using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The feeling while scratching: foil sparks, a pop and a shake on each winning spot, a heartbeat that speeds up as
/// wins build, and a drum roll on the last spot. Presentation only; the result was fixed at purchase.</summary>
public class TicketRush : MonoBehaviour
{
    const int SparkCount = 48, PopCount = 8;

    Image dim, flash, heatFill;
    GameObject heatBar;
    TextMeshProUGUI lastSpot;
    RectTransform card;
    Vector2 cardHome;
    Vector3 cardScale;
    AudioSource audioOut, roll;
    AudioClip heartbeat, hitSound;

    readonly RectTransform[] sparks = new RectTransform[SparkCount];
    readonly Vector2[] sparkSpeed = new Vector2[SparkCount];
    readonly float[] sparkLife = new float[SparkCount];
    int nextSpark;

    readonly TextMeshProUGUI[] pops = new TextMeshProUGUI[PopCount];
    readonly float[] popLife = new float[PopCount];
    int nextPop;

    bool active, finalSpot;
    int hits;
    float heat, targetHeat, shake, flashLevel, nextBeat;

    public void Build(Transform root, RectTransform cardRect)
    {
        card = cardRect;
        cardHome = card.anchoredPosition;
        cardScale = card.localScale;
        dim = GameHud.Panel("RushDim", root, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, Color.clear);
        dim.transform.SetSiblingIndex(0);     // behind the card, so the room falls away and the ticket stays bright
        flash = GameHud.Panel("RushFlash", root, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, Color.clear);

        var bar = GameHud.Panel("HeatBar", root, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-750, 0), new Vector2(46, 760), new Color(.04f, .05f, .07f, .9f));
        heatBar = bar.gameObject;
        heatFill = GameHud.Panel("Fill", bar.transform, Vector2.zero, new Vector2(1, 0), new Vector2(.5f, 0), Vector2.zero, new Vector2(-10, 0), new Color(1, .5f, .1f));
        var label = GameHud.Label("Heat", bar.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 0), new Vector2(0, 8), new Vector2(120, 40), "HEAT", 28, new Color(1, .7f, .3f));
        label.fontStyle = FontStyles.Bold;

        lastSpot = GameHud.Label("LastSpot", root, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-390, 510), new Vector2(640, 70), "LAST SPOT!", 58, new Color(1, .86f, .3f));
        lastSpot.fontStyle = FontStyles.Bold;

        for (int i = 0; i < SparkCount; i++)
        {
            var image = GameHud.Panel("Spark", root, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(7, 7), new Color(.95f, .93f, .8f));
            sparks[i] = image.rectTransform;
            image.gameObject.SetActive(false);
        }
        for (int i = 0; i < PopCount; i++)
        {
            pops[i] = GameHud.Label("Pop", root, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, new Vector2(420, 110), "", 74, new Color(1, .86f, .25f));
            pops[i].fontStyle = FontStyles.Bold;
            pops[i].gameObject.SetActive(false);
        }

        audioOut = gameObject.AddComponent<AudioSource>();
        audioOut.playOnAwake = false;
        audioOut.spatialBlend = 0;
        roll = gameObject.AddComponent<AudioSource>();
        roll.playOnAwake = false;
        roll.spatialBlend = 0;
        roll.loop = true;
        roll.clip = DrumRoll();
        heartbeat = Heartbeat();
        hitSound = HitSound();
        Hide();
    }

    public void Begin(int startingHits)
    {
        active = true;
        hits = startingHits;
        heat = 0;
        finalSpot = false;
        nextBeat = 0;
        heatBar.SetActive(true);
    }

    public void Stop()
    {
        active = false;
        Hide();
    }

    void Hide()
    {
        finalSpot = false;
        heat = targetHeat = shake = flashLevel = 0;
        roll.Stop();
        card.anchoredPosition = cardHome;
        card.localScale = cardScale;
        dim.color = flash.color = Color.clear;
        heatBar.SetActive(false);
        lastSpot.gameObject.SetActive(false);
        for (int i = 0; i < SparkCount; i++) { sparkLife[i] = 0; sparks[i].gameObject.SetActive(false); }
        for (int i = 0; i < PopCount; i++) { popLife[i] = 0; pops[i].gameObject.SetActive(false); }
    }

    /// <summary>Tells the rush how the ticket stands. Only uses what the player has already uncovered.</summary>
    public void Report(int covered, bool somethingHot)
    {
        targetHeat = Mathf.Clamp01(hits * .22f + (somethingHot ? .2f : 0));
        bool last = covered == 1;
        if (last != finalSpot)
        {
            finalSpot = last;
            lastSpot.gameObject.SetActive(last);
            if (last) { roll.volume = 0; roll.Play(); } else roll.Stop();
        }
    }

    public void Scratch(Vector2 at)
    {
        for (int n = 0; n < 2; n++)
        {
            int i = nextSpark;
            nextSpark = (nextSpark + 1) % SparkCount;
            sparks[i].gameObject.SetActive(true);
            sparks[i].anchoredPosition = at;
            sparkSpeed[i] = new Vector2(Random.Range(-260f, 260f), Random.Range(80f, 420f));
            sparkLife[i] = Random.Range(.25f, .55f);
        }
    }

    public void Hit(Vector2 at, string amount)
    {
        hits++;
        shake = 1;
        flashLevel = 1;
        audioOut.pitch = 1 + Mathf.Min(hits, 8) * .09f;
        audioOut.PlayOneShot(hitSound);
        int i = nextPop;
        nextPop = (nextPop + 1) % PopCount;
        pops[i].text = amount;
        pops[i].gameObject.SetActive(true);
        pops[i].rectTransform.anchoredPosition = at;
        popLife[i] = 1;
    }

    void Update()
    {
        if (!active) return;
        float dt = Time.unscaledDeltaTime;
        heat = Mathf.MoveTowards(heat, targetHeat, dt * .7f);
        heatFill.rectTransform.sizeDelta = new Vector2(-10, 760 * heat);

        float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * (4 + heat * 9));
        dim.color = new Color(.18f * heat, .03f * heat, 0, .25f + heat * .35f + (finalSpot ? .3f : 0));
        heatFill.color = Color.Lerp(new Color(1, .5f, .1f), new Color(1, .15f, .05f), heat * pulse);

        flashLevel = Mathf.MoveTowards(flashLevel, 0, dt * 4);
        flash.color = new Color(1, .8f, .25f, flashLevel * .28f);

        shake = Mathf.MoveTowards(shake, 0, dt * 3.5f);
        card.anchoredPosition = cardHome + new Vector2(Mathf.Sin(Time.unscaledTime * 71), Mathf.Sin(Time.unscaledTime * 53)) * (shake * 16 + (finalSpot ? 2.5f : 0));
        card.localScale = cardScale * (1 + (finalSpot ? .025f * pulse : 0) + heat * .012f * pulse);

        if (finalSpot)
        {
            roll.volume = Mathf.MoveTowards(roll.volume, .5f, dt * .8f);
            lastSpot.transform.localScale = Vector3.one * (1 + .08f * pulse);
        }

        // The heartbeat starts once something is at stake, and quickens with it.
        if (heat > .15f || finalSpot)
        {
            nextBeat -= dt;
            if (nextBeat <= 0)
            {
                audioOut.pitch = 1;
                audioOut.PlayOneShot(heartbeat, .4f + heat * .6f);
                nextBeat = Mathf.Lerp(1.05f, .42f, finalSpot ? 1 : heat);
            }
        }

        for (int i = 0; i < SparkCount; i++)
        {
            if (sparkLife[i] <= 0) continue;
            sparkLife[i] -= dt;
            sparkSpeed[i].y -= 1100 * dt;
            sparks[i].anchoredPosition += sparkSpeed[i] * dt;
            if (sparkLife[i] <= 0) sparks[i].gameObject.SetActive(false);
        }
        for (int i = 0; i < PopCount; i++)
        {
            if (popLife[i] <= 0) continue;
            popLife[i] -= dt * .9f;
            var pop = pops[i];
            pop.rectTransform.anchoredPosition += new Vector2(0, 150 * dt);
            pop.transform.localScale = Vector3.one * (1 + Mathf.Max(0, popLife[i] - .8f) * 3);
            pop.alpha = Mathf.Clamp01(popLife[i] * 2.5f);
            if (popLife[i] <= 0) pop.gameObject.SetActive(false);
        }
    }

    static AudioClip Heartbeat()
    {
        const int rate = 44100;
        var data = new float[rate / 2];
        foreach (var (start, volume) in new[] { (0f, 1f), (.17f, .7f) })
            for (int i = 0; i < rate / 8; i++)
            {
                int at = (int)(start * rate) + i;
                if (at < data.Length) data[at] += Mathf.Sin(2 * Mathf.PI * 62 * i / rate) * Mathf.Exp(-i / (rate * .03f)) * volume;
            }
        var clip = AudioClip.Create("Heartbeat", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static AudioClip HitSound()
    {
        const int rate = 44100;
        var data = new float[rate / 4];
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / rate;
            data[i] = (Mathf.Sin(2 * Mathf.PI * 880 * t) + .6f * Mathf.Sin(2 * Mathf.PI * 1760 * t) + .4f * Mathf.Sin(2 * Mathf.PI * 2640 * t)) * Mathf.Exp(-t * 16) * .3f;
        }
        var clip = AudioClip.Create("Hit", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static AudioClip DrumRoll()
    {
        const int rate = 44100;
        var data = new float[rate];
        var random = new System.Random(3);
        const int hit = rate / 22;
        for (int i = 0; i < data.Length; i++)
            data[i] = ((float)random.NextDouble() * 2 - 1) * Mathf.Exp(-(i % hit) / (rate * .012f)) * .4f;
        var clip = AudioClip.Create("Drum roll", data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
