# 第三方组件和数据范围

- [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) 提供游戏端 Lua 桥接运行环境。安装包包含组件和原始 [许可文件](licenses/UE4SS.txt)。
- 标准版通过 [libopus 1.6.1](https://github.com/xiph/opus/tree/v1.6.1) 播放 Opus。安装包附 [版权和许可](licenses/Opus.txt)。Windows x64 动态库来自 [PyAV 19.1.0](https://pypi.org/project/av/19.1.0/#files) 的 CPython 3.12 ABI3 Windows AMD64 包。只使用其中的 libopus 动态库，将文件名改为 `opus.dll`，未更改二进制内容。SHA-256 为 `c2bd8d81f45bd5e3c5a21a9271c4ffdb70e22ff08e2d9bc5028b98575392f871`。
- 界面使用 Noto Sans SC 和 Noto Serif SC 的字形子集，分别见 [Sans 字体许可](../client/settings/fonts/Sans-OFL.txt) 和 [Serif 字体许可](../client/settings/fonts/Serif-OFL.txt)。字体子集更名后嵌入界面程序。
- 配音使用 Fish Audio Drama 3 和 Seed Audio。仓库的 MIT 许可适用于原创程序代码，未涵盖模型权重、角色声线、语音音频、游戏对白、游戏资产及第三方商标。
