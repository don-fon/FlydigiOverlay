using System.Text;

namespace FlydigiOverlay.Core;

public sealed record Profile(string Name, Dictionary<KeyId,string> Targets, int? Slot)
{
    // Only the subset verified with Space Station 4.2.3.1. Unknown fields are skipped.
    private record struct Field(int Number, int Value, ReadOnlyMemory<byte> Data, int Wire);

    private static int Varint(ReadOnlyMemory<byte> bytes, ref int offset)
    {
        ulong value = 0;
        for (int shift = 0; shift < 64 && offset < bytes.Length; shift += 7)
        {
            byte b = bytes.Span[offset++];
            if (shift == 63 && b > 1) break;
            value |= (ulong)(b & 127) << shift;
            if (b < 128) return value > int.MaxValue ? -1 : (int)value;
        }
        throw new InvalidDataException();
    }

    private static IEnumerable<Field> Fields(ReadOnlyMemory<byte> data)
    {
        int i = 0;
        while (i < data.Length)
        {
            int tag = Varint(data, ref i), wire = tag & 7;
            if (tag < 8) throw new InvalidDataException();
            if (wire == 0)
            {
                yield return new(tag >> 3, Varint(data, ref i), default, wire);
                continue;
            }
            int n = wire switch { 1 => 8, 2 => Varint(data, ref i), 5 => 4, _ => -1 };
            if (n < 0 || n > data.Length - i) throw new InvalidDataException();
            yield return new(tag >> 3, 0, data.Slice(i, n), wire);
            i += n;
        }
    }

    public static Profile Parse(byte[] cache, byte[]? onboard = null)
    {
        string? name = null;
        int seen = 0;
        var labels = new Dictionary<KeyId,string>();
        foreach (var field in Fields(cache))
        {
            if (field.Number == 5) name = new UTF8Encoding(false, true).GetString(field.Data.Span);
            if (field.Number != 7) continue;
            foreach (var entry in Fields(field.Data).Where(x => x.Number == 1))
            {
                var items = Fields(entry.Data).ToArray();
                int key = items.FirstOrDefault(x => x.Number == 1).Value;
                if (key is < 0 or > 31) continue;
                int bit = 1 << key;
                if ((seen & bit) != 0) throw new InvalidDataException();
                seen |= bit;
                var id = (KeyId)key;
                if (!Enum.IsDefined(id)) continue;
                var target = items.FirstOrDefault(x => x.Number == 3);
                if (target.Wire != 2) throw new InvalidDataException();
                if (items.Any(x => x.Number == 2 && x.Value != 0 || x.Number is 4 or 5 or 6 && !x.Data.IsEmpty)) continue;
                var values = Fields(target.Data).ToArray();
                if (values.Length != 1 || values[0].Wire != 0) continue;
                int v = values[0].Value;
                if (values[0].Number == 2 && KeyName(v) is string label) labels[id] = label;
                if (values[0].Number == 1 && v != key && Enum.IsDefined((KeyId)v))
                    labels[id] = ((KeyId)v).ToString();
            }
        }
        if ((seen & 0xffffff) != 0xffffff || name is null) throw new InvalidDataException();
        int? slot = null;
        if (onboard != null)
        {
            int index = 0;
            try
            {
                foreach (var f in Fields(onboard).Where(x => x.Number == 1))
                {
                    index++;
                    if (!f.Data.Span.SequenceEqual(cache)) continue;
                    if (slot.HasValue) { slot = null; break; }
                    slot = index;
                }
            }
            catch (InvalidDataException) { slot = null; }
        }
        return new(name, labels, slot);
    }

    private static string? KeyName(int vk) => vk switch
    {
        >= 48 and <= 57 or >= 65 and <= 90 => ((char)vk).ToString(),
        >= 112 and <= 135 => $"F{vk-111}",
        >= 96 and <= 105 => $"Num{vk-96}",
        8 => "Back", 9 => "Tab", 13 => "Enter", 16 => "Shift", 17 => "Ctrl", 18 => "Alt",
        20 => "Caps", 27 => "Esc", 32 => "Space", 33 => "PgUp", 34 => "PgDn", 35 => "End",
        36 => "Home", 37 => "←", 38 => "↑", 39 => "→", 40 => "↓", 45 => "Ins", 46 => "Del",
        160 => "LShift", 161 => "RShift", 162 => "LCtrl", 163 => "RCtrl", 164 => "LAlt", 165 => "RAlt",
        186 => ";", 187 => "=", 188 => ",", 189 => "-", 190 => ".", 191 => "/", 192 => "`",
        219 => "[", 220 => "\\", 221 => "]", 222 => "'", _ => null
    };
}
