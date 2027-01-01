using Xunit;
using FlydigiOverlay.Core;

public class Tests
{
    [Theory]
    [InlineData(13, 0x02, KeyId.Start)]
    [InlineData(12, 0x40, KeyId.Select)]
    [InlineData(15, 0x01, KeyId.Fn)]
    [InlineData(15, 0x02, KeyId.Turbo)]
    public void SystemButtonPressAndRelease(int offset, int mask, KeyId key)
    {
        byte[] report = new byte[18];
        report[1] = 0x5A;
        report[2] = 0xA5;
        report[3] = 0xEF;
        report[15] = 0xFC; // Unverified bits must never appear as presses.
        report[offset] |= (byte)mask;
        Assert.True(Pad.TryDecode(report, out var pressed));
        Assert.Equal(1 << (int)key, pressed.Buttons);
        report[offset] &= (byte)~mask;
        Assert.True(Pad.TryDecode(report, out var released));
        Assert.Equal(0, released.Buttons);
    }

    [Fact]
    public void Input()
    {
        byte[] report = [0,90,165,239,0,128,255,127,0,0,0,0,16,0,12,0,127,255];
        Assert.True(Pad.TryDecode(report,out var p));
        Assert.Equal((1<<18)|(1<<19)|16,p.Buttons);
        Assert.Equal(short.MinValue,p.LX);
        Assert.Equal(short.MaxValue,p.LY);
        Assert.Equal(255,p.RT);
        Assert.False(Pad.TryDecode(report[..17],out _));
        report[0]++;
        Assert.False(Pad.TryDecode(report,out _));
    }

    [Fact]
    public void BetweenFrames()
    {
        var f = new FrameBuffer();
        var tap = new Pad(true,16,0,0,0,0,0,255);
        f.Push(tap,0);
        f.Push(tap with { Buttons=0, RT=0 },2);
        Assert.Equal(tap,f.Take(10));
        Assert.Equal(0,f.Take(20).Buttons);
        Assert.False(f.Take(600).Connected);
        f.Push(tap,610);
        f.Clear();
        Assert.Equal(default,f.Take(620));
    }

    [Theory]
    [InlineData(LabelMode.Mapped,"F2")]
    [InlineData(LabelMode.None,null)]
    [InlineData(LabelMode.Physical,"M1")]
    public void Labels(LabelMode mode,string? expected)
    {
        var settings = new Settings { Mode=mode };
        Assert.Equal(expected,settings.Resolve(KeyId.M1,"F2").Text);
        settings.Buttons[KeyId.M1]=new(false);
        Assert.False(settings.Resolve(KeyId.M1,"F2").Visible);
        settings.Buttons[KeyId.M1]=new(true,LabelMode.Mapped,"Test");
        Assert.Equal("Test",settings.Resolve(KeyId.M1,"F2").Text);
    }

    [Fact]
    public void Profiles()
    {
        var data = new List<byte> {42,1,70,58,192,1};
        for (byte i=0;i<24;i++) data.AddRange(new byte[]{10,6,8,i,26,2,(byte)(i==18?16:8),(byte)(i==18?113:i)});
        var profile=Profile.Parse(data.ToArray(),[10,198,1,..data]);
        Assert.Equal("F",profile.Name);
        Assert.Equal(1,profile.Slot);
        Assert.Equal("F2",profile.Targets[KeyId.M1]);
        Assert.Throws<InvalidDataException>(()=>Profile.Parse(data.ToArray()[..^1]));
    }
}
