namespace OsmoDive.Core;

/// <summary>
/// Cuts the always-on microphone's sound into requests: a pause ends each one (the twin of OpenMic.swift's feed).
/// Sound stays in memory and is dropped after each pause. Call it from one thread; <c>read</c> must come back to that thread.
/// </summary>
/// <param name="read">Mono sound and its rate to words. Empty: no words in it. Null: the read failed.</param>
public sealed class OpenEar(Func<float[], int, Task<string?>> read)
{
    /// <summary>The words of one request.</summary>
    public event Action<string>? Words;
    /// <summary>Somebody spoke, but reading failed twice.</summary>
    public event Action? Missed;

    private readonly List<float> samples = new();
    private RoomEar room = new();
    private int rate, tries, turn, measured;
    private double now, voicedFrom, power;
    private bool open, asked;
    private string? words;

    public void Feed(float[] mono, int rate)
    {
        if (rate != this.rate) { Reset(); this.rate = rate; }
        var began = false;
        // The room is measured in whole 10 ms windows, however small the microphone's buffers are.
        var window = Math.Max(1, rate / 100);
        foreach (var v in mono)
        {
            power += v * v;
            if (++measured < window) continue;
            now += 0.01;
            began |= room.Hear((float)Math.Sqrt(power / window), 0.01, now) == RoomEar.Edge.Began;
            power = 0; measured = 0;
        }
        samples.AddRange(mono);
        if (began)
        {
            if (!open) { open = true; voicedFrom = room.Onset ?? now; }
            // More speech: what was read so far is only the first part.
            turn++; words = null; asked = false; tries = 0;
        }
        // Half a second from before the first word is kept.
        if (!open) { if (samples.Count > rate / 2) samples.RemoveRange(0, samples.Count - rate / 2); return; }
        // Steady sound this long is music or a crowd, not a request.
        if (samples.Count > 40 * rate) { Clear(); return; }
        if (room.Voiced || room.Quiet < 0.35) return;
        // Clicks and key taps are shorter than any word.
        if ((room.LastVoice ?? 0) - voicedFrom < 0.15) { Clear(); return; }
        if (!asked) _ = Read();
        if (words is { } w && room.Quiet >= OpenTalk.Pause(w))
        {
            Clear();
            if (w.Length > 0) Words?.Invoke(w);
        }
    }

    /// <summary>Reads during the pause, so the words are ready when the pause is long enough.</summary>
    private async Task Read()
    {
        asked = true; tries++;
        var id = turn;
        var text = await read(samples.ToArray(), rate);
        if (id != turn || !open) return;
        if (text is null)
        {
            if (tries < 2) { asked = false; return; }
            Clear();
            Missed?.Invoke();
        }
        // Stop must not wait for the full pause.
        else if (OpenTalk.Kind(text) == OpenTalkKind.Stop) { Clear(); Words?.Invoke(text); }
        else words = text;
    }

    private void Clear() { turn++; open = false; asked = false; words = null; tries = 0; samples.Clear(); }

    /// <summary>Forgets the sound and the room, for a new microphone.</summary>
    public void Reset() { Clear(); room = new(); power = 0; measured = 0; }
}

public enum OpenAct { Ignore, Refuse, Called, Off, Stop, Request }

/// <summary>What words from the always-on microphone may do (the twin of <c>heard</c> in Engine.swift). It can refuse a risky step, never approve one.</summary>
public sealed class OpenGate
{
    private double calledUntil = double.MinValue;

    /// <param name="now">Seconds on any steady clock.</param>
    /// <param name="asking">A question about a risky step is open.</param>
    /// <param name="nameOnly">Only requests after the name count. "Stop" never needs it.</param>
    public (OpenAct Act, string Text, bool Named) Hear(string text, double now, bool asking, bool nameOnly)
    {
        if (asking) return (OpenTalk.Refuses(text) ? OpenAct.Refuse : OpenAct.Ignore, text, false);
        // Only the name: the next words are the request.
        if (OpenTalk.Calls(text)) { calledUntil = now + 8; return (OpenAct.Called, text, true); }
        var direct = OpenTalk.Direct(text);
        var named = direct is not null || calledUntil > now;
        calledUntil = double.MinValue;
        var words = direct ?? text;
        return OpenTalk.Kind(words) switch
        {
            OpenTalkKind.Stop => (OpenAct.Stop, words, named),
            OpenTalkKind.Off => (OpenAct.Off, words, named),
            OpenTalkKind.Request when named || !nameOnly => (OpenAct.Request, words, named),
            _ => (OpenAct.Ignore, words, named),
        };
    }
}
