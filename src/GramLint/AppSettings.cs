using System.Text.Json;
using System.Text.Json.Serialization;

namespace GramLint;

/// <summary>User settings, stored as JSON in the app data folder. Edit the file and restart to apply (the hotkey can also be changed live from the tray menu).</summary>
public sealed class AppSettings
{
    /// <summary>Global hotkey, e.g. "Ctrl+Alt+G", "Cmd+Shift+G", "Ctrl+Shift+Space".</summary>
    public string Hotkey { get; set; } = OperatingSystem.IsMacOS() ? "Cmd+Shift+G" : "Ctrl+Alt+G";

    /// <summary>
    /// Which AI runs the rewrites. Auto: the OS's built-in model when available (no download), else the local model.
    /// </summary>
    [JsonConverter(typeof(JsonStringEnumConverter<AiEngineMode>))]
    public AiEngineMode AiEngine { get; set; } = AiEngineMode.Auto;

    /// <summary>GGUF file name inside the models folder, or an absolute path.</summary>
    public string ModelFile { get; set; } = "qwen2.5-1.5b-instruct-q4_k_m.gguf";

    /// <summary>Where "Download model" fetches <see cref="ModelFile"/> from.</summary>
    public string ModelUrl { get; set; } =
        "https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/qwen2.5-1.5b-instruct-q4_k_m.gguf";

    /// <summary>Layers offloaded to GPU (Metal on Apple Silicon). 0 = CPU only, 99 = all.</summary>
    public int GpuLayers { get; set; } = OperatingSystem.IsMacOS() ? 99 : 0;

    public uint ContextSize { get; set; } = 4096;

    /// <summary>Selections longer than this are rejected (small models get slow and sloppy on long text).</summary>
    public int MaxSelectionChars { get; set; } = 2000;

    public float Temperature { get; set; } = 0.3f;

    // ---------------------------------------------------------------------------------------------

    [JsonIgnore] public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GramLint");

    [JsonIgnore] public static string ModelsDir => Path.Combine(DataDir, "models");
    [JsonIgnore] public static string SettingsPath => Path.Combine(DataDir, "settings.json");

    [JsonIgnore] public string ModelPath => Path.IsPathRooted(ModelFile) ? ModelFile : Path.Combine(ModelsDir, ModelFile);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep "+" readable
    };

    public static AppSettings Load()
    {
        Directory.CreateDirectory(ModelsDir);
        AppSettings settings;
        try
        {
            settings = File.Exists(SettingsPath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), JsonOptions) ?? new()
                : new();
        }
        catch (JsonException)
        {
            settings = new(); // corrupt file: fall back to defaults, keep the bad file for the user to inspect
            File.Copy(SettingsPath, SettingsPath + ".bad", overwrite: true);
        }
        settings.Save(); // writes any newly added defaults back
        return settings;
    }

    public void Save() => File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, JsonOptions));
}

public enum AiEngineMode
{
    /// <summary>Built-in OS model if available, otherwise the downloaded local model.</summary>
    Auto,
    /// <summary>Only the OS's built-in model (Apple Intelligence on macOS).</summary>
    BuiltIn,
    /// <summary>Only the downloaded local model.</summary>
    Local,
}
