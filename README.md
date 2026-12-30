<h1 align="center">Codex Splash for Windows</h1>

<p align="center">
  启动 Codex 时播放你喜欢的视频，窗口就绪后自动淡出。按 <kbd>Esc</kbd> 或点击画面即可跳过。
</p>

<p align="center">
  <a href="https://github.com/pgandjared/codex-splash-windows/releases/download/v1.2.0/CodexSplash-v1.2.0-Windows-x64.zip"><img src="docs/images/download-windows.svg" width="344" alt="下载 Windows 免安装版 ZIP"></a>
</p>

<p align="center">
  Windows 11 x64 · <a href="https://github.com/pgandjared/codex-splash-windows/releases/download/v1.2.0/CodexSplash-v1.2.0-Windows-x64.zip">ZIP 196 MiB</a> ·
  <a href="https://github.com/pgandjared/codex-splash-windows/releases/tag/v1.2.0">v1.2.0</a> ·
  <a href="https://github.com/pgandjared/codex-splash-windows/releases/download/v1.2.0/CodexSplash-v1.2.0-Windows-x64.zip.sha256">SHA-256</a>
</p>

<p align="center">
  <img src="docs/images/welcome.gif" width="864" alt="手写开场演示：渐变笔触写出 Welcome to Codex，收笔变成云形标志，随后向外扩散">
  <br>
  <sub>Welcome to Codex · 手写开场预览<br>原片为 4K 60 fps，窄窗口自动切换为方形版</sub>
</p>

## 第一次使用

免安装包自带播放器、封面工具和两套动画，无需编译。可以直接预览动画，启动前请先安装 Codex 桌面版或 CLI。

1. **解压**　下载 ZIP，把整个 `CodexSplash` 文件夹解压到可写的位置。
2. **选片**　双击 `CodexSplashManager.exe` 打开「Codex 动画切换」。点「预览」看效果，单击卡片设为片头，设置自动保存。
3. **启动**　点击右上角「立即启动 Codex」。以后双击 `codex-launch.exe` 即可带动画启动，也可以为它创建桌面快捷方式。

<p align="center">
  <img src="docs/images/manager.png" width="864" alt="Codex 动画切换界面，左侧手写片头标有使用中，右侧为 4K 光轨示例，顶部可选画面、时长和音效">
</p>

**只看到一圈涟漪？** 默认开启「跟随加载」。如果 Codex 已打开，片头会很快结束。想每次看完 7.5 秒的手写动画，选择「完整播放」。默认静音，点「音效」旁的「开启」可以听到笔触声。

**用的是 CLI，或启动器找不到 Codex？** 双击 `settings.cmd`，选择 CLI 或指定桌面程序的位置。

## 更换动画和调整播放

- **本地视频**　直接把 MP4、WebM、MKV 或 MOV 拖进窗口，或点「添加视频」一次选择多个文件。移除卡片会保留原文件。
- **Wallpaper Engine**　管理器启动时扫描各个 Steam 库，运行期间自动同步新下载的视频壁纸，跳过重复项、场景与网页项目。新壁纸只加入动画库，单击卡片才会切换。
- **画面**　「跟随 Codex」会匹配窗口大小和位置，也可选全屏或居中。启动器通过 libmpv 和 D3D11 在本地播放，优先使用硬件解码。
- **时长**　可选「完整播放」「前 4 秒」或「跟随加载」。跟随加载时，短视频会循环播放，最长等待 30 秒。

启动器和 Codex 并行运行，保留原有快捷方式和安装目录。「跟随加载」以本地窗口可见、位置稳定且持续响应约 320 毫秒为准，无法判断云端对话的加载进度。

| 入口 | 用途 |
| --- | --- |
| `CodexSplashManager.exe` | 切换片头、画面、时长和音效，管理壁纸同步 |
| `codex-launch.exe` | 按当前设置播放片头并启动 Codex |
| `preview.cmd` | 只预览当前片头 |
| `settings.cmd` | 找不到 Codex 时指定程序路径，或切换到 CLI、设置自定义时长与淡出 |

## 从源码运行

使用上方免安装版可跳过本节。以下命令适用于希望自己编译、测试或修改动画的开发者。

需要 Windows 11 x64、.NET Framework 4.8 或 4.8.1、PowerShell 和已安装的目标应用。编译脚本直接调用 .NET Framework 的 `csc.exe`。

播放需要 64 位 `libmpv-2.dll`。恢复脚本使用 [7-Zip](https://www.7-zip.org/) 解压固定版本的 [mpv Windows 构建](https://github.com/shinchiro/mpv-winbuild-cmake/releases)，并校验压缩包和 DLL 的 SHA-256。渲染示例及生成缩略图需要可从 PATH 调用的 `ffmpeg.exe` 和 `ffprobe.exe`，FFmpeg 需包含 libx264。

在项目根目录打开 PowerShell。首次构建执行以下命令。

```powershell
.\build.ps1
.\manager\build.ps1
.\Restore-Player.ps1
.\animation\Render.ps1
if (!(Test-Path .\config.json)) { Copy-Item .\config.example.json .\config.json }
.\CodexSplashManager.exe
```

如果自动下载失败，也可下载 [固定版本的 mpv 开发包](https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/20261210/mpv-dev-x86_64-20261210-git-afd386480c.7z)，运行 `.\Restore-Player.ps1 -ArchivePath .\mpv-dev-x86_64-20261210-git-afd386480c.7z`。脚本会校验本地压缩包和提取的 DLL，不会改动提供的压缩包。

在管理器里点击「预览」只播放片头，点击「立即启动 Codex」会启动配置的应用。想直接使用自己的视频，可以跳过渲染步骤，打开管理器后添加视频并单击卡片。

可选的桌面快捷方式分别由 `.\New-Shortcut.ps1` 和 `.\manager\New-ManagerShortcut.ps1` 创建。请先把项目放在长期可写的位置。这两个脚本均保留已有的同名快捷方式。

## 生成示例动画

从源码渲染的示例默认静音。生成脚本不会覆盖现有影片，除非显式指定 `-Force`。

| 参数 | 生成内容 |
| --- | --- |
| `-Clip Welcome` | 7.5 秒的手写片头及首帧，横屏 3840 × 2160 和窄窗 2560 × 2560，均为 60 fps |
| `-Clip Intro` | 4 秒的光轨示例，3840 × 2160，60 fps |
| 省略 `-Clip` | 两组影片 |

手写动画的两个画幅共用一张卡片。窗口宽高比小于 1.46 且方形版存在时，启动器自动使用方形版。可用自己的音效重新生成手写片头。

```powershell
.\animation\Render.ps1 -Clip Welcome -AudioPath .\foley.wav -Force
```

## 配置和隐私

[示例配置](config.example.json) 默认使用 Windows 桌面应用标识。若安装渠道或目标程序不同，运行 `settings.cmd` 选择可执行文件或 CLI。终端模式使用 `codex-console.exe` 启动独立终端。只使用自己信任的启动命令和配置文件。

| 字段 | 说明 |
| --- | --- |
| `media` | 相对配置文件的路径、绝对视频路径或工坊项目的 `project.json` |
| `matchWindow` | 开启后优先匹配目标窗口。关闭后由 `fullscreen` 控制全屏或居中 |
| `untilReady` | 开启后按窗口就绪状态结束。关闭后按 `durationSeconds` 播放，设为 0 即完整播放 |
| `fadeMs`、`allowSkip` | 淡出毫秒数和快捷跳过。跟随加载时淡出最长 180 毫秒 |
| `mute`、`volume` | 静音开关与 0–100 音量 |
| `target` | 启动模式、命令、参数、工作目录和可选的目标进程名 |

管理器在首次运行时创建 `library.json`。自动同步可在管理器顶部关闭。手动移除的壁纸会被自动同步跳过，「立即同步」可以找回仍订阅的条目。

实际配置、动画库、窗口位置、封面缓存、本地视频、日志和编译产物均已加入 [Git 忽略规则](.gitignore)。

## 测试

```powershell
.\tests\unit.ps1
.\manager\tests\test.ps1
.\tests\playback.ps1
.\tests\window-follow.ps1
```

基础测试可单独运行。其余测试需要已生成的 `media\intro.mp4` 和相应的播放或封面依赖。管理器测试在临时库内模拟拖入、切换和工坊下载。后两项测试需要交互式 Windows 桌面，会短暂显示测试窗口。

## 开源协议

Codex Splash 的原创代码采用 [MIT 许可证](LICENSE)。© 2026 pgandjared。

免安装版中的 libmpv、FFmpeg 和 FFprobe 等第三方组件按各自的许可证分发。详见压缩包内的 `third-party/NOTICE.txt` 和随附的许可文件。仓库中的 [third-party](third-party/) 目录也收录了 mpv 的版权声明和许可文本。
