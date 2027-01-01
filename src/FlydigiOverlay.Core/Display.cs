namespace FlydigiOverlay.Core;

public enum LabelMode { Physical, Mapped, None }
public sealed record ButtonRule(bool Visible = true, LabelMode? Mode = null, string? Custom = null);
public sealed record Label(bool Visible, string? Text, bool Symbol);
public sealed class Settings
{
    public int Version { get; init; } = 1;
    public int Port { get; set; } = 17890;
    public bool Logo { get; set; } = true;
    public bool Chevron { get; set; } = true;
    public bool AutoSync { get; set; } = true;
    public string Color { get; set; } = "#295AFF";
    public string BackgroundColor { get; set; } = "#141B2A";
    public int BackgroundTransparency { get; set; } = 100;
    public string? DeviceFile { get; set; }
    public LabelMode Mode { get; set; }
    public Dictionary<KeyId, ButtonRule> Buttons { get; init; } = new();

    public Label Resolve(KeyId id, string? mapping)
    {
        var rule = Buttons.GetValueOrDefault(id) ?? new();
        var mode = rule.Mode ?? Mode;
        if (!rule.Visible || mode == LabelMode.None) return new(rule.Visible, null, false);
        if (mode == LabelMode.Mapped)
        {
            var target = string.IsNullOrWhiteSpace(rule.Custom) ? (AutoSync ? mapping : null) : rule.Custom.Trim();
            if (!string.IsNullOrWhiteSpace(target)) return new(true, target, false);
        }
        bool symbol = id is KeyId.Start or KeyId.Select or <= KeyId.Left;
        return new(true, symbol ? null : id switch { KeyId.Turbo => "T", KeyId.Fn => "FN", _ => id.ToString() }, symbol);
    }
}
