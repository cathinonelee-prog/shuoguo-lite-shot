<div align="center">

# 硕果工坊-轻便截图

**Windows 上轻便、顺手、本地优先的截图工具。**

快速截图 · 元素自动建议 · 标注 · 长截图 · 贴图

[![Version](https://img.shields.io/github/v/release/cathinonelee-prog/shuoguo-lite-shot?label=version)](https://github.com/cathinonelee-prog/shuoguo-lite-shot/releases/latest)
[![License](https://img.shields.io/badge/license-MIT-3da639)](LICENSE)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011%20x64-2d7ff9?logo=windows&logoColor=white)

[立即下载](https://github.com/cathinonelee-prog/shuoguo-lite-shot/releases/latest) · [使用指南](docs/user-guide.md) · [更新日志](CHANGELOG.md) · [问题反馈](https://github.com/cathinonelee-prog/shuoguo-lite-shot/issues)

</div>

![硕果工坊-轻便截图 主界面](docs/screenshots/home.png)

**当前版本：1.0.0（首个公开正式版）**。它把“截图、整理、贴到屏幕上”做成一件顺手的小事：默认按 `Ctrl + Shift + A` 就能开始，鼠标停在网页元素或窗口控件上会直接给出范围，标注和长截图也不用来回切换工具。

## 为什么值得一试

- **选中整个元素，不用手动瞄**：悬停自动给出按钮、文字、卡片、窗口等范围；单击采用，按住拖动仍可手动框选。
- **细到 1 个像素也能对齐**：放大镜、对准线、8 个缩放手柄和方向键微调，适合对齐界面、标注细节。
- **截图之后直接贴出来**：截图结果可以一键置顶贴在图面上，继续对照、复制、缩放、保存。
- **长内容一次截完**：自动或手动滚动页面并拼接成一张长图，固定页眉、页脚只会出现一次。
- **本地处理，没有账号**：不登录、不上传截图、不保存历史记录。联网仅用于检查和下载软件更新。

## 功能演示

![元素自动建议、滚轮切换层级、单击采用与标注——功能演示](docs/gifs/element-suggest-annotate.gif)

上面的 GIF 是实际操作的屏幕帧（示例页面仅用于演示）：

1. 鼠标停在文本上，自动出现建议范围；
2. 滚轮向上切到卡片，再向下回到文本；
3. 单击采用当前范围，工具栏随即出现；
4. 选择矩形 / 箭头工具，直接在选区上标注。

更多界面：[设置界面](docs/screenshots/settings.png) · [标注演示截图](docs/screenshots/annotate.png)

## 主要功能

| 功能 | 说明 |
| --- | --- |
| 快速截图 | 全局快捷键、托盘或主界面唤起；按鼠标所在显示器抓屏。 |
| 元素自动建议 | 识别网页与桌面窗口中的元素范围；`Tab` 开关，滚轮上 / 下切换父容器和更小的元素。 |
| 像素级对准 | 13×13 像素放大镜、水平 / 垂直对准线、空心中心准星；方向键每次微调 1 px。 |
| 标注 | 矩形、椭圆、箭头、画笔、文字、马赛克；5 种颜色、3 档线宽、撤销。 |
| 选区调整 | 8 个手柄缩放，选区内拖动移动；显示物理像素尺寸。 |
| 复制 / 保存 | 完成后复制到剪贴板，或保存为 PNG。 |
| 贴图 | 置顶窗口，可拖动、滚轮缩放、复制、保存、原始大小 / 适应屏幕和关闭。 |
| 剪贴板贴图 | 默认 `Alt + Shift + V`：把剪贴板里的图片直接贴出来。 |
| 长截图 | 自动 / 手动滚动拼接；自动识别整行固定页眉、页脚；长图可预览、复制、保存或贴图。 |
| 个性化 | 截图和贴图快捷键直接按键录制，支持恢复默认；可设置开机启动。 |
| 自动更新 | 安装版和便携版都能自动检查并更新；可在设置中关闭启动自动检查，随时手动检查。 |
| 安装与卸载 | 提供用户级安装程序（无需管理员权限）、便携版 zip 和标准卸载项。 |

## 30 秒上手

1. 启动后按 `Ctrl + Shift + A`（或右键托盘图标 → **截图**）。
2. 把鼠标移到想截的元素上：**单击**采用建议范围；**按住拖动**则手动框选。
3. 选区出现后，点击工具开始标注；按 `Enter` 复制并完成，或点 `保存` / `贴图`。
4. `Esc`、右键浮层或工具栏「取消」都可以退出截图。

| 常用操作 | 快捷方式 |
| --- | --- |
| 唤起截图 | `Ctrl + Shift + A`（可改） |
| 从剪贴板贴图 | `Alt + Shift + V`（可改） |
| 采用建议范围 | 单击 |
| 手动框选 | 按住左键拖动 |
| 切换建议层级 | 滚轮：向上父容器，向下更小的元素 |
| 自动建议开关 | `Tab`（尚未建立选区时） |
| 完成并复制 | `Enter`、`Ctrl + C` 或双击选区 |
| 撤销上一个标注 | `Ctrl + Z` |
| 取消截图 | `Esc` 或右键 |

完整快捷键与逐项说明见 [使用指南](docs/user-guide.md)。

## 下载安装

当前版本：**1.0.0**　系统要求：Windows 10 / 11 x64。安装版和便携版都自带运行环境，不需要另装 .NET。

### 安装版（推荐）

1. 打开 [Releases](https://github.com/cathinonelee-prog/shuoguo-lite-shot/releases/latest)，下载 `ShuoGuoLiteShot-Setup-1.0.0.exe`。
2. 双击运行安装向导，默认安装到 `%LOCALAPPDATA%\Programs\ShuoGuoLiteShot`，不需要管理员权限。
3. 从开始菜单启动「硕果工坊-轻便截图」。桌面快捷方式可选；卸载可在 Windows「设置 → 应用 → 已安装的应用」里完成。

### 便携版

下载 `ShuoGuoLiteShot-win-x64.zip`，**解压整个文件夹**后双击 `ShuoGuoLiteShot.exe`。不要只拷贝 exe，它依赖同目录的自带运行文件。

> 软件尚未做代码签名；Windows SmartScreen 可能提示。点击「更多信息 → 仍要运行」即可。
> 关闭主界面后程序会留在系统托盘；Windows 11 的隐藏图标菜单（`^`）里可以找到它。再次运行 `ShuoGuoLiteShot.exe` 也能唤回主界面。

## 设置与自动更新

![设置界面](docs/screenshots/settings.png)

- **快捷键**：点击设置里的快捷键框，直接按下组合键即可录制；`Esc` 取消，`F1`–`F24` 可单独使用，其他快捷键至少需要一个 `Ctrl` / `Alt` / `Shift` / `Win` 修饰键。
- **启动**：可设置开机自动启动，启动后在后台运行。
- **更新**：`启动时自动检查更新` 默认开启，点击旁边的 `检查更新` 可立即手动检查。关闭自动检查不影响手动检查；托盘菜单也有「检查更新」。
- 更新网络会使用 Windows 系统代理，也识别常见代理环境变量；VPN 的系统代理 / PAC、TUN 模式都可以正常工作，不会绕过代理。下载会校验大小与 SHA-256 摘要（发布页面提供时），确认后才替换并重启。
- 更新需要当前程序目录可写；安装版位于用户目录，通常不需要管理员权限。更新失败不会破坏当前版本。

![更新窗口](docs/screenshots/update.png)

更完整的说明（包括 VPN、手动更新、离线行为和常见错误）见 [使用指南 · 自动更新](docs/user-guide.md#自动更新)。

## 隐私与数据

- 截图、标注、长截图拼图和贴图都在本机处理，**不上传截图、不保存截图历史**。
- 唯一的网络用途是检查和下载软件更新；关闭启动自动检查后，应用启动时不会访问网络。
- 设置保存在 `%APPDATA%\SnapPin\settings.json`，日志保存在 `%LOCALAPPDATA%\SnapPin\logs\`；默认保存目录是 `图片\硕果工坊-轻便截图`。
- 详见 [使用指南 · 数据与隐私](docs/user-guide.md#数据与隐私)。

## 常见问题

- **为什么悬停没有出现建议框？** 有些游戏、纯自绘界面或未向 Windows 暴露控件结构的程序无法识别。此时直接按住拖动即可手动框选，也可以按 `Tab` 关闭自动建议。
- **长截图提示找不到重叠区域？** 把页面往回滚一点再停住，让相邻画面留下重叠；避开固定侧栏、悬浮按钮和滚动条。详见 [长截图](docs/user-guide.md#长截图)。
- **快捷键被占用了？** 在设置里重新录制一个组合；新组合被其他程序占用时会提示并保留原来的快捷键。
- **找不到主界面或托盘图标？** 再运行一次 `ShuoGuoLiteShot.exe` 唤回主界面；Windows 11 也可能把托盘图标收在 `^` 隐藏图标里。
- **更新失败怎么办？** 检查网络 / VPN 后，在设置或托盘再点一次「检查更新」；也可以从 Releases 手动下载安装包覆盖安装。更新失败不会修改当前版本。

更多问题见 [使用指南 · 常见问题](docs/user-guide.md#常见问题与故障排查)。

## 更新日志

首个公开正式版 **1.0.0** 包含：元素自动建议、像素级对准、完整标注工具、长截图与长图预览、贴图 / 剪贴板贴图、自定义快捷键、自动更新和安装包，并重做了主界面与设置界面。

[查看完整更新日志](CHANGELOG.md) · [v1.0.0 发布页](https://github.com/cathinonelee-prog/shuoguo-lite-shot/releases/tag/v1.0.0)

## 更多文档

- [使用指南](docs/user-guide.md) — 功能、快捷键、设置、自动更新和常见问题
- [更新日志](CHANGELOG.md)
- [开发与构建](docs/development.md) — 源码构建、测试和发布流程
- [架构说明](docs/architecture.md) — 内部设计与实现
- [MIT License](LICENSE)

如果它帮你省了一点时间，欢迎点个 Star，或到 [Issues](https://github.com/cathinonelee-prog/shuoguo-lite-shot/issues) 反馈问题和建议。
