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

脚本作者 **ePi**（[@ePi5131](https://scrapbox.io/ePi5131/midi2item)），由 [まいまい（YTPMV.info）](https://ytpmv.info/ReaScript-midi2item/) 介绍并再发布。

三份脚本位于 `REAPER/Scripts/MAD/MIDI/`。各自的文件头保留了版权声明、MIT 许可全文和免责声明。

| 文件 | 原始声明 | 改动 |
| --- | --- | --- |
| midi2item.lua | Copyright (C) 2021 ePi | 修复关闭循环后重复生成、修剪边界、相邻音符误判为重叠及选区处理问题。 |
| item2midi.lua | Copyright (C) 2022 ePi | 原样收录。 |
| midi2item(drum).lua | Copyright (C) 2020 ePi | 原样收录。 |
