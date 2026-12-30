# 硕果工坊-轻便截图 架构说明

## 目标

「硕果工坊-轻便截图」是一个本地处理优先的 Windows 截图工具，核心体验参考微信 / 钉钉截图：

> 代码工程内部沿用早期代号 `SnapPin`（命名空间、项目目录、设置与日志目录），以保持现有安装的设置和热键兼容；对外产品名称和可执行文件名使用「硕果工坊-轻便截图」/ `ShuoGuoLiteShot.exe`。

1. 一个快捷键进入全屏选区；
2. 在选区之上直接标注，复制后可直接粘贴到聊天窗口；
3. 选区可以贴到所有窗口上方，拖动、缩放；
4. 对一个滚动视口连续取帧，自动拼接为一张长图。

项目目前是一个可运行的 MVP，而不是最终形态。设计上优先保证了 Windows 桌面能力（全局热键、置顶窗口、屏幕捕获、剪贴板）的可靠性，并且不引入 Electron、浏览器运行时或网络依赖；只有更新模块用 .NET 内置 `HttpClient` 访问 GitHub Releases。

## 技术选型

| 领域 | 选择 | 原因 |
| --- | --- | --- |
| 语言 / 运行时 | C# / .NET 10 | Windows 桌面 API 互操作直接，开发效率高 |
| UI | WPF | 成熟的矢量绘制、布局、Window 管理与 XAML 设计能力，适合覆盖层与工具栏 |
| Win32 | P/Invoke | 全局热键、显示器枚举、`SetWindowPos`、鼠标滚轮事件等 |
| 托盘 | `System.Windows.Forms.NotifyIcon` | 仅用于托盘图标 / 菜单，不参与主要 UI |
| 屏幕捕获 | GDI `Graphics.CopyFromScreen` | 依赖少、启动快；MVP 足够覆盖常规桌面应用 |
| 图像合成 | WPF `DrawingVisual` + `RenderTargetBitmap` | 标注、文字、马赛克共用一套渲染实现 |
| 长图拼接 | 自研 C# 算法 | 无第三方依赖，便于测试与后续替换 |
| 测试 | xUnit v3 + Microsoft Testing Platform | 核心算法纯 C#，测试项目是独立可执行程序 |

## 项目结构

```text
ShuoGuoLiteShot.slnx
global.json                     # .NET 10 的 dotnet test MTP runner 配置
src/
  SnapPin.Core/                 # 无 UI 依赖，可单测
    Imaging/ImageBuffer.cs      # 紧致 BGRA32 像素缓冲
    Imaging/PixelRect.cs
    Stitching/LongScreenshotStitcher.cs
  SnapPin.App/                  # WPF 应用
    Capture/OverlayWindow.cs    # 选区 + 标注 + 工具栏
    Capture/PinWindow.cs        # 置顶贴图窗口
    Capture/LongCaptureWindow.* # 长截图工具条 / 滚动会话
    Capture/ImagePreviewWindow.*# 长图预览、复制、保存、贴图
    Services/                   # 捕获、合成、剪贴板、热键、托盘等
    Models/                     # 设置、热键、标注模型
    HomeWindow.* SettingsWindow.*
tests/SnapPin.Core.Tests/       # xUnit v3 核心算法测试
docs/                           # 截图与架构说明
tools/generate_icon.py          # 应用图标生成脚本（Pillow）
```

## 截图与标注管线

1. **唤起**：托盘、主界面按钮或 `RegisterHotKey` 注册的全局快捷键触发 `App.StartCapture`。如果来自可见的主界面，先隐藏它并通过 `Dispatcher.Yield` + 160 ms 等待 WPF/DWM 真正移除窗口表面，再开始抓屏，避免截到 SnapPin 自己。
2. **捕获**：`MonitorService.GetMonitorFromCursor` 取得鼠标所在显示器的物理矩形，`ScreenCaptureService.Capture` 一次性抓取整屏到 `ImageBuffer`（BGRA32，stride = width × 4，alpha 置 255）。
3. **遮罩层**：`OverlayWindow` 以无边框窗口通过 `SetWindowPos` 覆盖该显示器的物理坐标。窗口内部用 DIP 坐标绘制，因此用 `_image.Width / ActualWidth` 得到像素换算比例；选区 / 标注全部保存在**物理像素坐标**中，显示时除以比例。
4. **选区**：`OverlayWindow` 自己处理鼠标命中测试，不用 `Thumb` 控件。8 个手柄做缩放，选区内部拖动做移动，拖动外部做新选区。选区移动 / 缩放时保留已有标注；新建选区时清空旧标注。`SetSelection` 会把四条边取整到整数物理像素。右键浮层任意非文本区域（选区外的灰色区域也可）关闭浮层并取消截图。
5. **标注模型**：`Annotation` 保存 `Kind`、物理像素矩形 / 起止点 / 点列、文本、颜色、线宽（像素）、字号（像素）与马赛克块大小。同一份模型既供覆盖层 `AnnotationLayer.OnRender` 绘制，也供最终导出。
6. **导出**：`AnnotationComposer.Compose(source, annotations, crop)` 使用 `DrawingVisual` 绘制并 `RenderTargetBitmap` 栅格化到目标裁剪区域。无标注时直接按字节裁剪，避免多余的颜色转换。
7. **复制**：`ClipboardService.TryCopyImage` 把 `BitmapSource` 和一份原始 PNG `MemoryStream` 放入 `DataObject`，再调用 `Clipboard.SetDataObject`。PNG 必须用流承载，`byte[]` 会被 WPF 序列化为二进制对象，导致外部程序读取到非 PNG 数据。剪贴板被占用时短暂重试。
8. **从剪贴板贴图**：`ClipboardService.TryGetImage` 通过 `Clipboard.GetImage()` 读取图片，必要时转换到 `Bgra32` 并复制成 `ImageBuffer`。全局「贴图」快捷键（与截图快捷键分开注册）调用 `App.PinFromClipboard`，由 `PinWindow.ShowPinned` 显示；主界面「贴出图片」与托盘「贴图」复用同一路径。
9. **保存**：`ImageIo.SavePng` 使用 `PngBitmapEncoder`；默认目录为「图片\硕果工坊-轻便截图」，文件名带时间戳。

### 元素自动建议

- `OverlayWindow` 在「尚未建立选区、auto-suggest 开启、鼠标未拖动」时，用 `DispatcherTimer`（70 ms 防抖）调用 `ElementSuggestionService.FindChain`。
- 为让 `AutomationElement.FromPoint` 识别浮层下方的元素，服务用 `SetWindowRgn` 在当前浮层上临时挖一个 9×9 的命中测试小孔，调用完成立刻恢复整窗 region；浮层本身不隐藏、不闪烁，输入消息在主线程同步恢复 region 后才继续处理。
- 从命中的 UIA 元素开始，用 `RawViewWalker` 向上收集最多 32 层祖先；过滤自身进程、offscreen、超出当前显示器、与相邻候选相同矩形的元素，遇到顶层 `ControlType.Window` 后停止。候选坐标转换为浮层本地整数像素矩形。
- `ElementSuggestion` 链按「最小 / 最深 → 父容器 → 窗口」排列。未使用滚轮时始终采用最深元素；滚轮上 / 下移动链索引，并将选择锁定在指定层级，直到鼠标离开该候选范围。单击（`DragMode.PendingSuggestionClick`，移动 < 约 4 DIP）把当前建议框交给 `SetSelection`；超过阈值切换 `NewSelection` 从按下位置手动拖拽。`Tab` 切换 `_autoSuggestEnabled`。
- 生成建议时复用普通选区的遮罩、边框、尺寸徽标与顶部提示；不显示 8 个手柄。自动建议只影响选区，剥离出的元素名称不写入日志。

### 坐标与 DPI

- 进程 manifest 声明 `PerMonitorV2`；`MonitorService` 用 Win32 API 取显示器物理矩形。
- 覆盖层窗口位置 / 大小用 `SetWindowPos` 的物理像素设置，不依赖 WPF 对跨显示器窗口的 DIP 推断。
- 标注在导出时使用物理像素字号，因此在 150% 缩放的屏幕上看到的字号与导出的截图字号视觉比例一致。
- 多显示器、混合 DPI 的覆盖层按「鼠标所在显示器」工作；贴图窗口在跨 DPI 显示器移动时会响应 `DpiChanged`。混合 DPI 下的窗口定位是尽力而为，仍建议在目标机器上实测。

### 像素级对齐

- Move 工具处于活动状态时，`_precisionLayer` 绘制两条 1 DIP 宽的水平 / 垂直对准线，交点位于鼠标当前像素的中心；鼠标在工具栏或文本输入框上时隐藏。
- `PixelMagnifier` 是 13×13 像素网格（每格 11 DIP，显示 X / Y 坐标）；像素从**未变暗的原始抓屏**采样。它的十字准星四条臂在中心像素边界处断开，中心像素仅用青色边框标出，不会被准星覆盖。
- `UpdatePrecisionTools` 以鼠标位置为基准依次尝试四个屏幕角落；光标进入放大镜时，下一次鼠标移动会换到另一侧，靠边时也会自动换角。
- 方向键（`OnPreviewKeyDown`，没有文本编辑时）：未拖动且无选区用 `NudgeCursorByOnePixel` 通过 `SetCursorPos` 移动真实光标 1 个物理像素并刷新对准线与放大镜；拖动新选区（`NewSelection`）、移动选区（`MoveSelection`）或手柄缩放（`ResizeSelection`）期间也调用它，再通过 `ApplyDragPoint` 立即推进当前拖动 1 px，所以按住鼠标不松开时也能微调终点 / 边 / 角；尚未进入拖动且已有选区时调用 `MoveSelectionByOnePixel`，只整体移动选区 1 px、保持尺寸不变。Shift 不再改变选区大小。文本输入时方向键仍交给 `TextBox`。

## 长截图

### 会话流程

1. 用户先在普通截图中选好区域，点击「长截图」；或在主界面 / 托盘选择「长截图」，拖出新选区后自动进入。
2. `LongCaptureWindow` 显示在选区外（下方 → 上方 → 右侧 → 左侧，避不开则报错）。同时会显示 `LongCaptureFrameWindow`：它与截图浮层使用相同的遮罩色和蓝色边框，但通过 `WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` 变成可穿透、不抢焦点的置顶提示层；边框和标签全部画在选区外侧，遮罩透明孔正好露出选区，所以不会被逐帧抓进长图。
3. 计时器每 140 ms 抓一次选区画面。第一帧会**重新抓取**，避免使用打开覆盖层之前的旧画面。
4. 没有滚动时反复抓到同一帧（64 位哈希相同），连续稳定两帧才认为「页面已停」。
5. 停稳的新帧交给 `LongScreenshotStitcher.TryAppend`。它返回 `Added / Duplicate / NoOverlap / HeightLimitReached / InvalidFrame`。
6. 「自动滚动」把鼠标移到选区中心，使用 `mouse_event(MOUSEEVENTF_WHEEL)` 发送滚动；鼠标事件会穿过遮罩落到原页面。每次只发送一个滚轮刻度（大步滚动是「滚动幅度过大」的主要来源），等页面停稳并尝试拼接后再发下一次；连续两轮没有新内容或拼接失败就停止，交还给用户点「完成」。手动滚动则是每一帧变化都尝试 `TryAppend`，所以平滑滚动中的中间帧也能被利用；只有停稳后的 `NoOverlap` 才显示提示。
7. 每次 `UpdatePreviewAndStats` 更新缩略图后调用 `PreviewScroll.ScrollToEnd()`，让长截图工具条里的小预览始终跟随最新拼接的底部。

### 拼接算法

`LongScreenshotStitcher` 的约束是：新帧与已有长图必须有足够的垂直重叠。

- 每一行被压缩成 32 个平均亮度桶作为快速签名。
- 先在允许的范围内从**最大重叠**开始扫描（即每次尽量少追加，避免漏掉内容）。
- 签名比较允许少量行不一致（例如闪烁光标 / 小图标）；再做逐像素容差比较，失配像素占比上限由 `MaxMismatchRatio` 控制（默认 0.5%）。
- 只有包含足够「有信息量」的行（行内明暗差 ≥ 16）的匹配才算数，否则给纯白 / 纯色重叠判失败，防止空白段落误匹配。
- 整帧与长图最后 H 行相同判 `Duplicate`；没有可接受重叠判 `NoOverlap`。
- 默认最小重叠约为帧高的 5%（12–80 px），比早期的 10% 更宽容；仍会做签名和像素容差验证，可在 `StitchOptions` 中覆盖。
- 高度预算：选区宽 × 长图高 ≤ 150 MB，硬上限 30,000 px。
- **固定条带识别**：strict 匹配失败且当前只有一帧时，比较第一帧和新帧；找出顶部、底部保持不动的连续行。候选边界会包含「整段静态区」和去掉无信息空白后的边界，并用临时拼接逐一验证；优先采用 strict 通过且重叠最大的候选。选定后固定条带只存一次，后续帧只把中间滚动区送入正常拼接。这样整个浏览器窗口（标签栏 / 地址栏）纳入选区也不会因为顶部不动而失败。
- **第二遍宽容匹配**：strict 匹配失败后，再做一遍更宽的匹配（`RelaxedMaxMismatchRatio` 默认 20%，坏行比例默认 33%，并要求至少 20% 的有信息量行）。宽容匹配只为悬停高亮 / 提示框这类局部变化准备：失配行必须集中在不超过 4 个连续区块（行间隔 ≤ 4），否则拒绝。还曾修复过「只有严格匹配失败才做固定条带检测」的顺序问题：在稀疏文字页上，宽容匹配可能把固定页眉误当作局部差异，留下错误的重叠。

单元测试位于 `tests/SnapPin.Core.Tests`，使用合成噪声 / 稀疏文字页面验证了：正常分步滚动、重复帧、滚动过大、空白重叠拒绝、小范围瞬时差异容忍、固定页眉 / 页脚、悬停差异、高度上限、尺寸不一致、裁剪与行填充处理等。

### 已知约束

- 整行的**固定页眉 / 页脚**会自动识别并只保留一次；**固定侧栏、悬浮按钮、滚动条**仍需避开，这些局部不动的像素会破坏逐像素重叠匹配。界面与 README 都有提示。
- 一次滚动幅度应给相邻两帧留下约 5% 以上重叠；滚过头会得到 `NoOverlap` 提示，可回滚再试。自动滚动已改为单刻度步进，以减少滚过头的概率。
- 自动建议依赖目标程序通过 Windows UI Automation 暴露元素树；纯自绘界面、游戏、受保护内容没有可用元素，仍只能手动框选。浏览器页面是否提供元素级层级取决于其可访问性实现。
- 自动滚动依赖目标窗口能响应鼠标滚轮（Windows 的「悬停时滚动非活动窗口」开启时最顺）；不响应时可直接手动滚动，计时器同样会自动识别。
- GDI 捕获无法保证得到受 DRM 保护内容、某些独占全屏 / 硬件覆盖层或部分远程桌面画面。

## 窗口与生命周期

- `App` 使用命名 `Mutex` 保证单实例，`EventWaitHandle` 在第二次启动时唤起已有实例的主界面。
- 全局 `_captureSessionActive` 防止重复进入截图：覆盖层打开时为真；转入长截图时由长截图窗口的关闭事件释放；贴图 / 预览不阻塞后续截图。
- 截图不会自动重新显示主界面：覆盖层 / 长截图窗口关闭后，`HomeWindow` 保持隐藏状态（无论截图前是否来自主界面）。只有托盘左键、托盘「打开主界面」、再次运行程序等显式 `ShowHome()` 请求才会唤回。
- `SettingsStore` 读写 `%APPDATA%\SnapPin\settings.json`；`Log` 写 `%LOCALAPPDATA%\SnapPin\logs\snappin-yyyyMMdd.log`。这两个目录沿用内部代号 `SnapPin`，以保留现有安装的快捷键与热键设置。`AppStorage` 在启动时探测目录是否可写，受限环境自动回退到程序目录的 `SnapPinData`，再不行用临时目录。开发 / 便携运行时可用 `SNAPPIN_DATA_DIR` 覆盖两者根目录。
- 设置修改热点：截图和贴图各有一个 `GlobalHotkeyService`，修改时先注销两者、再尝试注册新组合；失败时恢复旧组合并保留旧设置。两者不能使用相同的键位组合。
- 托盘图标通过原生 `Shell_NotifyIcon`（`SnapPinTraySink` HwndSource）实现，支持左键唤回主界面、右键 WPF 菜单（截图/贴图/长截图/设置/退出）。发布脚本会在构建后把文件的 Windows 完整性标签设为 Medium；Low 完整性进程会被系统拒绝托盘与 AppData 访问。
- 贴图窗口的最大缩放由 `PinWindow.ComputeMaxZoom()` 根据当前显示器工作区计算；`OnMouseWheel` / `SetZoom` / `DpiChanged` 后会 `ClampIntoWorkArea()`，保证图片在任意缩放级别下都不会伸到工作区外。
- 应用退出时释放托盘、全局热键、命名句柄与互斥量。

## 自动更新与安装包

- 启动约 2.4 秒后 `App.CheckForUpdatesAsync` 调用 `UpdateService.CheckForUpdateAsync`，请求 GitHub `releases/latest` JSON。仅当发布版本大于当前程序集版本（`AssemblyInformationalVersion` 去掉构建元数据）且不是草稿 / 预发布时显示 `UpdateWindow`；启动检查失败只记日志，托盘菜单「检查更新」失败会提示。
- `AppSettings.AutoCheckForUpdates`（默认 `true`）控制启动自动检查；`App.InitializeInstance` 只在开启时调用 `RunStartupUpdateCheckAsync`，并在延迟结束后再次确认开关，关闭时记录日志。设置页「检查更新」按钮、托盘菜单「检查更新」都调用 `App.CheckForUpdatesManuallyAsync()`，不受该设置影响；`_checkingForUpdate` 防止并行检查，手动重复检查会提示正在检查。
- `UpdateService.CreateHttpClient` 使用系统代理：没有显式代理环境变量时调用 `WebRequest.GetSystemWebProxy()`（WinINet 系统代理 / PAC），有 `HTTP(S)_PROXY` / `ALL_PROXY` 时使用 `HttpClient.DefaultProxy`；`UseProxy = true` 且使用 `CredentialCache.DefaultCredentials`。VPN 的系统代理模式和 TUN 模式都由 Windows 网络栈处理，不写死代理、不绕过代理。
- 下载选择 release 中的 `ShuoGuoLiteShot-win-x64.zip` 资产；流式写入 `%TEMP%\SnapPinUpdate\...`，报告进度，核对资产大小，并在 API 提供 `digest` 时核对 `sha256:` 摘要；随后解压并找到 `ShuoGuoLiteShot.exe`。
- 下载完成后用 `ProcessStartInfo` 启动**暂存的新版 exe** 并传入 `--apply-update <当前程序目录> <旧 PID> <版本>`；旧进程退出后，新 exe 在 `OnStartup` 的 helper 分支中等待旧 PID 结束，逐一覆盖程序目录文件（不删除便携数据目录），更新安装版 HKCU Uninstall 的 DisplayVersion，然后启动目标 exe。helper 子进程不申请单实例 Mutex、也不走普通启动分支。
- 更新窗口的下载 / 关闭状态机由 `UpdateWindow` 管理；开始更新后禁用「稍后」并阻止关闭，成功启动 helper 后 `App.BeginUpdateRestart()` 关闭旧进程。任何下载 / 校验 / 目录不可写错误都会停留在窗口并显示原因。
- 安装包由 [installer/ShuoGuoLiteShot.iss](../installer/ShuoGuoLiteShot.iss) 生成：Inno Setup 6、按用户最低权限安装到 `{localappdata}\Programs\ShuoGuoLiteShot`，输出 `ShuoGuoLiteShot-Setup-<版本>.exe`。使用 `ChineseSimplified.isl` 中文语言文件；桌面快捷方式为可选任务，开始菜单 / 卸载器 / Uninstall 注册表项自动生成。AppId 与 `UpdateService.InstallerAppId` 保持一致，供 helper 同步 `DisplayVersion`。
- `scripts/build.ps1 -Publish` 会在生成 zip 后调用 `ISCC.exe`；查找 PATH、`%LOCALAPPDATA%\Programs\Inno Setup*`、Program Files (x86)/Program Files。`release.yml` 用 Chocolatey 安装 Inno Setup 并上传 zip + Setup exe；普通 CI 的 Build 工作流不制作安装包。

## 设置与自定义快捷键

- `AppSettings.Hotkey` / `PinHotkey` 直接保存 `HotkeyOption(ModifierKeys Modifiers, uint VirtualKey)` 录制结果，不再保存固定预设 ID。旧版 `HotkeyId` / `PinHotkeyId` 由 `SettingsStore.Load` 读取并映射到对应手势，保存新设置后旧字段被省略。
- `HotkeyCatalog.IsAcceptable` 要求至少一个修饰键（`Ctrl` / `Alt` / `Shift` / `Win`），或单独的 `F1`–`F24`；拒绝纯修饰键、空键和越界虚拟键。`Normalize` 清理未知修饰位。截图和贴图相同组合在 `SettingsWindow` 与 `App.ApplySettings` 两处校验；`RegisterHotKey` 失败时恢复旧设置并提示。
- `SettingsWindow` 的两个快捷键框是可点击录制的 `Button`：点击后进入录制状态，`PreviewKeyDown` 使用 `e.Key` / `e.SystemKey` / `e.ImeProcessedKey` 和 `Keyboard.Modifiers` 生成候选组合；`Esc` 取消，点击别处或窗口失活也取消。无修饰键的普通键或与另一项冲突时，在窗口底部显示说明并继续录制；有效组合立即更新按钮文本与 UIA 名称。两项各有「恢复默认」。
- `SettingsWindow` 的「更新」卡片包含 `AutoUpdateCheck` 和 `CheckUpdatesButton`：点击后者后禁用按钮并显示「正在检查…」，等待 `CheckForUpdatesManuallyAsync()` 完成（更新窗口或消息框已显示）后恢复；保存时 `AutoUpdateCheck.IsChecked` 写入 `AutoCheckForUpdates`。关闭自动检查只影响下一次启动行为，手动检查仍可用。
- `HotkeyCatalog.Format` 按 `Ctrl → Alt → Shift → Win → 主键` 显示，字母数字、F 键、方向键、翻页键、OEM 标点和数字小键盘有友好名称。`SettingsWindow` 与 `HomeWindow` 采用统一的轻量卡片风格；主界面增加版本徽标、统一每行快捷键标签位置并为较长的自定义组合启用自动换行。界面截图见 `docs/screenshots/`。

## 后续可扩展方向

| 方向 | 说明 |
| --- | --- |
| 捕获后端 | 增加 `Windows.Graphics.Capture` / DXGI Desktop Duplication 后端，提升硬件加速窗口与多屏接缝的捕获质量 |
| 长截图鲁棒性 | 检测并剔除固定侧栏 / 悬浮按钮 / 滚动条；支持水平长截图；跨页面上的空白段更好拼接 |
| 标注编辑 | 选中 / 移动 / 删除单个标注，更多形状（序号、高亮、二维码识别） |
| OCR 与翻译 | 本地 Windows.Media.Ocr；离线翻译模型 |
| 体验 | 截图历史、最近保存位置、代码签名、可自定义保存目录 |
| 质量 | 更多 UI 自动化 / 集成测试；不同 DPI、多显示器、远程桌面、深浅色主题矩阵 |

## 隐私

截图处理完全在本地，不上传截图、不保留历史记录。设置与日志只写本机；日志可能包含异常堆栈，不含截图内容。唯一的网络请求是查询 / 下载 GitHub Releases 中的软件更新；更新包校验失败时不会应用。
