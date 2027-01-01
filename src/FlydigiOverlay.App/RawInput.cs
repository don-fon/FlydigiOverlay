using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;

namespace FlydigiOverlay.App;

internal sealed class RawInput : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Registration { public ushort Page, Usage; public uint Flags; public nint Window; }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(ref Registration device, uint count, uint size);
    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(nint handle, uint command, [Out] byte[] buffer, ref uint size, uint header);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetRawInputDeviceInfo(nint device, uint command, StringBuilder name, ref uint size);

    private readonly FrameBuffer buffer = new();
    private readonly byte[] bytes = new byte[65536];
    private readonly Thread thread;
    private readonly ManualResetEventSlim ready = new();
    private Dispatcher? dispatcher;
    private nint selected;
    private long last;
    public string? Error { get; private set; }

    public RawInput()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Flydigi HID" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
    }

    private void Run()
    {
        try
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            using var window = new HwndSource(new HwndSourceParameters("FlydigiOverlay.HID")
                { ParentWindow = -3, WindowStyle = 0 });
            window.AddHook(Receive);
            Registration reg = new() { Page = 0xffa0, Usage = 1, Flags = 0x2100, Window = window.Handle };
            if (!RegisterRawInputDevices(ref reg, 1, (uint)Marshal.SizeOf<Registration>()))
                throw new System.ComponentModel.Win32Exception();
            ready.Set();
            Dispatcher.Run();
        }
        catch (Exception e) { Error = e.Message; }
        finally { ready.Set(); }
    }

    private nint Receive(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0xfe && w == 2 && l == selected)
        {
            selected = 0;
            lock (buffer) buffer.Clear();
        }
        if (msg != 0xff) return 0;
        // RAWINPUTHEADER is 24 bytes in this x64 process.
        uint size = (uint)bytes.Length;
        uint len = GetRawInputData(l, 0x10000003, bytes, ref size, 24);
        if (len < 32 || len > size || len > bytes.Length || BitConverter.ToInt32(bytes) != 2) return 0;
        var device = (nint)BitConverter.ToInt64(bytes, 8);
        long now = Environment.TickCount64;
        if (device == 0) return 0;
        if (device != selected)
        {
            if (selected != 0 && now - last < 500) return 0;
            uint capacity = 1024;
            var name = new StringBuilder((int)capacity);
            if (GetRawInputDeviceInfo(device, 0x20000007, name, ref capacity) == uint.MaxValue ||
                !name.ToString().Contains("VID_37D7&PID_2401&MI_01", StringComparison.OrdinalIgnoreCase)) return 0;
            selected = device;
        }
        int stride = BitConverter.ToInt32(bytes, 24), count = BitConverter.ToInt32(bytes, 28);
        if (stride < 18 || count < 1 || (long)stride * count > len - 32) return 0;
        for (int i = 0; i < count; i++)
            if (Pad.TryDecode(bytes.AsSpan(32 + i * stride, stride), out var sample))
            {
                last = now;
                lock (buffer) buffer.Push(sample, now);
            }
        return 0;
    }

    public Pad Sample() { lock (buffer) return buffer.Take(Environment.TickCount64); }
    public void Dispose()
    {
        dispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
        thread.Join(1500);
    }
}
