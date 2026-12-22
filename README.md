# 逸剑风云决 · 国语配音

**[下载标准版 0.1.6](https://github.com/Diconiconi/WanderingSword-Voice/releases/latest)**　·　**[安装说明](#安装)**　·　**[反馈问题](https://github.com/Diconiconi/WanderingSword-Voice/issues)**

这是为《逸剑风云决》制作的非官方 AI 国语配音模组，想还原九十年代港剧里武侠对白的味道。支持语音连播、手动切句、独立音量、播放倍速和三套界面主题。

本版已为 **43,951 个对白位置** 配音。日常对白使用 Fish Audio Drama 3，重要过场使用 Seed Audio。部分剧情和非对白提示仍然无声。

| 松壑 | 月渡 | 燕影 |
| :---: | :---: | :---: |
| ![松壑主题](docs/A.png) | ![月渡主题](docs/B.png) | ![燕影主题](docs/D.png) |

## 下载

适配 Windows 64 位、Steam 版 1.24.32。请先安装游戏。语音在本地播放，已内置解码器，无需下载模型。

**请把下面三个文件下载到同一文件夹，保留原文件名。** 两个分卷合计约 2.85 GB，安装后约占 3.14 GB。合并和解压还需要临时空间。

| 必下文件 | 用途 |
| --- | --- |
| [① 标准版第一卷](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.6/WS-0.1.6-Standard.zip.001) | `WS-0.1.6-Standard.zip.001` |
| [② 标准版第二卷](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.6/WS-0.1.6-Standard.zip.002) | `WS-0.1.6-Standard.zip.002` |
| [③ 合并工具](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.6/WS-0.1.6-Standard-join.zip) | `WS-0.1.6-Standard-join.zip` |

GitHub 的 **Code → Download ZIP** 和 **Source code** 只含源码。玩家只需上表中的三个文件。

## 安装

1. 只解压 **合并工具**，双击解压出的 `Join.cmd`。等待分卷校验和合并完成。
2. 完整解压新生成的 `WS-0.1.6-Standard.zip`。保留程序和“资源”文件夹的相对位置。
3. 退出游戏和配音设置，运行 **安装配音.exe**，确认自动检测到的 Steam 游戏目录，点击“安装配音”。
4. 安装完成后，从 Steam 正常启动游戏。已有存档可以继续使用。

合并失败请参阅[分卷说明](tools/README.md)。如果已装其他版本，先记下偏好，再使用原版本的卸载程序移除配音。已有其他 UE4SS 模组的玩家请先确认兼容性，遇到冲突提示时不要手动覆盖文件。

卸载时先退出游戏与设置面板，再运行本版的 **卸载配音.exe**。

## 游戏内使用

| 操作 | 功能 |
| --- | --- |
| 配音设置.exe | 调整对白音量、播放倍速、自动播放和主题 |
| Ctrl + Shift + F9 / F10 | 游戏前台降低或提高对白音量，每次 5% |
| Ctrl + F7 | 检测连播状态，不推进剧情 |
| Ctrl + F8 | 开关配音连播 |

使用配音连播前，请先关闭游戏自带的自动播放。连播会等待当前语音播完，遇到选项、战斗、菜单、切窗、缺音或无法确认的剧情分支会暂停。段末或暂停时请手动继续。游戏音乐不变。

## 反馈

我利用工作之余制作了这个模组，做了整体审核，还没能在游戏里逐句听完。遇到无声、串句、情绪不自然或连播异常，欢迎在 [Issues](https://github.com/Diconiconi/WanderingSword-Voice/issues) 留下任务或地点、角色、屏幕字幕和当时的操作。请勿上传存档、未经处理的日志或个人信息。

感谢每一位帮忙试听、校对、反馈的玩家。祝大家江湖之行愉快！

<details>
<summary>开发、构建与许可</summary>

仓库提供游戏端代码、设置界面、安装器和离线测试。配音包通过 Releases 提供。仓库不包含游戏本体、完整台本、参考音频或模型权重。

在具备 .NET Framework 4.x 的 64 位 Windows 上，从项目根目录使用 PowerShell。默认构建可独立运行的界面演示，不启动游戏。

```powershell
.\build.ps1
.\build.ps1 -CompileOnly
.\tests\run.ps1 -SkipUI
```

Python 环境已安装 `lupa` 时，可运行 `python -B .\tests\test_lua.py` 做离线连播测试。维护者构建完整客户端还需要与发行版一致的清单和资源目录，详见 [build.ps1](build.ps1)。

原创代码按 [MIT 许可证](LICENSE) 开源。游戏、角色、商标、语音成品和第三方组件各自保留原有权利。详见 [第三方说明](docs/NOTICE.md)。本项目与游戏官方无隶属关系。

</details>
