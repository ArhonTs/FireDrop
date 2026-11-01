using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace FireDrop.Core;

public sealed class AppSettings
{
    private static readonly Guid DownloadsFolderId = new("374DE290-123F-4565-9164-39C4925E467B");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public string SaveFolder { get; set; } = DefaultSaveFolder();

    public int Port { get; set; } = 47820;
    public string DeviceName { get; set; } = Environment.MachineName;
    public bool StartWithWindows { get; set; }
    public bool MinimizeToTrayOnClose { get; set; }

    // "auto" (system language), "ru" or "en".
    public string Language { get; set; } = "auto";

    /// <summary>Put received files into type folders (Photos, Videos, Documents…).</summary>
    public bool SortByType { get; set; }

    /// <summary>Play a short system sound when a file arrives.</summary>
    public bool PlaySoundOnReceive { get; set; } = true;

    /// <summary>Remembered recipients; receive PINs are intentionally never stored here.</summary>
    public List<FavoriteDevice> FavoriteDevices { get; set; } = new();

    private static string SettingsPath => Path.Combine(AppPaths.DataDirectory, "settings.json");

    public static AppSettings Load()
    {
        AppSettings settings;
        try
        {
            settings = File.Exists(SettingsPath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath), JsonOptions) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception ex)
        {
            AppLog.Error("Не удалось прочитать настройки, используются значения по умолчанию", ex);
            settings = new AppSettings();
        }

        if (string.IsNullOrWhiteSpace(settings.SaveFolder))
            settings.SaveFolder = DefaultSaveFolder();

        if (settings.Port is < 1024 or > 65535)
            settings.Port = 47820;

        if (string.IsNullOrWhiteSpace(settings.DeviceName))
            settings.DeviceName = Environment.MachineName;

        if (settings.Language is not ("auto" or "ru" or "en"))
            settings.Language = "auto";

        settings.FavoriteDevices = (settings.FavoriteDevices ?? new List<FavoriteDevice>())
            .Where(favorite => favorite is not null &&
                               !string.IsNullOrWhiteSpace(favorite.Host) &&
                               favorite.Port is >= 1024 and <= 65535)
            .Select(favorite => favorite with
            {
                Name = string.IsNullOrWhiteSpace(favorite.Name) ? favorite.Host : favorite.Name.Trim(),
                Host = favorite.Host.Trim(),
            })
            .GroupBy(favorite => favorite.Endpoint, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .Take(20)
            .ToList();

        try { Directory.CreateDirectory(settings.SaveFolder); }
        catch { settings.SaveFolder = AppPaths.DataDirectory; }

        return settings;
    }

    public void Save()
    {
        Persist();
        ApplyStartupSetting();
    }

    public void SaveFavorites() => Persist();

    /// <summary>Writes settings.json without touching system state (autostart registry).</summary>
    private void Persist()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex)
        {
            AppLog.Error("Не удалось сохранить настройки", ex);
        }
    }

    private static string DefaultSaveFolder()
    {
        var downloads = string.Empty;

        try
        {
            var folderId = DownloadsFolderId;
            if (SHGetKnownFolderPath(ref folderId, 0, IntPtr.Zero, out var pointer) == 0 &&
                pointer != IntPtr.Zero)
            {
                try { downloads = Marshal.PtrToStringUni(pointer) ?? string.Empty; }
                finally { Marshal.FreeCoTaskMem(pointer); }
            }
        }
        catch
        {
            // Fall back to the conventional profile path below.
        }

        if (string.IsNullOrWhiteSpace(downloads))
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            downloads = string.IsNullOrWhiteSpace(profile)
                ? AppPaths.DataDirectory
                : Path.Combine(profile, "Downloads");
        }

        return Path.Combine(downloads, "FireDrop");
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid rfid, uint flags, IntPtr token, out IntPtr path);

    private void ApplyStartupSetting()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key is null) return;

            const string valueName = "FireDrop";
            if (StartWithWindows)
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exe))
                    key.SetValue(valueName, $"\"{exe}\" --autostart");
            }
            else if (key.GetValue(valueName) is not null)
            {
                key.DeleteValue(valueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Не удалось изменить автозапуск", ex);
        }
    }
}
