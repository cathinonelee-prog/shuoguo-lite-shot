# 开发与构建

[返回 README](../README.md) · [使用指南](user-guide.md) · [架构说明](architecture.md)

## 环境

- Windows 10 / 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- 生成安装包需要 [Inno Setup 6](https://jrsoftware.org/isinfo.php)（`ISCC.exe`）

## 从源码构建

```powershell
# 运行核心单测
dotnet run --project tests/SnapPin.Core.Tests -c Release

# 构建应用
dotnet build src/SnapPin.App -c Release

# 测试 + 构建 + 发布自包含文件夹、zip 和安装程序
./scripts/build.ps1 -Publish
```

`-Publish` 输出：

- 文件夹：`artifacts/ShuoGuoLiteShot-win-x64/`
- 压缩包：`artifacts/ShuoGuoLiteShot-win-x64.zip`
- 安装程序：`artifacts/ShuoGuoLiteShot-Setup-<版本>.exe`

构建脚本会在 PATH、`%LOCALAPPDATA%\Programs\Inno Setup*`、Program Files (x86) 和 Program Files 查找 `ISCC.exe`；没有安装时，`-Publish` 会给出提示并失败，普通 `dotnet build` 不需要它。发布前会读取 `src/SnapPin.App/SnapPin.App.csproj` 里的 `<Version>`。

手动发布文件夹版的等价命令：

```powershell
dotnet publish src/SnapPin.App -c Release -r win-x64 --self-contained true -o artifacts/ShuoGuoLiteShot-win-x64
```

> 发布版本使用自包含文件夹版，而不是单文件版。单文件版的首次启动需要把运行时解压到 `%TEMP%\.net`，在受限环境中可能失败。  
> 受限自动化环境生成的产物可能继承 Windows 的 Low 完整性标签；托盘图标和 AppData 写入会被系统拒绝。`scripts/build.ps1 -Publish` 会在发布后把文件重置为 Medium 完整性。

## 测试

- `tests/SnapPin.Core.Tests` 使用 xUnit v3，包含 17 个核心算法测试，覆盖 ImageBuffer 与长截图拼接。
- `dotnet run --project tests/SnapPin.Core.Tests -c Release` 可以避开本环境里 `dotnet test` 的 MTP 命名管道问题。

已做过的主要桌面自动化验证：

- 选区拖拽 / 移动 / 手柄缩放、8 类标注、撤销、复制 PNG 到剪贴板、保存、贴图缩放 / 拖动 / 关闭。
- 长截图自动滚动与手动滚动、预览自动跟随底部、选区提示层鼠标穿透且不进入截图。
- 像素放大镜、对准线、空心十字中心像素、放大镜自动换边，以及方向键的 1 px 微调。
- 主界面隐藏后抓屏不包含自身、右键取消、截图结束后主界面保持隐藏、托盘左键唤回主界面、单实例。
- 元素自动建议：悬停显示范围、滚轮切换祖先链、`Tab` 开关、单击采用、按住拖动改为手动框选。
- 自动更新：从旧版本检查、下载、校验、退出旧进程、替换文件、重启；设置中可关闭启动自动检查，手动检查不受开关影响。
- 自定义快捷键：按键录制、单独 F 键、非法组合和冲突提示、`Esc` 取消、保存与重新注册。
- 安装程序：当前用户目录静默安装、启动、卸载项与目录清理。

## 发布到 GitHub

推送版本标签会触发 `.github/workflows/release.yml`：Windows 运行器测试并构建 Release，生成本地文件夹、便携 zip 和 Inno Setup 安装程序，然后创建 GitHub Release 并上传两种资产。

```powershell
git tag -a v1.0.0 -m "硕果工坊-轻便截图 1.0.0"
git push origin v1.0.0
```

`release.yml` 根据标签值选择对应版本的 `ShuoGuoLiteShot-Setup-<版本>.exe` 上传；不要在 `artifacts/` 中保留旧版本安装程序。`scripts/build.ps1` 会在构建前清理旧 Setup 文件。

## 项目结构

```text
src/SnapPin.Core/          图像缓冲与长截图拼接算法（无 UI 依赖，有单元测试）
src/SnapPin.App/           WPF 应用：界面、捕获、标注、剪贴板、贴图、托盘、设置、更新
tests/SnapPin.Core.Tests/  xUnit v3 测试项目
docs/user-guide.md         面向用户的使用指南
docs/development.md        本文档：开发、测试与发布
docs/architecture.md       内部架构与算法说明
docs/screenshots/          界面截图
docs/gifs/                 功能演示 GIF
docs/release-notes-v1.0.0.md  v1.0.0 的 GitHub Release 说明
installer/                  Inno Setup 安装脚本与简体中文语言文件
scripts/build.ps1           测试 / 构建 / 发布脚本
tools/generate_icon.py      应用图标生成脚本（Pillow）
```

## 命名与数据位置

为兼容现有安装的设置与热键，代码命名空间、项目名和数据目录仍沿用早期内部代号 `SnapPin`；对外显示名称统一为「硕果工坊-轻便截图」，可执行文件为 `ShuoGuoLiteShot.exe`。

- 设置：`%APPDATA%\SnapPin\settings.json`
- 日志：`%LOCALAPPDATA%\SnapPin\logs\snappin-yyyyMMdd.log`
- 保存目录：`图片\硕果工坊-轻便截图`
- 可用 `SNAPPIN_DATA_DIR` 覆盖设置 / 日志根目录，`SNAPPIN_SAVE_DIR` 覆盖默认保存目录。
