# 构建与验证

面向开发者。普通玩家请从[发布页](https://github.com/Diconiconi/WanderingSword-Voice/releases/latest)下载软件。

## 组件与版本

- `client/bridge` 只观察普通文本和富文本的字幕事件。字幕变更或清空时停止上句。它不会操作游戏输入、剧情选项或原生自动播放。
- `client/player` 提供播放器、角色偏好、音量快捷键和变速。标准版含 Opus 解码支持，两种音质均可使用 WAV。常规与兼容配置沿用各自的用户设置目录。
- `client/settings` 包含界面和字形子集。构建时写入配套播放器的摘要。
- `client/setup` 包含管理器、安装记录校验和文件事务。旧版组件清单仅用于验证已有安装。更新软件时不重写录音，更新语音时不替换软件。
- [语音补丁工具](../tools/voice/README.md)只处理语音数据与字幕索引。保持同一套角色与字幕映射，分别制作每种音质的补丁。

## 无需游戏的构建检查

使用 Windows x64、PowerShell 7 和 .NET Framework 4.8，在仓库根目录运行。编译过程不下载依赖，不启动游戏。

```powershell
.\build.ps1 -Test -Preview
```

生成四个播放器、两套设置，检查管理器编译、安装按钮布局、播放状态、Steam 路径和变速。管理器预览图保存在 `out`。设置的测试方法见[配音设置](../client/settings/README.md)。

字幕测试使用 Python 3.12 和 lupa。测试在模拟环境下运行，无需安装 UE4SS 或游戏。

```powershell
python -m pip install lupa
python -B .\client\bridge\test_bridge.py
```

## 本地管理器

下载未修改的 [v0.1.9 软件 ZIP](https://github.com/Diconiconi/WanderingSword-Voice/releases/download/v0.1.9/WS-Software-0.1.9.zip)，并把以下示例路径替换为本地文件路径。管理器打包需要 Python 3.10 或更高版本的标准库。

```powershell
.\build.ps1 -SoftwareZip .\WS-Software-0.1.9.zip -Test
.\out\Verify.exe lib .\WS-Voice-Standard-0.1.7.zip
```

脚本检查软件 ZIP 的 SHA-256，读取 UE4SS、代理库、Opus 解码库、许可和旧版校验记录。它不会运行下载的 EXE。配音桥、配置、播放器、设置与管理器均从本地代码构建。输出为 `out/WS-Software-local.zip`。第二行使用实际语音库核验清单与路由。

.NET Framework 编译器每次重建都会写入新的模块标识。开发构建请在独立环境测试，保留原安装对应的官方管理器。相同版本号下替换已发布的组件会导致校验失败。正式升级请递增软件版本号，保存对应组件清单。语音改动另行递增语音库版本号。

## 辅助工具

```powershell
.\tools\Build-ConflictHelper.ps1
.\tests\test_conflicts.ps1
.\tools\Test-VoiceParts.ps1
```

[分卷工具](../tools/README.md)用于分发大型语音库。源码目录保留旧版冲突助手依赖的 `src/Preferences.cs` 和 `src/SteamLocator.cs`。v0.1.7 的完整旧客户端可在[历史版本](https://github.com/Diconiconi/WanderingSword-Voice/tree/v0.1.7)查看。
