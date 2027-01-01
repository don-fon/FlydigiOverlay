using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace FlydigiOverlay.App;

internal static class SettingsStore
{
    private static readonly string Folder = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "FlydigiOverlay");
    private static readonly string FileName = Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static Settings Load()
    {
        if (!File.Exists(FileName)) return new();
        var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName), Json);
        if (s == null || s.Version != 1 || s.Port is < 1024 or > 65535 || s.Buttons == null ||
            !Regex.IsMatch(s.Color ?? "", "^#[0-9a-fA-F]{6}$")) throw new InvalidDataException("设置格式无效");
        if (!Regex.IsMatch(s.BackgroundColor ?? "", "^#[0-9a-fA-F]{6}$"))
            s.BackgroundColor = new Settings().BackgroundColor;
        s.BackgroundTransparency = Math.Clamp(s.BackgroundTransparency, 0, 100);
        return s;
    }

    public static void Save(Settings settings)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(settings, Json));
        File.Move(FileName + ".tmp", FileName, true);
    }
}

internal sealed record MappingResult(string[] Files, Profile? Profile, string Message);

internal static class MappingReader
{
    private static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        "Flydigi Space Station", "Configs", "Controller", "f5");

    public static MappingResult Read(string? selected)
    {
        var files = Array.Empty<string>();
        try
        {
            var folder = Path.Combine(Root, "cache");
            files = Directory.GetFiles(folder, "*.dat").Select(f => Path.GetFileName(f)).Order().ToArray();
            if (files.Length == 0) return new(files, null, "尚无缓存");
            if (string.IsNullOrEmpty(selected) && files.Length == 1) selected = files[0];
            if (selected == null || !files.Contains(selected)) return new(files, null, "请选择设备缓存");
            var onboard = Path.Combine(Root,"onboard",selected);
            var data = File.ReadAllBytes(Path.Combine(folder,selected));
            var profile = Profile.Parse(data, File.Exists(onboard) ? File.ReadAllBytes(onboard) : null);
            string slot = profile.Slot is int n ? $"配置 {n}  ·  " : "";
            return new(files, profile, slot + profile.Name + $"  ·  {profile.Targets.Count} 个映射");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return new(files, null, "缓存不可用，使用物理键名");
        }
    }
}
