# 逸剑风云决 · 国语配音

**[下载软件 v0.1.9（14.5 MB）](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.9/WS-Software-0.1.9.zip)**　·　[下载语音库](#下载语音库)　·　[更新说明](https://github.com/Diconiconi/WanderingSword-Voice/releases/tag/v0.1.9)　·　[反馈问题](https://github.com/Diconiconi/WanderingSword-Voice/issues)

一款免费的非官方 AI 国语配音 MOD。配音风格参考九十年代香港武侠剧，收录 **44,186 个配音位置**。对白字幕出现时，MOD 会在本地匹配并播放录音。支持已有存档，无需联网推理或安装模型。

适用于 Windows x64。此前游戏内测试使用 Steam 1.24.32。本次 v0.1.9 做了离线和模拟安装测试，尚未在真实游戏中完整复测。

## 我该下载什么

| 你的情况 | 需要下载 | 退出游戏和配音设置后 |
| --- | --- | --- |
| 已安装 0.1.7 正式版、0.1.7 独立兼容版或 0.1.8 | **只下新版软件** | 解压，打开新版「逸剑配音管理器.exe」，点「更新软件」 |
| 首次安装 | 软件和一份语音库 | 解压软件，打开管理器，选择语音库 ZIP，点「安装配音」 |
| 以后只更新录音 | 与当前音质相同的新版语音库或对应补丁 | 用现有管理器点「更新语音」，选下载的 ZIP |

软件与语音库独立编号。**软件 0.1.9 搭配语音库 0.1.7 就是本次版本。** 已装好语音的玩家不用卸载，也不用重复下载语音。更新软件按钮只在新版管理器检测到可升级的旧安装时出现。

| 检测到旧版 | 更新完成 |
| --- | --- |
| ![更新软件](docs/upgrade.png) | ![配音管理器](docs/manage.png) |

## 下载语音库

**[作者的百度网盘](https://pan.baidu.com/s/1n2Fd7H2AkF0LanY8MSL_rQ?pwd=shw1)**　提取码 `shw1`。标准版约 2.90 GB，无损版约 15.74 GB，两者对白内容相同。拿到单个语音库 ZIP 后可直接交给管理器，不用解压。手上已有原始 0.1.7 完整 ZIP 的玩家也可以直接选它。

### GitHub 备用下载 · 标准版

从这里下载语音时，请把以下三个文件放在同一目录，保留原文件名。

| 下载 | 用途 |
| --- | --- |
| [第一卷](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.9/WS-Voice-Standard-0.1.7.zip.001) | `WS-Voice-Standard-0.1.7.zip.001` |
| [第二卷](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.9/WS-Voice-Standard-0.1.7.zip.002) | `WS-Voice-Standard-0.1.7.zip.002` |
| [合并工具](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.9/WS-Voice-Standard-0.1.7-join.zip) | 只解压这个小工具，双击其中的 `Join.cmd` |

看到「校验通过」后，在管理器里选择合并得到的 `WS-Voice-Standard-0.1.7.zip`。请保留这个 ZIP 的压缩状态。GitHub 的「Source code」和「Code → Download ZIP」仅供开发使用。

## 安装和使用

1. 退出游戏和配音设置。解压软件，打开 **逸剑配音管理器.exe**。
2. 核对自动检测出的游戏目录。未识别时点击「选择目录」，选中 Steam 库里的 `steamapps\common\Wandering Sword`。
3. 首次安装请点击「选择 ZIP」选择语音库，或将 ZIP 拖入窗口，再点「安装配音」。已安装的玩家按上表操作。
4. 完成后照常启动游戏。对白由玩家手动切句。**如需听完整句，请关闭游戏自带的自动播放。** MOD 已移除连播，游戏自己的切句时间可能早于录音结束。

打开管理器的「配音设置」可以调整音量、倍速、宇文逸配音和界面主题。对白音量独立于游戏音乐。

| 游戏窗口内的快捷键 | 功能 |
| --- | --- |
| Ctrl + Shift + F8 | 关闭或开启宇文逸配音，其他角色照常播放 |
| Ctrl + Shift + F9 | 降低对白音量 |
| Ctrl + Shift + F10 | 提高对白音量 |

| 松壑 | 月渡 | 燕影 |
| :---: | :---: | :---: |
| ![松壑](docs/A.png) | ![月渡](docs/B.png) | ![燕影](docs/D.png) |

## 常见问题

**安装时提示已有 UE4SS，该怎么办？**<br>
请先确认是否装了其他 MOD。若愿意暂时停用依赖原框架的 MOD，可用[配音冲突助手](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.7/WS-Voice-ConflictHelper-1.0.0.zip)核对路径，备份并停用原框架，再用新版管理器安装。保留备份，卸载配音后可通过助手恢复。请勿手动覆盖其他 MOD 的文件。

**提示旧组件校验失败，或版本不匹配？**<br>
先核对游戏目录。如果使用过临时测试补丁，请用原工具还原。更早的旧版请先用对应版本的卸载工具移除，再重新安装。未验证的游戏构建可能有兼容性问题。

**只有宇文逸没声音？**<br>
先去「配音设置」检查宇文逸配音开关。重新开启后从下一句开始生效。少量特殊对白及纯发声仍可能没有配音。

**如何卸载或更换音质？**<br>
退出游戏和配音设置，打开管理器点「卸载配音」。个人设置保留。更换音质时，卸载后再选择另一套语音库安装。

## 反馈

我利用工作之余做了整体审核，还没能在游戏中逐句听完。遇到漏音、串句、读音或操作异常，欢迎在 [Issues](https://github.com/Diconiconi/WanderingSword-Voice/issues) 写下任务或地点、角色、字幕、操作步骤，以及软件和语音库版本。请勿上传存档或含有个人信息的日志。感谢各位少侠帮忙试听与反馈！

<details>
<summary>配音制作与开发</summary>

日常对白主要由 Fish Audio Drama 3 制作，部分重要剧情使用 Seed Audio。标准版主要使用 Opus，保留部分共享场景和独立 WAV。无损版使用 WAV。

[构建与离线测试](docs/BUILD.md) · [分卷工具](tools/README.md) · [第三方说明](docs/NOTICE.md)

原创代码采用 [MIT 许可证](LICENSE)。游戏、角色、商标、配音成品和第三方组件各自保留原有权利。本项目与游戏官方无隶属关系。

</details>
