# 逸剑风云决 · 国语配音

[**下载标准版**](#下载)　·　[安装](#安装)　·　[游戏内使用](#游戏内使用)　·　[常见问题](#常见问题)　·　[反馈问题](https://github.com/Diconiconi/WanderingSword-Voice/issues)

为《逸剑风云决》加入九十年代港剧武侠风格的 AI 国语对白。安装一次，以后从 Steam 启动游戏，遇到已配音的对白就会自动出声。支持旧存档、语音连播和手动切句。

**标准版 0.1.7**　｜　Windows 64 位　｜　Steam 版 1.24.32　｜　44,186 个对白位置

本次补入 14 组剧情的 235 条录音，覆盖 277 处对白和发声，包括《山洞大战》《少林诡夜》《决战长生殿》和《塞外风光》。

## 下载

如果你拿到的是网盘分享的单个 0.1.7 标准版 ZIP，直接完整解压，从下方安装步骤 3 开始。

从 GitHub 下载时，下表中的 **三个文件都要下载**，放在同一文件夹，保留原文件名。下载量约 2.93 GB，安装后约占 3.25 GB，合并和解压还需临时空间。

| 点击下载 | 大小 | 文件名 |
| --- | ---: | --- |
| [第一卷](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.7/WS-0.1.7-Standard.zip.001) | 1.52 GB | `WS-0.1.7-Standard.zip.001` |
| [第二卷](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.7/WS-0.1.7-Standard.zip.002) | 1.41 GB | `WS-0.1.7-Standard.zip.002` |
| [合并工具](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.7/WS-0.1.7-Standard-join.zip) | 4 KB | `WS-0.1.7-Standard-join.zip` |

也可以从 [Releases](https://github.com/Diconiconi/WanderingSword-Voice/releases/latest) 下载。GitHub 的 **Code → Download ZIP** 和 **Source code** 只含开发代码。

## 安装

1. **合并**　只解压 `-join.zip` 结尾的合并工具，双击其中的 `Join.cmd`，等待提示“校验通过”。
2. **解压**　完整解压新生成的 `WS-0.1.7-Standard.zip`。请让“资源”文件夹和三个程序留在同一目录。
3. **安装**　退出游戏和配音设置，双击 **安装配音.exe**，确认自动识别的游戏目录，点击“一键安装”。
4. **启动**　安装完成后点击“启动游戏”，或从 Steam 启动。进入有配音的剧情即可试听，无需单独运行播放器。

已经装过其他版本？请先用原版本的卸载程序移除旧配音，再安装标准版。

### 安装时提示「已有其他配音桥或 UE4SS」

**[下载配音冲突助手 1.0.0（可选）](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.7/WS-Voice-ConflictHelper-1.0.0.zip)**　正常安装的玩家可以跳过。已有 0.1.7 配音包的玩家无需重新下载。

1. 退出游戏、安装器和配音设置，解压并运行 **配音冲突助手.exe**，确认游戏目录。
2. 核对助手列出的 `dwmapi.dll` 或 `ue4ss`。如果愿意暂时停用依赖原框架的 MOD，点 **备份并停用原框架**。完成后运行原配音包里的 **安装配音.exe**。
3. 请保留 `Wandering_Sword\Binaries\Win64\YJVoice-Backup`。要用回原有 MOD，请先卸载配音，再打开助手点 **恢复原框架**。

助手不会合并两套框架。手动改名的备份仍需自行恢复。遇到旧配音残留、同名文件或备份校验失败，请勿强行覆盖。详见[助手使用说明](tools/ConflictHelper.txt)。

## 游戏内使用

打开 **配音设置.exe**，可以调节对白音量、播放倍速和自动播放。点击右上角的主题名称，可在三种界面之间切换。调整对白音量不会改变游戏音乐。

| 松壑 | 月渡 | 燕影 |
| :---: | :---: | :---: |
| ![松壑主题](docs/A.png) | ![月渡主题](docs/B.png) | ![燕影主题](docs/D.png) |

**第一次用连播**　先关闭游戏自带的自动播放。在剧情对白中按 <kbd>Ctrl</kbd> + <kbd>F8</kbd>，手动切到下一句。之后，在支持连播的段落里，角色说完才会推进。你也可以随时手动切句。

| 游戏窗口内的快捷键 | 功能 |
| --- | --- |
| Ctrl + F8 | 开关语音连播 |
| Ctrl + Shift + F9 | 对白音量降低 5% |
| Ctrl + Shift + F10 | 对白音量提高 5% |
| Ctrl + F7 | 检测连播状态，不推进剧情 |

## 常见问题

**合并工具提示缺卷，怎么办？**<br>
检查两卷是否下载完整，文件名末尾有无多出的 `(1)`。把合并工具解压到分卷所在目录或其下一级文件夹。校验失败时可只重下出错的那卷。详见[分卷说明](tools/README.md)。

**没有识别到游戏目录，怎么办？**<br>
点击安装器中的文件夹图标，手动选择 Steam 库里的 `steamapps\common\Wandering Sword`。遇到版本不匹配或其他模组冲突的提示时，请勿手动覆盖游戏文件。

**有的台词没声音，或说完就停了？**<br>
目前还有少量未配音的对白和纯发声，部分提示按原游戏处理。连播遇到段末、选项、战斗、菜单、切窗、缺音或剧情分支会暂停，需要手动继续。它不会替你选择答案。

## 卸载

退出游戏和配音设置，等待播放器退出，运行本版的 **卸载配音.exe**。请保留解压后的安装目录，方便之后调整设置或卸载。

## 反馈

我利用工作之余制作了这个模组，做了整体审核，还没能在游戏里逐句听完。遇到漏音、串句、情绪不自然或连播异常，欢迎在 [Issues](https://github.com/Diconiconi/WanderingSword-Voice/issues) 留下**任务或地点、角色、屏幕字幕和当时的操作**。请勿上传存档、未经处理的日志或个人信息。

感谢每一位帮忙试听、校对和反馈的玩家。祝大家江湖之行愉快！

<details>
<summary>配音制作与音频规格</summary>

日常对白使用 Fish Audio Drama 3，重要过场使用 Seed Audio。标准版中原有的独立单句以 Opus 编码，L1、L2、L3 的目标码率分别为 96、80 和 64 kbps。Seed 整场、切片共用录音和本次补入的 235 条 Drama 3 录音均保留原始 WAV。语音在本地播放，已内置解码器，玩家无需安装 Python 或下载模型。

</details>

<details>
<summary>开发、构建与许可</summary>

仓库提供游戏端代码、设置界面、安装器和离线测试。配音包通过 Releases 提供。仓库不包含游戏本体、完整台本、参考音频或模型权重。

在具备 .NET Framework 4.x 的 64 位 Windows 上，从项目根目录使用 PowerShell。默认构建可独立运行的界面演示，不启动游戏。

```powershell
.\build.ps1
.\build.ps1 -CompileOnly
.\tests\run.ps1 -SkipUI
.\tools\Build-ConflictHelper.ps1
.\tests\test_conflicts.ps1
```

Python 环境已安装 `lupa` 时，可运行 `python -B .\tests\test_lua.py` 做离线连播测试。维护者构建完整客户端还需要与发行版一致的清单和资源目录，详见 [build.ps1](build.ps1)。

原创代码按 [MIT 许可证](LICENSE) 开源。游戏、角色、商标、语音成品和第三方组件各自保留原有权利。详见 [第三方说明](docs/NOTICE.md)。本项目与游戏官方无隶属关系。

</details>
