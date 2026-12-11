using System.Text.Json;
using System.Text.Json.Serialization;
using MimuMon.Core.Json;

namespace MimuMon.Core.Config;

public sealed class AppConfig
{
    [JsonPropertyName("port")]
    public int Port { get; set; } = 18888;

    [JsonPropertyName("bind")]
    public string Bind { get; set; } = "0.0.0.0";

    [JsonPropertyName("cacheTtlMs")]
    public int CacheTtlMs { get; set; } = 800;

    [JsonPropertyName("rateLimitPerSec")]
    public double RateLimitPerSec { get; set; } = 5;

    [JsonPropertyName("rateLimitBurst")]
    public double RateLimitBurst { get; set; } = 10;

    [JsonPropertyName("autoStart")]
    public bool AutoStart { get; set; } = true;

    /// <summary>Settings UI language: "zh" or "en". Ignored by the headless service.</summary>
    [JsonPropertyName("uiLang")]
    public string UiLang { get; set; } = "zh";

    public static string ConfigDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "mimu-mon");

    public static string ConfigPath => Path.Combine(ConfigDirectory, "config.json");

    public static AppConfig LoadOrCreate()
    {
        Directory.CreateDirectory(ConfigDirectory);
        if (!File.Exists(ConfigPath))
        {
            var created = new AppConfig();
            created.Save();
            return created;
        }

        try
        {
            var json = File.ReadAllText(ConfigPath);
            return JsonSerializer.Deserialize(json, AppJsonContext.Default.AppConfig) ?? new AppConfig();
        }
        catch
        {
            return new AppConfig();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(ConfigDirectory);
        var json = JsonSerializer.Serialize(this, AppJsonContext.Default.AppConfig);
        File.WriteAllText(ConfigPath, json);
    }

    public void Normalize()
    {
        if (Port is < 1 or > 65535) Port = 18888;
        if (string.IsNullOrWhiteSpace(Bind)) Bind = "0.0.0.0";
        if (CacheTtlMs < 100) CacheTtlMs = 100;
        if (RateLimitPerSec < 0.1) RateLimitPerSec = 0.1;
        if (RateLimitBurst < 1) RateLimitBurst = 1;
        if (!string.Equals(UiLang, "en", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(UiLang, "zh", StringComparison.OrdinalIgnoreCase))
            UiLang = "zh";
        else
            UiLang = UiLang.Equals("en", StringComparison.OrdinalIgnoreCase) ? "en" : "zh";
    }
}
