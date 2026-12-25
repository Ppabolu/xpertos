using System.Diagnostics;
using System.Windows.Threading;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;
using OsmoDive.Core;

namespace OsmoDive.App;

/// <summary>
/// The hands-free microphone (the twin of OpenMic.swift). It opens the device in Windows' communications mode, which cancels
/// the PC's own sound where the driver can, and closes it while another app records, so a call never becomes a request.
/// Public members and events belong to the UI thread; every audio call runs on worker threads, as in <see cref="Mic"/>.
/// </summary>
internal sealed class OpenMic : IDisposable
{
    public event Action<string>? Words;
    public event Action? Missed;
    /// <summary>Another app started recording (its name) or stopped (null).</summary>
    public event Action<string?>? Held;
    /// <summary>The microphone is gone for good. The text is for the owner.</summary>
    public event Action<string>? Failed;

    private readonly Dispatcher ui;
    private readonly OpenEar ear;
    private readonly object gate = new();
    private CancellationTokenSource? run;
    private WasapiRecorder? recorder;
    private MMDevice? device;
    private long lastSound;
    private bool heard;
    private int buffers;
    /// <summary>Buffers from the device so far, for the functional check.</summary>
    internal int Buffers => Volatile.Read(ref buffers);

    public OpenMic(Dispatcher ui, Func<float[], Task<string>> transcribe)
    {
        this.ui = ui;
        ear = new OpenEar(async (sound, rate) =>
        {
            try { return await transcribe(await Task.Run(() => AudioMath.Resample(sound, rate))); }
            catch (Exception e) { Native.Log("hands-free words", e); return null; }
        });
        ear.Words += t => Words?.Invoke(t);
        ear.Missed += () => Missed?.Invoke();
    }

    /// <param name="deviceId">Null follows the Windows default microphone, also when it changes.</param>
    public void Start(string? deviceId)
    {
        Stop();
        run = new CancellationTokenSource();
        _ = Listen(deviceId, run.Token);
    }

    public void Stop()
    {
        run?.Cancel(); run = null;
        ear.Reset();
        _ = Task.Run(Close);
    }

    /// <summary>Every half second: is another app recording, does sound still arrive, is it still the right device?</summary>
    private async Task Listen(string? deviceId, CancellationToken token)
    {
        string? other = null;
        int free = 0, opens = 0;
        try
        {
            while (true)
            {
                var (busy, wanted) = await Task.Run(() => (OtherApp(), deviceId ?? DefaultId()), token);
                token.ThrowIfCancellationRequested();
                if (busy is not null)
                {
                    free = 0;
                    if (other is null)
                    {
                        other = busy;
                        await Task.Run(Close, token);
                        ear.Reset();
                        Held?.Invoke(busy);
                    }
                }
                // A short gap is the other app between two takes.
                else if (other is not null && ++free >= 3) { other = null; opens = 0; Held?.Invoke(null); }

                if (other is null)
                {
                    if (heard) opens = 0;
                    bool lost;
                    lock (gate) lost = recorder is null || (deviceId is null && wanted is not null && recorder.DeviceId != wanted);
                    // A changed or lost microphone stops the sound without an error.
                    if (lost || Stopwatch.GetElapsedTime(lastSound).TotalSeconds > 3)
                    {
                        if (++opens > 5) { Stop(); Failed?.Invoke("The microphone stopped. Turn hands-free on again."); return; }
                        // Echo cancelling is the part most likely to fail on a new device.
                        var echo = opens < 3;
                        ear.Reset(); heard = false; lastSound = Stopwatch.GetTimestamp();
                        await Task.Run(() => { Close(); Open(wanted, echo, token); }, token);
                    }
                }
                await Task.Delay(500, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Native.Log("hands-free", e);
            if (token.IsCancellationRequested) return;
            Stop();
            Failed?.Invoke("Hands-free stopped working. Turn it on again.");
        }
    }

    private void Open(string? id, bool echo, CancellationToken token)
    {
        MMDevice? d = null; WasapiRecorder? r = null;
        try
        {
            using var all = new MMDeviceEnumerator();
            if (id is not null)
            {
                try { d = all.GetDevice(id); if (d.State != DeviceState.Active) { d.Dispose(); d = null; } }
                catch (Exception e) { Native.Log("hands-free chosen mic", e); }
            }
            // The chosen device is gone: use the default rather than fail.
            if (d is null && !all.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out d)) return;
            var b = new WasapiRecorderBuilder().WithDevice(d).WithSharedMode().WithEventSync().WithBufferLength(20);
            r = (echo ? b.WithCommunicationsMode() : b).Build();
            var f = r.WaveFormat;
            var kind = Mic.Kind(f) ?? throw new NotSupportedException("Recording format " + f);
            r.DataAvailable += (data, flags, _, _) =>
            {
                Interlocked.Increment(ref buffers);
                var mono = new List<float>();
                AudioMath.AppendMono(data, kind, f.Channels, mono);
                var sound = (flags & AudioClientBufferFlags.Silent) != 0 ? new float[mono.Count] : mono.ToArray();
                ui.BeginInvoke(() =>
                {
                    if (token.IsCancellationRequested) return;
                    lastSound = Stopwatch.GetTimestamp(); heard = true;
                    ear.Feed(sound, f.SampleRate);
                });
            };
            r.RecordingStopped += (_, e) => { if (e.Exception is not null) Native.Log("hands-free mic stopped", e.Exception); };
            lock (gate)
            {
                // Turned off while it opened: the microphone must not stay on.
                token.ThrowIfCancellationRequested();
                r.StartRecording();
                recorder = r; device = d;
            }
        }
        catch (Exception e)
        {
            if (e is not OperationCanceledException) Native.Log("hands-free mic", e);
            Free(r, d);
        }
    }

    private void Close()
    {
        WasapiRecorder? r; MMDevice? d;
        lock (gate) { r = recorder; d = device; recorder = null; device = null; }
        Free(r, d);
    }

    private static void Free(WasapiRecorder? r, MMDevice? d)
    {
        try { r?.Dispose(); } catch (Exception e) { Native.Log("hands-free mic close", e); }
        try { d?.Dispose(); } catch (Exception e) { Native.Log("hands-free mic close", e); }
    }

    private static string? DefaultId()
    {
        using var all = new MMDeviceEnumerator();
        if (!all.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out var d)) return null;
        using (d) return d.ID;
    }

    /// <summary>The name of another app that is recording from any microphone, or null (the twin of OtherMic.swift). Reads no sound.</summary>
    internal static string? OtherApp()
    {
        try
        {
            using var all = new MMDeviceEnumerator();
            using var devices = all.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            foreach (var d in devices)
                using (d)
                {
                    using var manager = d.AudioSessionManager;
                    using var sessions = manager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        using var s = sessions[i];
                        if (s.State != AudioSessionState.AudioSessionStateActive || s.IsSystemSoundsSession) continue;
                        var pid = (int)s.GetProcessID;
                        if (pid == 0 || pid == Environment.ProcessId) continue;
                        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
                        catch (ArgumentException) { }   // it just quit
                    }
                }
        }
        catch (Exception e) { Native.Log("other mic", e); }
        return null;
    }

    public void Dispose()
    {
        run?.Cancel(); run = null;
        Task.Run(Close).Wait(1500);
    }
}
