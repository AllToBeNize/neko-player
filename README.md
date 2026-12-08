# Neko Player

Windows x64 本地视频播放器。进度和播放控件位于画面下方。右侧播放列表可用 + 添加文件，也可直接拖入多个文件。双击切换，播完自动播放下一项。列表和显示状态会在下次打开时恢复。

[下载 Windows 版](https://github.com/AllToBeNize/neko-player/releases/latest)

安装包和便携包都能从「设置 → 更新」检查版本，下载后可选择重启更新。便携包请完整解压后运行。

| 默认键 | 操作 |
| --- | --- |
| Space | 播放 / 暂停 |
| D / F | 后退 / 前进，默认一次 1 帧 |
| E / R | 后退 / 前进，默认一次 5 秒 |
| ← / → | 后退 / 前进时间的备用快捷键 |
| W / S | 增大 / 减小音量，默认一次 5 个百分点 |
| ↑ / ↓ | 增大 / 减小音量的备用快捷键 |
| M | 静音 / 取消静音 |
| Ctrl+O | 打开文件 |
| F11 | 全屏 / 退出全屏 |
| F6 | 显示 / 隐藏播放列表 |
| PageUp / PageDown | 播放上一个 / 下一个文件 |

「设置」分为外观、快捷键、步进与缓存、更新四个页签，顶部搜索可跨页找设置。快捷键可改绑或留空取消绑定，三个步进量可独立调整，音量条旁显示当前百分比。保存后立即生效，并写入
`%LOCALAPPDATA%\neko-player\settings.json`。

音量和静音状态自动保存在同一目录的 `audio.json`，下次打开时恢复。

时间条上方的短刻度显示当前帧号，可拖动选择附近的帧。拖动时优先使用附近的预览缓存，缓存以当前位置为中心，保留当前帧和前后各十帧。走出这一段时才更新缓存范围。设置中可以关闭缓存。D/F 逐帧始终使用播放器画面。

「设置 → 外观主题」提供夜紫、石墨、海蓝和云白。点击色卡会即时预览，保存后在下次启动时沿用，取消会恢复原主题。

「制作 GIF」以当前播放位置作为初始起点。在左侧画面拖框、填写起止秒数，并调整输出宽度、帧率和最大颜色数。点击「生成预览」会循环播放实际编码的 GIF 并显示文件大小，「保存 GIF」会保存同一份文件。

## 本地构建

- 安装 .NET 10 SDK。发布包已带 .NET 10 Desktop Runtime。
- 取 Windows x64 的 libmpv（0.40 或更新），将 `libmpv-2.dll` 放在项目的 `runtime/`，构建会复制到输出目录。 [mpv 发布页](https://github.com/mpv-player/mpv/releases)
- 帧索引、预览缓存和 GIF 工具使用 `ffprobe.exe` 和 `ffmpeg.exe`。将它们放入 PATH，或连同运行依赖放在播放器旁。

```powershell
dotnet build -c Release
explorer.exe (Resolve-Path .\bin\Release\net10.0-windows\NekoPlayer.exe)
```

## 发布后续版本

1. 在 `NekoPlayer.csproj` 中更新 `Version`，可为该版本在 `releases/` 加一份更新说明。
2. 提交后推送同版本的 `vX.Y.Z` 标签。GitHub Actions 会生成安装包、便携包和更新资源，再发布到 Releases。
3. 如需在本地先打包，可运行 `pwsh -File release.ps1 -Version X.Y.Z`。产物在 `dist/vX.Y.Z/`。手动发布时，将该目录下的安装包、便携包、`*-full.nupkg`、`releases.win.json` 和校验文件上传到同一个正式 Release。
