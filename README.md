# Codex Splash for Windows

为 Windows 11 上的 Codex 桌面版和 CLI 添加可跳过的视频片头。启动器与目标程序并行运行，管理器负责选片、预览和同步 Wallpaper Engine 视频壁纸。保留原有快捷方式，不需要修改 Codex 安装目录。

## 主要功能

- **跟随窗口**　按目标窗口的可见边框调整片头大小和位置，也可全屏或居中播放。
- **跟随加载**　目标窗口可见、位置稳定并持续响应约 320 毫秒后淡出。视频较短时循环播放，最长等候 30 秒。也可选择完整播放、前 4 秒或自定义时长。
- **本地播放**　通过 libmpv 使用 D3D11 和硬件解码，支持 MP4、WebM、MKV、MOV 等格式。可以按 Esc 或点击画面跳过。
- **动画库**　拖入视频或批量选择文件，点击卡片切换。移除只更新动画库，保留源视频。
- **壁纸同步**　识别多个 Steam 库，启动时扫描，运行时监听文件变化。只导入下载完成的视频项目，按工坊 ID 和视频路径去重。场景和网页项目会跳过。

加载判断依据本地窗口状态，不能判断云端对话是否已加载。Codex 已打开时，启动过程可能只够显示标志涟漪。要看完手写动画，请点击卡片上的「预览」。

## 从源码运行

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

| 入口 | 用途 |
| --- | --- |
| `CodexSplashManager.exe` | 画面、时长、音效、动画库与自动同步 |
| `codex-launch.exe` | 使用当前设置启动目标程序 |
| `preview.cmd` | 预览当前片头 |
| `settings.cmd` | 自定义时长、淡出、启动命令与其他高级选项 |

可选的桌面快捷方式分别由 `.\New-Shortcut.ps1` 和 `.\manager\New-ManagerShortcut.ps1` 创建。请先把项目放在长期可写的位置。这两个脚本均保留已有的同名快捷方式。

## 生成示例动画

仓库提供绘制源码，默认生成静音影片，不含个人视频或录屏。生成脚本不会覆盖现有影片，除非显式指定 `-Force`。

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

第一次打开管理器会在本地创建 `library.json`。自动同步默认开启，可在管理器中关闭。自动同步只增加卡片，不会更换当前片头。手动移除的壁纸会被自动同步跳过，「立即同步」可以找回仍订阅的条目。

实际配置、动画库、窗口位置、封面、视频、日志和编译产物均已加入 [Git 忽略规则](.gitignore)。第三方 mpv 的版权与许可文本见 [third-party](third-party/)。

## 测试

```powershell
.\tests\unit.ps1
.\manager\tests\test.ps1
.\tests\playback.ps1
.\tests\window-follow.ps1
```

基础测试可单独运行。其余测试需要已生成的 `media\intro.mp4` 和相应的播放或封面依赖。管理器测试在临时库内模拟拖入、切换和工坊下载。后两项测试需要交互式 Windows 桌面，会短暂显示测试窗口。
