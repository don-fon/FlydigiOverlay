# FlydigiOverlay 架构草案

## 首版实现说明

桌面程序使用 WPF 托管 WebView2。编辑器与 OBS 页面共用 SVG 和渲染脚本。桌面端通过 WebView2 消息传递设置与状态，浏览器源仅接收显示结果。编辑器的虚线与选择状态不会传给 OBS。当前采用 500 毫秒轮询读取缓存，尚未引入文件监视器。下文保留设计规划，实际使用见 [README](README.md)。

FlydigiOverlay（飞智手柄输入显示）是为 OBS 设计的手柄输入可视化工具。首版适配飞智黑武士 5 Pro，支持原始按键识别和飞智空间站映射同步。

仓库名称计划使用 `FlydigiOverlay`，各项目的根命名空间与项目名一致。桌面应用发布为 `FlydigiOverlay.exe`。

首版面向 Windows、单只黑武士 5 Pro 和本机 OBS。建议使用 .NET 10、WPF 和内嵌 Kestrel，发布为一个桌面程序。WPF 管理设置和托盘生命周期，透明画面由 OBS 浏览器源加载。设置窗口提供复制地址和打开浏览器预览，预览与 OBS 使用同一页面。

## 数据流

```text
手柄 MI_01 → Raw Input → HID 解码 → 最新物理状态 + 帧间短按 ───┐
                                                              ├→ 发布器 → WebSocket → SVG
空间站缓存 → 映射解析 ──┐                                      │
                        ├→ 按键显隐、标签和装饰 ───────────────┘
WPF 设置 → 本地 JSON ───┘
```

物理键 ID 贯穿全程。以 M1 为例，HID 报告偏移 14 的 0x04 位决定按下状态，空间站配置里的源键编号 18 决定映射，SVG 的 `M1` 组负责显示。切换配置只替换文字。即使两个背键都映射到 F2，也能分别高亮。无需监听键盘，也不向手柄或飞智软件写入配置。

## 项目边界

```text
FlydigiOverlay.slnx
src/
  FlydigiOverlay.Core/             net10.0
    Input/                         ControlId、PadState、Vader5Decoder、FrameAccumulator
    Mapping/                       FlydigiProfileReader、MappingSnapshot
    Display/                       DisplaySettings、LabelMode、LayoutResolver
  FlydigiOverlay.App/              net10.0-windows
    Input/                         RawInputWindow、设备枚举与热插拔
    Mapping/                       FlydigiCacheMonitor
    Settings/                      JsonSettingsStore
    Hosting/                       OverlayServer、FramePublisher
    UI/                            WPF 设置窗口、视图模型和托盘
    wwwroot/                       overlay.html、overlay.js、overlay.css、vader5-wireframe.svg
tests/
  FlydigiOverlay.Tests/            解码、映射、显示规则及传输测试
```

App 引用 Core。Core 只处理报告字节、配置内容和状态转换，不访问窗口、文件系统或网络。App 负责所有外部资源的启动、重连与释放。首版不拆独立服务，前端使用原生 JavaScript。现有 Python 脚本保留作对照，发布包无需 Python。

## 输入与画面时序

- 按 [HID 实测记录](Vader5Pro-HID.md) 筛选设备与校验每条报告。独立消息线程接收后台 Raw Input，逐条遍历批量报告。高频回调只解码和更新内存，避免逐包刷新 WPF、序列化或读取映射。
- 实测约 490 Hz，建议按 60 Hz 发布画面。摇杆和扳机保留最新值，按键额外累计两帧之间的按下沿。若一次按下和松开都落在同一帧间隔内，至少显示一帧，再发送释放帧。可选高亮延时仅影响显示。扳机保留数字位和模拟量两个值。
- 设备断开或报告超时立即清空按键、短按记录和轴值，发送归零帧。重新连接后等待有效报告。Select、Start、Fn 和 Turbo 已实测，Home 仅保留图标，尚未确认高亮位。

## 映射与显示

- 将 [只读脚本](read_flydigi.py) 中验证过的字段移植到 C#，使用 Protobuf 读取器跳过未知字段。启动时读 `Configs/Controller/f5/cache`，用 `onboard` 下同名文件比对槽位。标签直接取自缓存，槽位只作辅助信息。多个设备文件无法匹配时由用户指定，避免按修改时间猜测。
- 监视文件创建、替换和修改，短暂合并重复通知，补充低频轮询。文件写入中先重试，完整解析后一次替换映射。持续失败时回退物理键名，设置窗口提示原因。缓存仅代表空间站最近同步的状态，无法保证离线切换后仍然准确。
- 遵循[显示需求](DisplayRequirements.md)。建议提供全局默认模式和逐键覆盖。隐藏按键优先级最高，整个控件不绘制。可见时只允许 `Physical`、`Mapped`、`None`。仅 Mapped 模式使用手动标签、自动映射、物理键名的优先顺序。None 保留轮廓与高亮，不回填文字。
- 设置保存在 `%LocalAppData%/FlydigiOverlay/settings.json`，含版本号，采用临时文件替换。个人设置与空间站缓存分开，切换配置时不覆盖显隐偏好。
- 以 [第二版 SVG](vader5-wireframe.svg) 为唯一图形源，移除正式页面中的演示输入。给 V 形饰条和十字键底座增加独立标识，Logo 与 Home 的逻辑状态分离。摇杆位移和 L3/R3 按压分别驱动。方向箭头、菜单图标等符号与文字标签分组，映射文字不能与原符号重叠。

## OBS 接口

- 默认地址建议为 `http://127.0.0.1:17890/overlay`，仅绑定本机回环地址。端口占用时在设置窗口提示并允许修改。只提供内置静态资源和只读状态流，校验 WebSocket 来源，不暴露配置文件、设备序列号或日志。
- 连接时先发完整显示配置和当前状态。配置变化时更新 `layout`，包含最终标签、显隐和装饰开关。输入变化时发送 `frame`，包含序号、连接状态、按键、双摇杆和扳机。定期发送心跳。每个客户端独立发送，慢客户端合并过期帧并保留短按，避免阻塞采集。
- 页面仅更新变化的 SVG 节点，标签通过 `textContent` 写入。断线时清空高亮并自动重连。关闭设置窗口后托盘继续运行，明确退出时释放设备、文件监视器和本地端口。

## 实施顺序与验收

| 阶段 | 可验证结果 |
| --- | --- |
| 1. 输入与渲染 | 用合成报告验证长度、报告头、摇杆极值、扳机行程及 M1 + M2 同按。真机在 OBS 中点亮悬浮背键，快速点按可见，拔线后归零。 |
| 2. 映射同步 | 对照只读脚本确认 F 的 9 个映射。复测 F → 配置4 → F，标签自动更新。损坏缓存、未识别映射和重复目标键不影响物理输入。 |
| 3. 个性化 | WPF 可调整逐键显隐、三种键名模式、Logo 与 V，OBS 即时生效。重启后设置保留。验证隐藏全部方向键后底座消失。 |
| 4. 录制与发布 | 同开浏览器预览与 OBS，测试场景切换、程序重启、手柄重连、端口冲突及 360 像素宽录制可读性。 |

测试使用合成配置与脱敏报告，不提交个人缓存。首版不承诺宏展开、其他手柄型号或未测试连接模式。
