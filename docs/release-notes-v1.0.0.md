# 硕果工坊-轻便截图 v1.0.0 · 首个公开正式版

Windows 10 / 11 x64 · 免费开源 · 截图本地处理，不上传

**第一个公开大版本来了。** 从这一版开始，安装包、自动更新、自定义快捷键、元素级自动建议和完整使用文档都已准备好，可以直接下载使用。

![主界面](https://raw.githubusercontent.com/cathinonelee-prog/shuoguo-lite-shot/v1.0.0/docs/screenshots/home.png)

## 这一版能做什么

- **元素自动建议**：鼠标停在网页元素或窗口控件上，自动给出范围；单击采用，按住拖动手动框选。`Tab` 开关自动建议，滚轮切换父容器 / 更小元素。
- **像素级截图**：8 个手柄、13×13 放大镜、对准线、方向键 1 px 微调。
- **标注**：矩形、椭圆、箭头、画笔、文字、马赛克；5 种颜色、3 档线宽、撤销。
- **长截图**：自动 / 手动滚动拼接，自动识别整行固定页眉、页脚；带长图预览、复制、保存和贴图。
- **贴图**：置顶悬浮、拖动、滚轮缩放；`Alt + Shift + V` 直接贴出剪贴板图片。
- **按自己的习惯用**：快捷键可直接按键录制；主界面 / 设置界面焕新；可设置开机启动。
- **安装与更新**：提供用户级安装包与便携 zip；支持启动自动检查（可关闭）和随时手动检查，确认后自动下载、校验并重启。

![元素自动建议、滚轮切换层级、单击采用和标注](https://raw.githubusercontent.com/cathinonelee-prog/shuoguo-lite-shot/v1.0.0/docs/gifs/element-suggest-annotate.gif)

## 下载

- [安装版 ShuoGuoLiteShot-Setup-1.0.0.exe](https://github.com/cathinonelee-prog/shuoguo-lite-shot/releases/download/v1.0.0/ShuoGuoLiteShot-Setup-1.0.0.exe) — 推荐，按当前用户安装，不需要管理员权限。
- [便携版 ShuoGuoLiteShot-win-x64.zip](https://github.com/cathinonelee-prog/shuoguo-lite-shot/releases/download/v1.0.0/ShuoGuoLiteShot-win-x64.zip) — 解压整个文件夹后运行 `ShuoGuoLiteShot.exe`。
- 两个版本都自带运行环境，不需要另外安装 .NET。

## 开始使用

1. 启动后按 `Ctrl + Shift + A` 进入截图（可在设置中改键）。
2. 鼠标悬停在元素上，单击采用建议范围；或按住拖动，手动框选。
3. 选择标注工具；按 `Enter` 复制并完成，或点「保存」「贴图」。
4. `Esc`、右键或「取消」退出截图。

详细说明：[使用指南](https://github.com/cathinonelee-prog/shuoguo-lite-shot/blob/v1.0.0/docs/user-guide.md)  
完整更新：[更新日志](https://github.com/cathinonelee-prog/shuoguo-lite-shot/blob/v1.0.0/CHANGELOG.md)

## 说明

- 截图、标注、长截图与贴图都在本机处理；不登录、不上传截图、不保存历史。联网仅用于检查和下载更新。
- 软件尚未做代码签名，Windows SmartScreen 可能提示；选择「更多信息 → 仍要运行」即可。
- 自动建议依赖目标程序向 Windows 暴露的控件结构；游戏、纯自绘界面等无法识别时，仍可手动拖框。
- 自动更新使用 Windows 系统网络和系统代理，支持 VPN 的系统代理 / PAC / TUN 模式。
- 遇到问题或有建议：[GitHub Issues](https://github.com/cathinonelee-prog/shuoguo-lite-shot/issues)
