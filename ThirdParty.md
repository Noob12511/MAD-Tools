# 第三方项目与署名

## UltraPaste!（超级粘贴）

作者 [zzzzzz9125](https://github.com/zzzzzz9125) · [GitHub 仓库](https://github.com/zzzzzz9125/UltraPaste) · [B 站原文](https://www.bilibili.com/opus/1047563160844763155)

REAPER → VEGAS 的跨软件粘贴参考了 UltraPaste! 的源码，包括读取 `REAPERMedia` 剪贴板数据、解析 REAPER 物件和在 VEGAS 生成事件的处理方式。对应实现位于 `VEGAS/Source/OtmHelperTimeline/ReaperCopy.cs` 和 `ReaperPaste.cs`。本项目还提供连续铺满、视频模板和 MSST 原片关联等选项。安装包未包含 UltraPaste! 插件本体。

开发时查阅的两个版本采用不同的许可，以下链接指向各自的文件。

| 参考版本 | 上游许可 |
| --- | --- |
| [1.03 beta · 2530745](https://github.com/zzzzzz9125/UltraPaste/tree/253074548b227d014ecaaeedf3b689bc053741af) | [GNU GPL v3](https://github.com/zzzzzz9125/UltraPaste/blob/253074548b227d014ecaaeedf3b689bc053741af/LICENSE) |
| [main · 76c9fb7](https://github.com/zzzzzz9125/UltraPaste/tree/76c9fb736ae530c62eea8ecb8fc6331d09b5a22a) | [GNU LGPL v3](https://github.com/zzzzzz9125/UltraPaste/blob/76c9fb736ae530c62eea8ecb8fc6331d09b5a22a/LICENSE) |

## MIDI 转换脚本

脚本作者 **ePi**（[`ePi5131](https://scrapbox.io/ePi5131/midi2item)），由 [まいまい（YTPMV.info）](https://ytpmv.info/ReaScript-midi2item/) 介绍并再发布。

三份脚本位于 `REAPER/Scripts/MAD/MIDI/`。各自的文件头保留了版权声明、MIT 许可全文和免责声明。

| 文件 | 原始声明 | 改动 |
| --- | --- | --- |
| midi2item.lua | Copyright (C) 2021 ePi | 修复关闭循环后重复生成、修剪边界、相邻音符误判为重叠及选区处理问题。 |
| item2midi.lua | Copyright (C) 2022 ePi | 原样收录。 |
| midi2item(drum).lua | Copyright (C) 2020 ePi | 原样收录。 |

## NAudio

MIDI 时间轴附带 Mark Heath 的 [NAudio.Core 2.4.0](https://www.nuget.org/packages/NAudio.Core/2.4.0) 和 [NAudio.Midi 2.4.0](https://www.nuget.org/packages/NAudio.Midi/2.4.0)，取自 NuGet 的 lib/netstandard2.0，未修改。© Mark Heath 2026。[MIT 许可](VEGAS/NAudio/LICENSE.txt)。

## FFmpeg

按需下载来自 [Gyan 的 FFmpeg 9.1 Windows Essentials 构建](https://github.com/GyanD/codexffmpeg/releases/tag/9.1)。安装包内不含 FFmpeg。项目和许可信息见 [FFmpeg](https://ffmpeg.org/)。

## 四季动效台与 VEGAS 对接

本项目可选接入 **[Shikieiki78 / Eiki-YTPMV-Maker（四季动效台）](https://github.com/Shikieiki78/Eiki-YTPMV-Maker)** 的 [v1.0.0](https://github.com/Shikieiki78/Eiki-YTPMV-Maker/releases/tag/v1.0.0)，对应 [b95bce7](https://github.com/Shikieiki78/Eiki-YTPMV-Maker/tree/b95bce76f2e0212d0e6dec9211655f3a6633ebc9)。原网页界面、动效计算、曲线预设、素材框、预览与导出由上游提供。版权归 YTPMV Motion Desk contributors，采用 [MIT 许可](docs/season-licenses/Eiki-LICENSE.txt)。

安装包只附带桥接代码和许可说明。安装者同意下载或选择本地官方 ZIP 后，MAD Tools 在运行时为本地网页的 `index.html`、`assets/app.js`、`assets/transport.js` 加入 VEGAS 连接、载入动效、保存和回传操作。桥接层负责从源文件读取所选片段、传入 MIDI 起音、转换画幅、建立逐音事件并写入原生 OFX 参数。这部分由本项目维护，问题请向 MAD Tools 反馈。使用此功能无需安装 AE。

- 网页对接脚本见 `Installer/season-link.js`，运行 `Installer/embed-season.py` 可重新生成 `VEGAS/Source/OtmHelperTimeline/Glue.cs`。同目录的 `DeskArchive.cs` 校验官方 ZIP，`DeskPackage.cs` 在内存中接入网页，宿主端见 `DeskHost.cs`、`SeasonLink.cs`、`NativeFx.cs`。
- 网页随附 [Paper.js](https://github.com/paperjs/paper.js)，由 Jürg Lehni 和 Jonathan Puckey 等开发，见 [MIT 许可](docs/season-licenses/paper/LICENSE.txt)。
- 网页随附 Vanilagy 的 [Mediabunny 1.61.3](https://github.com/Vanilagy/mediabunny)，浏览器分发脚本未修改。见 [MPL 2.0](docs/season-licenses/mediabunny/LICENSE)、[上游说明](docs/season-licenses/mediabunny/NOTICE.md) 和 [对应源码包](https://registry.npmjs.org/mediabunny/-/mediabunny-1.61.3.tgz)。

## Otomad Helper

MIDI 对轨流程和 VEGAS 贝兹蒙板曲线的写入格式参考了 [Otomad Helper](https://github.com/otomad/OtomadHelper)。原脚本署名 Chaosinism，新版由兰音重写。本安装包不分发原版 Otomad Helper.cs，使用四季动效台也无需另装它。

