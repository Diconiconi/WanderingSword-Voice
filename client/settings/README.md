# 配音设置

常规版和兼容版都可调节对白音量、播放倍速和宇文逸配音，支持松壑、月渡、燕影三套主题。两版分别保存个人偏好。

## 构建

在 Windows x64 上使用 PowerShell 7 和 .NET Framework 4.8。从仓库根目录运行以下命令。

```powershell
./client/player/build.ps1
./client/settings/build.ps1
```

输出为 `normal/Settings.exe` 和 `manual/Settings.exe`。每份程序记录同模式下标准版和无损版播放器的 SHA-256。重新构建播放器后，请一并构建设置和安装器。

安装后从安装器打开设置。设置程序会核对同一目录的安装记录。游戏运行且播放器未启动时，设置程序会在校验本次安装对应的播放器后尝试启动它。

## 界面测试

预览使用模拟输入，无需安装游戏、准备语音包或构建播放器。截图和模拟配置都保存在本目录的 `preview/` 中。

```powershell
./client/settings/build.ps1 -Preview
./client/settings/build.ps1 -Preview -PrivateFonts
```

第二条命令使用内置字体测试回退显示。两款内置字体为 Noto SC 子集，已改名为 YJ Voice Sans 和 YJ Voice Serif。授权条款见 [Sans 许可证](fonts/Sans-OFL.txt) 与 [Serif 许可证](fonts/Serif-OFL.txt)。
