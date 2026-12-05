using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using LiquidIsland.Services;

namespace LiquidIsland.Configuration;

public sealed class SettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _settingsPath;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    public AppSettings Current { get; private set; } = new();
    public event EventHandler<AppSettings>? SettingsChanged;

    public SettingsService()
    {
        Directory.CreateDirectory(AppSettings.DataDirectory);
        _settingsPath = Path.Combine(AppSettings.DataDirectory, "settings.json");
        LoadSync();
    }

    private void LoadSync()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                AppSettings? loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    Sanitize(loaded);
                    Current = loaded;
                }
            }
        }
        catch
        {
            // Fall back safely to defaults if settings file is corrupted
            Current = new AppSettings();
        }
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        Sanitize(Current);
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(AppSettings.DataDirectory);
            string tempPath = _settingsPath + ".tmp";
            string json = JsonSerializer.Serialize(Current, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, _settingsPath, overwrite: true);
        }
        finally
        {
            _ioLock.Release();
        }

        SettingsChanged?.Invoke(this, Current);
    }

    public async Task ResetDefaultsAsync(CancellationToken cancellationToken = default)
    {
        Current = new AppSettings();
        await SaveAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void Sanitize(AppSettings s)
    {
        s.GlassOpacity = Math.Clamp(s.GlassOpacity, 0.25, 0.98);
        s.BlurIntensity = Math.Clamp(s.BlurIntensity, 0.0, 1.0);
        s.ReflectionIntensity = Math.Clamp(s.ReflectionIntensity, 0.0, 1.0);
        s.RefractionStrength = Math.Clamp(s.RefractionStrength, 0.0, 0.035);
        s.CompactCornerRadius = Math.Clamp(s.CompactCornerRadius, 8.0, 32.0);
        s.ExpandedCornerRadius = Math.Clamp(s.ExpandedCornerRadius, 12.0, 40.0);
        s.AnimationIntensity = Math.Clamp(s.AnimationIntensity, 0.0, 1.5);
        s.CompactWidth = Math.Clamp(s.CompactWidth, 180.0, 520.0);
        s.CompactHeight = Math.Clamp(s.CompactHeight, 32.0, 64.0);
        s.ExpandedWidth = Math.Clamp(s.ExpandedWidth, 420.0, 760.0);
        s.ExpandedHeight = Math.Clamp(s.ExpandedHeight, 300.0, 620.0);
        s.MaxCompactWidgets = Math.Clamp(s.MaxCompactWidgets, 1, 5);
        s.ClipboardMaxItems = Math.Clamp(s.ClipboardMaxItems, 5, 200);
        s.TelemetryRefreshIntervalMs = Math.Clamp(s.TelemetryRefreshIntervalMs, 1000, 15000);
        s.FocusWorkMinutes = Math.Clamp(s.FocusWorkMinutes, 1, 180);
        s.FocusShortBreakMinutes = Math.Clamp(s.FocusShortBreakMinutes, 1, 60);
        s.FocusLongBreakMinutes = Math.Clamp(s.FocusLongBreakMinutes, 1, 90);
        s.ArtworkCornerRadius = Math.Clamp(s.ArtworkCornerRadius, 4.0, 28.0);
        s.ArtworkCacheSize = Math.Clamp(s.ArtworkCacheSize, 5, 100);
    }
}
