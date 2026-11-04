using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>The slot-machine payoff when a ticket finishes: three reels, a win banner, a rolling total and falling coins.
/// Purely presentation. The result was fixed when the ticket was bought, and any press skips to it.</summary>
public class TicketThrills : MonoBehaviour
{
    static readonly string[] Symbols = { "COIN", "BELL", "STAR", "BOLT" };
    const float TickEvery = .06f, FirstStop = .55f, StopGap = .4f;
    const int CoinCount = 36;

    public bool Playing { get; private set; }

    GameObject panel;
    Image flash;
    readonly RawImage[] reels = new RawImage[3];
    TextMeshProUGUI banner, total, streakLabel;
    readonly RectTransform[] coins = new RectTransform[CoinCount];
    RectTransform card;
    Vector2 cardHome;
    AudioSource audioOut;
    AudioClip tick, thunk, smallWin, bigWin, jackpot, noWin;
    bool skip;
    Action finished;

    public void Build(Transform root, RectTransform shakeTarget)
    {
        card = shakeTarget;
        flash = GameHud.Panel("WinFlash", root, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, Color.clear);
        var ink = new Color(.04f, .05f, .07f, .96f);
        var box = GameHud.Panel("Reels", root, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-390, 0), new Vector2(620, 420), ink);
        panel = box.gameObject;
        GameHud.Panel("Trim", box.transform, new Vector2(0, 1), Vector2.one, new Vector2(.5f, 1), Vector2.zero, new Vector2(0, 6), new Color(.96f, .75f, .2f));
        banner = GameHud.Label("Banner", box.transform, new Vector2(0, 1), Vector2.one, new Vector2(.5f, 1), new Vector2(0, -18), new Vector2(-30, 76), "", 58, new Color(1, .86f, .3f));
        banner.fontStyle = FontStyles.Bold;
        for (int i = 0; i < reels.Length; i++)
        {
            var frame = GameHud.Panel("Reel" + i, box.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2((i - 1) * 186, 10), new Vector2(170, 170), new Color(.93f, .89f, .78f));
            reels[i] = GameHud.Rect("Symbol", frame.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, new Vector2(-30, -30)).gameObject.AddComponent<RawImage>();
            reels[i].raycastTarget = false;
        }
        total = GameHud.Label("Total", box.transform, new Vector2(0, 0), Vector2.right, new Vector2(.5f, 0), new Vector2(0, 58), new Vector2(-30, 76), "", 62, new Color(.55f, .95f, .55f));
        total.fontStyle = FontStyles.Bold;
        streakLabel = GameHud.Label("Streak", box.transform, new Vector2(0, 0), Vector2.right, new Vector2(.5f, 0), new Vector2(0, 14), new Vector2(-30, 40), "", 28, new Color(1, .6f, .25f));
        for (int i = 0; i < CoinCount; i++)
        {
            coins[i] = GameHud.Rect("Coin", root, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, .5f), Vector2.zero, new Vector2(54, 54));
            var image = coins[i].gameObject.AddComponent<RawImage>();
            image.texture = TicketIcons.For("COIN");
            image.raycastTarget = false;
            coins[i].gameObject.SetActive(false);
        }
        audioOut = gameObject.AddComponent<AudioSource>();
        audioOut.playOnAwake = false;
        audioOut.spatialBlend = 0;
        tick = Tone("Tick", new[] { 1500f }, .02f, .1f);
        thunk = Tone("Thunk", new[] { 140f, 95f }, .07f, .5f);
        smallWin = Tone("Small win", new[] { 660f, 880f, 1320f }, .1f, .3f);
        bigWin = Tone("Big win", new[] { 523f, 659f, 784f, 1047f, 1319f }, .1f, .34f);
        jackpot = Tone("Jackpot", new[] { 523f, 784f, 1047f, 784f, 1047f, 1319f, 1568f, 2093f }, .1f, .38f);
        noWin = Tone("No win", new[] { 300f, 220f }, .14f, .24f);
        panel.SetActive(false);
        flash.gameObject.SetActive(false);
    }

    public void Play(long payout, long price, int streak, Action onFinished)
    {
        Stop();
        finished = onFinished;
        Playing = true;
        skip = false;
        cardHome = card.anchoredPosition;
        StartCoroutine(Run(payout, price, streak));
    }

    public void Skip() => skip = true;

    public void Stop()
    {
        StopAllCoroutines();
        if (Playing) card.anchoredPosition = cardHome;
        Playing = false;
        finished = null;
        if (panel != null) panel.SetActive(false);
        if (flash != null) flash.gameObject.SetActive(false);
        foreach (var coin in coins) if (coin != null) coin.gameObject.SetActive(false);
    }

    IEnumerator Run(long payout, long price, int streak)
    {
        panel.SetActive(true);
        flash.gameObject.SetActive(false);
        banner.text = total.text = streakLabel.text = "";
        var tier = TierFor(payout, price);
        var landing = Landing(tier);

        float time = 0, nextTick = 0;
        int stopped = 0;
        while (stopped < reels.Length)
        {
            time += Time.unscaledDeltaTime;
            if (skip) time = float.MaxValue;
            if (time >= nextTick)
            {
                nextTick = time + TickEvery;
                for (int i = stopped; i < reels.Length; i++)
                    reels[i].texture = TicketIcons.For(Symbols[UnityEngine.Random.Range(0, Symbols.Length)]);
                if (!skip) audioOut.PlayOneShot(tick);
            }
            while (stopped < reels.Length && time >= FirstStop + StopGap * stopped)
            {
                reels[stopped].texture = TicketIcons.For(landing[stopped]);
                stopped++;
                if (!skip) audioOut.PlayOneShot(thunk);
            }
            yield return null;
        }

        banner.text = BannerFor(tier);
        if (streak >= 2) streakLabel.text = "HOT STREAK x" + streak;
        audioOut.PlayOneShot(tier == Tier.Jackpot ? jackpot : tier == Tier.Big ? bigWin : tier == Tier.None || tier == Tier.Partial ? noWin : smallWin);
        if (tier == Tier.Big || tier == Tier.Jackpot) StartCoroutine(Celebrate(tier == Tier.Jackpot));

        float roll = 0, rollFor = skip ? 0 : .75f;
        while (roll < rollFor)
        {
            roll += Time.unscaledDeltaTime;
            total.text = TicketGenerator.Money((long)(payout * Mathf.Clamp01(roll / rollFor)));
            if (skip) break;
            yield return null;
        }
        total.text = TicketGenerator.Money(payout);

        float hold = 0;
        while (hold < 1.1f && !skip) { hold += Time.unscaledDeltaTime; yield return null; }
        card.anchoredPosition = cardHome;
        Playing = false;
        panel.SetActive(false);
        flash.gameObject.SetActive(false);
        var done = finished;
        finished = null;
        done?.Invoke();
    }

    IEnumerator Celebrate(bool jackpotWin)
    {
        int count = jackpotWin ? CoinCount : CoinCount / 2;
        var drop = new float[count];
        var spin = new float[count];
        var x = new float[count];
        var fall = new float[count];
        for (int i = 0; i < count; i++)
        {
            x[i] = UnityEngine.Random.Range(-900f, 900f);
            drop[i] = UnityEngine.Random.Range(0f, 1f);
            fall[i] = UnityEngine.Random.Range(700f, 1200f);
            spin[i] = UnityEngine.Random.Range(-420f, 420f);
            coins[i].gameObject.SetActive(true);
            coins[i].anchoredPosition = new Vector2(x[i], 60);
        }
        flash.gameObject.SetActive(true);
        float t = 0;
        while (t < 2.4f)
        {
            t += Time.unscaledDeltaTime;
            for (int i = 0; i < count; i++)
            {
                float age = Mathf.Max(0, t - drop[i]);
                coins[i].anchoredPosition = new Vector2(x[i], 60 - age * fall[i]);
                coins[i].localRotation = Quaternion.Euler(0, 0, age * spin[i]);
            }
            float strength = Mathf.Clamp01(1 - t / 1.2f);
            flash.color = new Color(1, .8f, .2f, (jackpotWin ? .4f : .2f) * strength * (.5f + .5f * Mathf.Sin(t * 22)));
            if (jackpotWin && Playing) card.anchoredPosition = cardHome + new Vector2(Mathf.Sin(t * 61), Mathf.Sin(t * 47)) * 12 * strength;
            yield return null;
        }
        for (int i = 0; i < count; i++) coins[i].gameObject.SetActive(false);
        flash.gameObject.SetActive(false);
    }

    enum Tier { None, Partial, Even, Win, Big, Jackpot }

    static Tier TierFor(long payout, long price)
    {
        if (payout == 0) return Tier.None;
        if (payout < price) return Tier.Partial;
        if (payout == price) return Tier.Even;
        return payout >= price * 20 ? Tier.Jackpot : payout >= price * 5 ? Tier.Big : Tier.Win;
    }

    static string BannerFor(Tier tier)
    {
        switch (tier)
        {
            case Tier.Jackpot: return "JACKPOT!";
            case Tier.Big: return "BIG WIN!";
            case Tier.Win: return "WINNER!";
            case Tier.Even: return "MONEY BACK";
            case Tier.Partial: return "PARTIAL RETURN";
            default: return "THE HOUSE WINS";
        }
    }

    // Three of a kind only ever appears on a real win, and the best symbol only on the best wins.
    static string[] Landing(Tier tier)
    {
        if (tier >= Tier.Even)
        {
            string symbol = tier == Tier.Jackpot ? "BOLT" : tier == Tier.Big ? "STAR" : tier == Tier.Win ? "BELL" : "COIN";
            return new[] { symbol, symbol, symbol };
        }
        var mixed = new string[3];
        do
        {
            for (int i = 0; i < 3; i++) mixed[i] = Symbols[UnityEngine.Random.Range(0, Symbols.Length)];
        } while (mixed[0] == mixed[1] && mixed[1] == mixed[2]);
        return mixed;
    }

    static AudioClip Tone(string name, float[] notes, float noteSeconds, float volume)
    {
        const int rate = 44100;
        int length = (int)(rate * noteSeconds);
        var data = new float[length * notes.Length + rate / 8];
        for (int n = 0; n < notes.Length; n++)
            for (int i = 0; i < length + rate / 8 && n * length + i < data.Length; i++)
                data[n * length + i] += Mathf.Sin(2 * Mathf.PI * notes[n] * i / rate) * Mathf.Exp(-i / (rate * noteSeconds * .9f)) * volume;
        var clip = AudioClip.Create(name, data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
