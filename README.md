# MAD Tools

做音MAD时用的一组REAPER脚本和VEGAS Pro扩展。可以辅助REAPER里的音频切分与对应的原片画面在VEGAS时间线轴里的对轨

## 下载与安装

在 **Releases → Assets** 下载 Windows x64 版。当前版本为 `v0.2.0-beta.1`

- **EXE**　保存工程，退出要安装的软件，运行安装器。可以只装 REAPER 或 VEGAS。
- **ZIP**　包含同一个安装器和可单独复制的插件。手动安装、快捷键和依赖见[使用说明](docs/guide.md)。

REAPER 7.40 已检查动作注册，VEGAS Pro 22 Build 250 已检查编译。其他版本尚未逐一测试。

## 从 REAPER 到 VEGAS

1. 在 REAPER 里选中几个来自视频的音频块，按 `Ctrl+C`。
2. 第一次用时，在 VEGAS 按 `Ctrl+Alt+M` 打开面板，选择「原工程 · 音视频分轨」。要保留间隙就取消「连续铺满」，要和音频工程对齐就勾选「原工程位置」。
3. 点「粘贴 REAPER 物件」。成功后会记住选项，下次复制完直接按 `Ctrl+Alt+Shift+V`。

也可以把 MIDI 拖进 VEGAS，选一个视频事件作模板，按 `Ctrl+Alt+M` 对轨。批量选中生成的事件后，用 `Ctrl+Alt+I` 隔选，再用 `Ctrl+Alt+H` 翻转。

| 软件 | 其他功能 |
| --- | --- |
| REAPER | MIDI与物件互转、鼓谱分轨、测 BPM、淡化复制、RapGrid、MSST快捷分离 |
| VEGAS Pro | 批量修边与效果联动、替换素材、快速嵌套、贝塞尔运动轨迹、Quick Roto |

MIDI 时间轴需要NAudio。MSST和Quick Roto分别使用本机的 MSST 环境和After Effects。详见[依赖与设置](docs/guide.md)。

## 快捷键更改

REAPER 打开「动作 → 显示动作列表」，选中脚本后点「添加」。VEGAS Pro 打开「选项 → 自定义键盘」，搜索扩展命令并分配按键

## 致谢

- REAPER → VEGAS 的跨软件粘贴参考了 **zzzzzz9125** 的 [UltraPaste!（超级粘贴）](https://github.com/zzzzzz9125/UltraPaste) 源码。
- **ePi** 编写了 midi2item、item2midi 和 midi2item(drum)，由 **まいまい** [介绍并再发布](https://ytpmv.info/ReaScript-midi2item/)。这里收录了 midi2item 的修复版。

[参考版本、改动和许可](ThirdParty.md)
