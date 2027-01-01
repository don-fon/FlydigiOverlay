using static System.Buffers.Binary.BinaryPrimitives;

namespace FlydigiOverlay.Core;

// Values match Space Station source IDs and the bit positions of the verified HID keys.
public enum KeyId
{
    Up, Right, Down, Left, A, B, Select, X, Y, Start, LB, RB, LT, RT, L3, R3,
    C, Z, M1, M2, M3, M4, LM, RM, Fn, Turbo, Home = 27
}

public readonly record struct Pad(bool Connected, int Buttons, short LX, short LY, short RX, short RY, byte LT, byte RT)
{
    public static bool TryDecode(ReadOnlySpan<byte> data, out Pad pad)
    {
        pad = default;
        if (data.Length < 18 || ReadUInt32LittleEndian(data) != 0xEFA55A00) return false;
        // Bytes 12–14 and the low two bits of byte 15 (Fn and Turbo).
        const int verified = 0x03FF_FFFF;
        pad = new(true, ReadInt32LittleEndian(data[12..]) & verified,
            ReadInt16LittleEndian(data[4..]), ReadInt16LittleEndian(data[6..]),
            ReadInt16LittleEndian(data[8..]), ReadInt16LittleEndian(data[10..]), data[16], data[17]);
        return true;
    }
}

// Accumulate short taps between samples, including the peak of either trigger.
public sealed class FrameBuffer
{
    private Pad latest;
    private int pending;
    private byte left, right;
    private long lastReport;

    public void Push(Pad pad, long now)
    {
        if (!pad.Connected) Clear();
        latest = pad;
        pending |= pad.Buttons;
        left = Math.Max(left, pad.LT);
        right = Math.Max(right, pad.RT);
        lastReport = now;
    }

    public void Clear()
    {
        latest = default;
        pending = left = right = 0;
    }

    public Pad Take(long now)
    {
        if (now - lastReport > 500) Clear();
        var frame = latest with { Buttons = latest.Buttons | pending,
            LT = Math.Max(latest.LT, left), RT = Math.Max(latest.RT, right) };
        pending = left = right = 0;
        return frame;
    }
}
