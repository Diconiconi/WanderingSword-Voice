# Windows 语音库分卷

## 玩家

1. 从同一条 Release 下载全部 `.zip.001`、`.zip.002` 等分卷，以及同名的 `-join.zip`。放到同一个可写文件夹，保留原文件名。合并时还需预留一份完整 ZIP 的空间。
2. 只解压 `-join.zip`。双击解压后的 `Join.cmd`。工具可放在分卷旁，也可以放在同目录下的一级子文件夹。
3. 等看到「校验通过」，打开「逸剑配音管理器.exe」，选择分卷旁新生成的 ZIP，无需解压语音库。提示缺卷或损坏时，只需补下对应分卷。已有同名 ZIP 时请先移走。

合并工具支持 Windows PowerShell 5.1，离线运行，逐卷及整体核对 SHA-256。请先核对下载来源和发布页列出的工具包校验值。若系统限制运行脚本，可用支持原始分卷的归档工具从 `.zip.001` 开始合并并核对完整 ZIP 的 SHA-256。单个文件超过 4 GiB 时请选择 NTFS 或 exFAT 磁盘。

## 发布者

在本目录执行以下命令，按实际版本替换名称和路径。

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\VoiceParts.ps1 -Zip .\full.zip -Name WS-Voice-Standard-0.1.7 -OutputDirectory .\release-new
```

输入为已验证的 ZIP，输出目录必须尚不存在。`-Name` 使用字母、数字、点、下划线或短横线，省略扩展名。工具按字节分卷，默认每卷 1,900 MiB，最多 999 卷。分卷全部成功后，将新目录中的分卷与合并工具包一同发布，并在发布说明中附上终端打印的整包与工具包 SHA-256。软件和小型语音补丁 ZIP 可直接发布。

启动器的 `RemoteSigned` 只作用于该次 PowerShell 进程。校验表随工具包提供，能检测文件损坏。发布前请使用独立来源的校验值核对合并结果。

离线自测可运行 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Test-VoiceParts.ps1`。脚本使用合成数据，前两项故意传入非法文件名与已有目录，预期出现拒绝提示。最终应显示 `All checks passed.`。
