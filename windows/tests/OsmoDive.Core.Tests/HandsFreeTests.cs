namespace OsmoDive.Core.Tests;

public class HandsFreeTests
{
    private const int Rate = 16000;
    private readonly List<string> got = new();
    private int missed, reads;

    private OpenEar Ear(params string?[] answers)
    {
        var ear = new OpenEar((_, _) => Task.FromResult(answers[Math.Min(reads++, answers.Length - 1)]));
        ear.Words += got.Add;
        ear.Missed += () => missed++;
        ear.Feed(Sound(1, 0.001f), Rate);
        return ear;
    }

    private static float[] Sound(double seconds, float level) => Enumerable.Range(0, (int)(seconds * Rate)).Select(i => i % 2 == 0 ? level : -level).ToArray();

    private static void Play(OpenEar ear, double seconds, float level, int buffer = Rate / 50) { foreach (var b in Sound(seconds, level).Chunk(buffer)) ear.Feed(b, Rate); }

    [Fact]
    public void APauseEndsOneRequest()
    {
        var ear = Ear("open the door");
        Play(ear, 1, 0.1f); Play(ear, 0.6, 0.001f);
        Assert.Empty(got);
        Play(ear, 0.4, 0.001f);
        Assert.Equal(new[] { "open the door" }, got);
        Play(ear, 3, 0.001f);
        Assert.Single(got);
    }

    /// <summary>Some microphones deliver 6 ms at a time. The room's last three seconds must stay three seconds.</summary>
    [Fact]
    public void SmallBuffersDoNotCutALongSentence()
    {
        var ear = Ear("a long sentence");
        Play(ear, 3, 0.001f, 96);
        Play(ear, 2.7, 0.1f, 96);
        Assert.Equal(0, reads);
        Play(ear, 1, 0.001f, 96);
        Assert.Equal(new[] { "a long sentence" }, got);
    }

    [Fact]
    public void AnUnfinishedSentenceWaitsAndIsReadAgain()
    {
        var ear = Ear("open Notepad and", "open Notepad and type hello");
        Play(ear, 1, 0.1f); Play(ear, 1.2, 0.001f);
        Assert.Empty(got);
        Play(ear, 1, 0.1f); Play(ear, 1.2, 0.001f);
        Assert.Equal(new[] { "open Notepad and type hello" }, got);
    }

    [Fact]
    public void StopDoesNotWaitForTheFullPause()
    {
        var ear = Ear("Stop.");
        Play(ear, 0.4, 0.1f); Play(ear, 0.45, 0.001f);
        Assert.Equal(new[] { "Stop." }, got);
    }

    [Fact]
    public void ClicksAndMusicAreNotRequests()
    {
        var ear = Ear("words");
        Play(ear, 0.06, 0.1f); Play(ear, 2, 0.001f);
        Assert.Equal(0, reads);
        // Music: loud and soft with no real pause for 45 seconds.
        for (int i = 0; i < 225; i++) { Play(ear, 0.1, 0.1f); Play(ear, 0.1, 0.01f); }
        Play(ear, 2, 0.001f);
        Assert.Empty(got);
    }

    [Fact]
    public void AFailedReadIsTriedTwiceAndEmptyWordsAreDropped()
    {
        var ear = Ear(null, null, "");
        Play(ear, 1, 0.1f); Play(ear, 1, 0.001f);
        Assert.True(reads == 2 && missed == 1 && got.Count == 0);
        Play(ear, 1, 0.1f); Play(ear, 2, 0.001f);
        Assert.True(reads == 3 && missed == 1 && got.Count == 0);
    }

    [Fact]
    public void WordsReadBeforeAResetAreDropped()
    {
        var slow = new TaskCompletionSource<string?>();
        var ear = new OpenEar((_, _) => slow.Task);
        ear.Words += got.Add;
        ear.Feed(Sound(1, 0.001f), Rate);
        Play(ear, 1, 0.1f); Play(ear, 0.5, 0.001f);
        ear.Reset();
        slow.SetResult("stop");
        Play(ear, 2, 0.001f);
        Assert.Empty(got);
    }

    [Fact]
    public void TheOpenMicrophoneNeverSaysYes()
    {
        var gate = new OpenGate();
        foreach (var t in new[] { "yes", "Yes please.", "do it", "OsmoDive, yes", "go ahead", "open Notepad" })
            Assert.Equal(OpenAct.Ignore, gate.Hear(t, 0, asking: true, nameOnly: false).Act);
        Assert.Equal(OpenAct.Refuse, gate.Hear("No.", 0, true, true).Act);
        Assert.Equal(OpenAct.Refuse, gate.Hear("stop", 0, true, true).Act);
    }

    [Fact]
    public void OnlyAfterItsName()
    {
        var gate = new OpenGate();
        Assert.Equal((OpenAct.Request, "open Notepad", false), gate.Hear("open Notepad", 0, false, false));
        Assert.Equal(OpenAct.Ignore, gate.Hear("open Notepad", 0, false, true).Act);
        Assert.Equal((OpenAct.Request, "open Notepad", true), gate.Hear("OsmoDive, open Notepad", 0, false, true));
        Assert.Equal(OpenAct.Stop, gate.Hear("stop", 0, false, true).Act);
        Assert.Equal(OpenAct.Off, gate.Hear("stop listening", 0, false, true).Act);
        Assert.Equal(OpenAct.Ignore, gate.Hear("yeah", 0, false, false).Act);
        // The name alone, then the request within eight seconds. It counts once.
        Assert.Equal(OpenAct.Called, gate.Hear("Hey OsmoDive", 10, false, true).Act);
        Assert.Equal((OpenAct.Request, "open Notepad", true), gate.Hear("open Notepad", 17, false, true));
        Assert.Equal(OpenAct.Ignore, gate.Hear("open Notepad", 17.5, false, true).Act);
        gate.Hear("OsmoDive", 20, false, true);
        Assert.Equal(OpenAct.Ignore, gate.Hear("open Notepad", 29, false, true).Act);
    }
}
