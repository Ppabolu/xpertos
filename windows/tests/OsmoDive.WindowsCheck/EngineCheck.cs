using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using OsmoDive.App;
using OsmoDive.Core;

namespace OsmoDive.WindowsCheck;

/// <summary>
/// Whole requests with the taskbar in front, which used to end in "No app in front.": one that needs no AI, one that a
/// local model plans, and one that opens an app. The model is a stand-in that speaks Ollama's own protocol.
/// </summary>
internal static class EngineCheck
{
    public static async Task Run(Report r, Front? notepad, Func<nint, string, Task<string>> read)
    {
        if (notepad is null) { r.Fail("engine", 0, "Notepad is not open"); return; }
        using var ollama = new FakeOllama();
        var settings = new Settings { Model = new ModelChoice(ModelKind.Local, ollama.Address, "stand-in:1b") };
        // Engine makes its Screen on a worker thread; there is no UI thread here, so its events come on workers too.
        var engine = new Engine(settings);
        try
        {
            var clock = Stopwatch.StartNew();
            await engine.StartAsync();
            while (!engine.ClaudeReady && clock.ElapsedMilliseconds < 15000) await Task.Delay(50);
            if (!engine.ClaudeReady) { r.Fail("engine.local", clock.ElapsedMilliseconds, "the local model did not get ready: " + engine.Claude); return; }
            r.Pass("engine.local", clock.ElapsedMilliseconds, engine.Claude);

            await Type(r, engine, notepad, read, "engine.instant", "type quick words", "quick words");
            await Type(r, engine, notepad, read, "engine.planned", "greet the reader in this note", FakeOllama.Greeting);

            Native.ShowWindow(notepad.Hwnd, 6); // SW_MINIMIZE
            if (!await Taskbar(r, "engine.open")) return;
            var ms = await Ask(engine, "open notepad");
            var front = Front.Current();
            if (front?.Exe.Equals("notepad.exe", StringComparison.OrdinalIgnoreCase) == true) r.Pass("engine.open", ms, "Notepad came back to the front");
            else r.Fail("engine.open", ms, $"in front: {front?.Exe ?? "none"}; it said: {engine.Status}");
        }
        finally { engine.Shutdown(); }
    }

    private static async Task Type(Report r, Engine engine, Front notepad, Func<nint, string, Task<string>> read, string name, string request, string want)
    {
        if (!await Taskbar(r, name)) return;
        var ms = await Ask(engine, request);
        var text = await read(notepad.Hwnd, want);
        if (text.Contains(want, StringComparison.OrdinalIgnoreCase)) r.Pass(name, ms, $"\"{want}\" is in Notepad");
        else r.Fail(name, ms, $"\"{want}\" is not in Notepad; it said: {engine.Status}; in front: {Front.Current()?.Exe ?? "none"}");
    }

    /// <summary>Puts the taskbar in front, so no app is. A failure here means the check proved nothing.</summary>
    private static async Task<bool> Taskbar(Report r, string name)
    {
        nint bar = 0;
        Native.EnumWindows((h, _) => { if (Native.ClassName(h) == "Shell_TrayWnd") bar = h; return bar == 0; }, 0);
        Native.Raise(bar);
        await Task.Delay(300);
        if (Front.Current() is not { } still) return true;
        r.Fail(name, 0, $"could not put the taskbar in front; {still.Exe} stayed there");
        return false;
    }

    private static async Task<long> Ask(Engine engine, string request)
    {
        var clock = Stopwatch.StartNew();
        engine.Handle(request);
        while (engine.Running && clock.ElapsedMilliseconds < 30000) await Task.Delay(20);
        return clock.ElapsedMilliseconds;
    }

    private sealed class FakeOllama : IDisposable
    {
        public const string Greeting = "Hello from the local model";
        private readonly HttpListener listener = new();
        public string Address { get; }

        public FakeOllama()
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var root = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}/";
            probe.Stop();
            Address = root + "v1";
            listener.Prefixes.Add(root);
            listener.Start();
            _ = Serve();
        }

        private async Task Serve()
        {
            try
            {
                while (true)
                {
                    var c = await listener.GetContextAsync();
                    using var reader = new StreamReader(c.Request.InputStream);
                    var asked = await reader.ReadToEndAsync();
                    var reply = c.Request.Url!.AbsolutePath switch
                    {
                        "/api/version" => "{\"version\":\"0.40.26\"}",
                        "/api/show" => "{}",
                        // The plan ends with done, so the greeting is typed once.
                        "/api/chat" => Row(asked.Contains("Request: greet", StringComparison.Ordinal) ? $"type \"{Greeting}\"\ndone\n" : "done\n", false) + Row("", true),
                        _ => null,
                    };
                    if (reply is null) c.Response.StatusCode = 404;
                    else await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(reply));
                    c.Response.Close();
                }
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
        }

        private static string Row(string text, bool done) =>
            JsonSerializer.Serialize(new { message = new { role = "assistant", content = text }, done, done_reason = done ? "stop" : null }) + "\n";

        public void Dispose() => listener.Close();
    }
}
