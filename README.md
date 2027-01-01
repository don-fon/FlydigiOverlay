# FlydigiOverlay · 飞智手柄输入显示

在 OBS 画面上实时显示飞智黑武士 5 Pro 的按键、摇杆和扳机。四个背键悬在两手柄握把之间，即使映射成键盘按键，也能分别显示按下状态。

**建议先下载精简版。如果打不开或提示缺少 .NET，直接换用完整版，无需单独安装 .NET。**

| Windows x64 下载 | 大小 | 运行条件 |
| --- | ---: | --- |
| [精简版](https://github.com/don-fon/FlydigiOverlay/releases/download/v0.1.0/FlydigiOverlay-v0.1.0-win-x64-lite.zip) | 570 KiB | 已安装 .NET 10 Desktop Runtime 和 ASP.NET Core Runtime 10（均为 x64） |
| [完整版](https://github.com/don-fon/FlydigiOverlay/releases/download/v0.1.0/FlydigiOverlay-v0.1.0-win-x64.zip) | 85 MiB | 已内置 .NET 运行时 |

两个版本功能相同，都需要 [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)。如果提示缺少 WebView2，请安装该组件。

[全部版本与校验文件](https://github.com/don-fon/FlydigiOverlay/releases) · [接入 OBS](#接入-obs) · [反馈问题](https://github.com/don-fon/FlydigiOverlay/issues)

![FlydigiOverlay 示例配置，背键显示 F1 至 F4，M1 和 A 同时高亮，右扳机部分按下](docs/editor.png)

图中 M1 映射到了 F2。按下 M1 时，标有 F2 的背键会亮起。直接敲键盘上的 F2 不会触发高亮。程序从手柄读取物理按键，映射只决定显示的文字。

## 开始使用

- **平台**　Windows x64，单只黑武士 5 Pro。已验证的设备接口为 `VID_37D7&PID_2401&MI_01`。其他型号和连接模式尚未验证。
- **运行环境**　无需安装 Python 或 OBS 插件。
- **可选功能**　自动读取键名需要飞智空间站的本地配置。已验证空间站 4.2.3.1 的默认安装路径。

任选上方一个 ZIP，完整解压到可写目录，双击 `FlydigiOverlay.exe`。请保留同目录中的依赖文件。切换版本时先从托盘退出程序，将另一个版本解压到新目录。连接手柄后，确认窗口底部显示「手柄已连接」。

## 接入 OBS

1. 点击「打开预览」，按一下手柄，确认浏览器页面中的按键会亮起。
2. 点击「复制地址」。在 OBS 的「来源」中添加「浏览器」，取消勾选「本地文件」，粘贴地址。
3. 建议使用以下参数，之后可以在场景里等比缩放。

| 设置 | 建议值 |
| --- | --- |
| URL | `http://127.0.0.1:17890/overlay`，以程序复制的地址为准 |
| 宽度 × 高度 | 762 × 630 |
| 自定义帧率 | 60 FPS |
| 背景 | 默认透明，无需色度键 |

录制期间保持程序运行。关闭窗口会收至系统托盘，双击托盘图标重新打开。选择「退出程序」才会停止服务。

## 调整画面

| 操作 | 效果 |
| --- | --- |
| 编辑显隐 | 点击按键、飞智图标或 V 形饰条即可隐藏。再次点虚线轮廓或右侧列表即可恢复。编辑辅助线只出现在设置窗口。 |
| 默认键名 | 选择物理键名、映射键名或不显示键名。隐藏文字仍保留按键轮廓与高亮。 |
| 单键设置 | 完成编辑后点击手柄上的某个按键，可单独覆盖默认模式。选择映射键名后可手动改名，清空即可恢复自动读取。 |
| 编辑背景 | 调整整个浏览器源的底色。100% 透明度只显示手柄。全透明时选择新颜色会切换到不透明，再拖动滑块调节。 |
| 按下高亮 | 选择按键高亮和扳机进度条使用的颜色。 |

例如，想让背键显示键盘映射、正面保留 ABXY，可以将默认键名设为「物理键名」，再分别点选 M1 到 M4，设为「映射键名」。

## 常见问题

**映射和游戏里不同？** 程序每 500 毫秒只读检查飞智空间站 `Configs/Controller/f5/cache` 下最近同步的配置。切换板载配置后若标签没有更新，请确认空间站已经同步。多份缓存时可在界面选择设备。宏和复杂映射可能回退到物理键名，可用自定义名称覆盖。

**浏览器源没有画面？** 先确认桌面程序正在运行，再用「打开预览」检查地址。如果端口被占用，点「端口」改用空闲端口，重新复制地址到 OBS。升级后可在 OBS 浏览器源属性中刷新页面缓存。

**要备份哪些文件？** 显示偏好自动保存到 `%LocalAppData%\FlydigiOverlay\settings.json`。升级前从托盘退出旧版，将新版解压到新目录即可。程序不改写空间站配置或 OBS 场景。

本地服务仅监听 `127.0.0.1`。程序不监听实体键盘。浏览器源会显示你选定的标签，录制前可在预览里确认。

## 从源码构建

在 Windows x64 上安装 .NET 10 SDK，在项目根目录运行以下命令。

```powershell
dotnet test FlydigiOverlay.slnx -c Release
dotnet publish src/FlydigiOverlay.App -c Release -r win-x64 --self-contained false -o dist/lite
dotnet publish src/FlydigiOverlay.App -c Release -r win-x64 --self-contained true -o dist/full
```

[架构说明](Architecture.md) · [显示规则](DisplayRequirements.md) · [手柄数据格式](Vader5Pro-HID.md)

本项目是独立的非官方工具。飞智、Flydigi 及相关标志归各自权利人所有。
