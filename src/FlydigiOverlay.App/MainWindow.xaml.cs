using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace FlydigiOverlay.App;

public partial class MainWindow : Window
{
    [STAThread]
    public static void Main()
    {
        using var mutex = new Mutex(true, @"Local\FlydigiOverlay.Desktop", out var owns);
        if (!owns) { MessageBox.Show("程序已运行，请从系统托盘打开。", "FlydigiOverlay"); return; }
        try { new Application().Run(new MainWindow()); }
        catch (Exception e) { MessageBox.Show(e.GetBaseException().Message,"FlydigiOverlay"); }
    }

    private readonly Overlay overlay = new();
    private Settings settings = new();

    private MappingResult mapping = new([],null,"读取配置中");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string? warning;
    private bool exiting, starting, ready, initialized;
    private Pad? last;
    private readonly Forms.NotifyIcon tray;
    private readonly System.Drawing.Icon trayIcon;
    private readonly DispatcherTimer status = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly CancellationTokenSource lifetime = new();

    public MainWindow()
    {
        InitializeComponent();
        try { settings=SettingsStore.Load(); }
        catch (Exception e) { warning=e.Message; }
        using var iconStream = Application.GetResourceStream(new Uri("Assets/FlydigiOverlay.ico", UriKind.Relative)).Stream;
        trayIcon = new System.Drawing.Icon(iconStream, Forms.SystemInformation.SmallIconSize);
        tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "FlydigiOverlay", Visible = true };
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("打开设置", null, (_,_) => Restore());
        tray.ContextMenuStrip.Items.Add("退出", null, (_,_) => ExitClick(this, new()));
        tray.DoubleClick += (_,_) => Restore();
        save.Tick += (_,_) => Save();

        status.Tick += (_,_) =>
        {
            if (!IsVisible || !ready || WindowState == WindowState.Minimized) return;
            var pad = overlay.Current;
            if (pad != last) { Post(new { pad }); last=pad; }
        };
        Loaded += Initialize;
        Closing += (_,e) => { if (!exiting) { e.Cancel = true; Hide(); } };
        Closed += (_,_) =>
        {
            status.Stop();
            lifetime.Cancel();
            if (save.IsEnabled) Save();
            tray.Dispose();
            trayIcon.Dispose();
            Editor.Dispose();
            overlay.Dispose();
        };
    }

    private void Restore() { Show(); WindowState = WindowState.Normal; Activate(); }
    private void ExitClick(object sender, RoutedEventArgs e) { exiting = true; Close(); }



    private async void Initialize(object sender, RoutedEventArgs args)
    {
        if (initialized) return;
        initialized=true;
        Render();
        _ = Monitor();
        await StartServer(settings.Port);
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "FlydigiOverlay","WebView");
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder:folder);
            await Editor.EnsureCoreWebView2Async(env);
            var browser = Editor.CoreWebView2;
            browser.Settings.AreDefaultContextMenusEnabled=false;
            browser.Settings.AreBrowserAcceleratorKeysEnabled=false;
            browser.Settings.IsZoomControlEnabled=false;
            browser.Settings.AreDevToolsEnabled=false;
            browser.Settings.IsStatusBarEnabled=false;
            browser.WebMessageReceived += HandleMessage;
            browser.NavigationStarting += (_,e) => e.Cancel = e.Uri != "about:blank" && !e.Uri.StartsWith("data:text/html");
            browser.NewWindowRequested += (_,e) => e.Handled=true;
            browser.NavigateToString(Overlay.Resource("editor.html")
                .Replace("<!--pad-->",Overlay.Resource("pad.svg"))
                .Replace("<!--render-->",Overlay.Resource("overlay.js")).Replace("<!--editor-->",Overlay.Resource("editor.js")));
            status.Start();
        }
        catch (Exception e)
        {
            MessageBox.Show("无法打开图形编辑器，请检查 WebView2 运行时。\n"+e.Message);
            ExitClick(this,new());
        }
    }

    private void Post(object message)
    {
        if (ready && !exiting) Editor.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message,Json));
    }

    private void Render()
    {
        var profile = settings.AutoSync ? mapping.Profile : null;
        var layout = overlay.Update(settings,profile);
        if (ready) Post(new { settings, layout=JsonSerializer.Deserialize<JsonElement>(layout),
            targets=profile?.Targets ?? [], profile=mapping.Message, mapping.Files,overlay.Address });
    }

    private async void HandleMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var data=document.RootElement;
            data.TryGetProperty("value",out var value);
            switch (data.GetProperty("type").GetString())
            {
                case "ready":
                    ready=true;
                    last=null;
                    Render();
                    if ((overlay.InputError ?? warning) is string message) Post(new {notice=message});
                    break;
                case "exit": ExitClick(this,new()); break;
                case "copy":
                    Clipboard.SetText(overlay.Address);
                    Post(new {notice="已复制 OBS 浏览器源地址"});
                    break;
                case "preview":
                    Process.Start(new ProcessStartInfo(overlay.Address) { UseShellExecute=true });
                    break;
                case "port":
                    if (!value.TryGetInt32(out int port) || port is <1024 or >65535)
                        Post(new {notice="端口范围为 1024–65535"});
                    else if (port!=settings.Port || overlay.Address=="") await StartServer(port);
                    break;
                case "settings":
                    var updated=value.Deserialize<Settings>(Json)!;
                    updated.Port=settings.Port;
                    if (updated.DeviceFile!=settings.DeviceFile || updated.AutoSync!=settings.AutoSync)
                        mapping=new(mapping.Files,null,updated.AutoSync?"读取配置中":"同步已停用");
                    settings=updated;
                    Render();
                    save.Stop();
                    save.Start();
                    break;
            }
        }
        catch (Exception ex) { Post(new {notice=ex.Message}); }
    }

    private void Save()
    {
        save.Stop();
        try { SettingsStore.Save(settings); Post(new {notice="已自动保存 · 关闭窗口后继续在托盘运行"}); }
        catch (Exception e) { Post(new {notice="保存失败 · "+e.Message}); }
    }

    private async Task Monitor()
    {
        string? previous = null;
        int failures = 0;
        while (!exiting)
        {
            string? selected = settings.DeviceFile;
            bool enabled = settings.AutoSync;
            var result = enabled ? await Task.Run(() => MappingReader.Read(selected)) : new MappingResult([],null,"同步已停用");
            if (exiting) return;
            if (enabled == settings.AutoSync && selected == settings.DeviceFile &&
                (!enabled || result.Profile != null || ++failures >= 3))
            {
                if (result.Profile != null) failures = 0;
                var signature = System.Text.Json.JsonSerializer.Serialize(new {selected,result});

                if (signature != previous || mapping.Message != result.Message)
                {
                    previous = signature;
                    mapping = result;
                    Render();
                }
            }
            try { await Task.Delay(500,lifetime.Token); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task StartServer(int port)
    {
        if (starting) return;
        starting=true;
        try
        {
            await overlay.Listen(port);
            if (settings.Port!=port) { settings.Port=port; Save(); }
            Render();
        }
        catch (Exception e)
        {
            warning="服务启动失败，请更换端口 · "+e.GetBaseException().Message;
            Post(new {notice=warning});
        }
        finally { starting=false; }
    }
}
