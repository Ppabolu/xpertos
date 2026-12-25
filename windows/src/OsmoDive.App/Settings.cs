using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using OsmoDive.Core;

namespace OsmoDive.App;

/// <summary>The owner's choices, in %AppData%\OsmoDive\settings.json. No keys, no text the owner said.</summary>
internal sealed class Settings
{
    /// <summary>True: risky steps ask first. False: nothing asks. Password fields and dangerous shell text stay refused in both.</summary>
    [JsonPropertyName("asks")] public bool Asks { get; set; } = true;
    /// <summary>The talk key: an id from <see cref="Desktop.TalkKeys"/>. Right Alt is AltGr on many layouts, so right Ctrl is the default.</summary>
    [JsonPropertyName("hotkey")] public string Hotkey { get; set; } = Desktop.DefaultTalkKey;
    /// <summary>The typed-box hotkey: an id from <see cref="Desktop.TypeCombos"/>.</summary>
    [JsonPropertyName("typeHotkey")] public string TypeHotkey { get; set; } = Desktop.TypeCombos[0].Id;
    /// <summary>The welcome window was closed with Done once.</summary>
    [JsonPropertyName("welcomed")] public bool Welcomed { get; set; }
    /// <summary>"base.en" or "small.en".</summary>
    [JsonPropertyName("speech")] public string Speech { get; set; } = "base.en";
    /// <summary>"parakeet" (default, recommended) or "whisper".</summary>
    [JsonPropertyName("engine")] public string Engine { get; set; } = "parakeet";
    /// <summary>The microphone's device id, or null for the Windows default.</summary>
    [JsonPropertyName("micDevice")] public string? MicDevice { get; set; }
    /// <summary>Hands-free acts only on requests that start with its name. Hands-free itself is never saved: it starts off.</summary>
    [JsonPropertyName("nameOnly")] public bool NameOnly { get; set; }
    /// <summary>The Claude plan, or a local model (Ollama, LM Studio). API keys come later.</summary>
    [JsonPropertyName("model")] public ModelChoice Model { get; set; } = new(ModelKind.Claude);
    /// <summary>Ask GitHub once a day for a newer OsmoDive. Off by default: releases come from the original project and would replace this fork's build.</summary>
    [JsonPropertyName("checkUpdates")] public bool CheckUpdates { get; set; }
    /// <summary>Share anonymous usage data (off by default: it goes to the original project). See <see cref="Usage"/> and the README's privacy section.</summary>
    [JsonPropertyName("analytics")] public bool Analytics { get; set; }

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OsmoDive");
    public static string LocalFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OsmoDive");
    private static string File => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public string HotkeyName => Desktop.Talk(Hotkey).Name;

    public static Settings Load()
    {
        try
        {
            if (System.IO.File.Exists(File) && JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(File), Options) is { } s)
            {
                if (!Desktop.TalkKeys.Any(k => k.Id == s.Hotkey)) s.Hotkey = Desktop.DefaultTalkKey;
                if (!Desktop.TypeCombos.Any(c => c.Id == s.TypeHotkey)) s.TypeHotkey = Desktop.TypeCombos[0].Id;
                if (s.Engine is not ("parakeet" or "whisper")) s.Engine = "parakeet";
                if (s.Speech is not ("base.en" or "small.en")) s.Speech = "base.en";
                // Later: API keys. Until then a saved choice of another AI falls back to the Claude plan.
                if (s.Model is not { Kind: ModelKind.Claude or ModelKind.Local }) s.Model = new ModelChoice(ModelKind.Claude);
                return s;
            }
        }
        catch (Exception e) { Native.Log("settings", e); }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var temp = File + ".tmp";
            System.IO.File.WriteAllText(temp, JsonSerializer.Serialize(this, Options));
            System.IO.File.Move(temp, File, true);
        }
        catch (Exception e) { Native.Log("save settings", e); }
        Usage.Saved(this);
    }
}
