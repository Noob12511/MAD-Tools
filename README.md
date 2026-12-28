# MAD Tools

做音MAD时用的一组REAPER脚本和VEGAS Pro扩展。可以辅助REAPER里的音频切分与对应的原片画面在VEGAS时间线轴里的对轨

## VEGAS × [四季动效台](https://github.com/Shikieiki78/Eiki-YTPMV-Maker)

安装时可选 Shikieiki78 的四季动效台 v1.0.0（约 680 KiB）。打开时从原素材读取选段，无需调用 VEGAS 渲染。原事件 FX 和平移裁剪在回传时保留。默认生成可编辑的原视频事件。

接入后选 MIDI 参考块，按 Ctrl + Alt + Shift + M，再点视频事件。网页按 Ctrl + S，回到 VEGAS 逐音成块。见[操作说明](docs/season.md)。

## 下载与安装

在 [Releases](https://github.com/Noob12511/MAD-Tools/releases) 的 **Assets** 中下载 Windows x64 版 `v0.2.0-beta.9`。EXE 和 ZIP 选一个即可。

- **EXE**　保存工程，退出要安装的软件，运行安装器。可以只装 REAPER 或 VEGAS。
- **ZIP**　包含同一个安装器和可单独复制的插件。手动安装、快捷键和依赖见[使用说明](docs/guide.md)。

REAPER 7.40 已检查动作注册，VEGAS Pro 22 Build 250 已检查编译。针对 VEGAS 19 Build 341 报告的四项编译失败已调整调用方式，尚待该版本实机确认。

## 从 REAPER 到 VEGAS

1. 在 REAPER 里选中几个来自视频的音频块，按 `Ctrl+C`。
2. 在 VEGAS 打开「工具 → 扩展 → 音 MAD · 粘贴 REAPER 物件」，选择「原工程 · 音视频分轨」。要保留间隙就取消「连续铺满」，要和音频工程对齐就勾选「原工程位置」。
3. 点「粘贴」，也可以只点「保存设置」。下次复制后直接按 `Ctrl+Alt+Shift+V`。

也可以把 MIDI 拖进 VEGAS，选一个视频事件作模板，按 `Ctrl+Alt+M` 对轨。批量选中生成的事件后，用 `Ctrl+Alt+I` 隔选，再用 `Ctrl+Alt+H` 翻转。

| 软件 | 其他功能 |
| --- | --- |
| REAPER | MIDI与物件互转、鼓谱分轨、测 BPM、淡化复制、RapGrid、MSST快捷分离 |
| VEGAS Pro | 批量修边与效果联动、替换素材、快速嵌套、贝塞尔运动轨迹、Quick Roto |

### 快捷键

REAPER 打开「动作 → 显示动作列表」，选中脚本后点「添加」。VEGAS Pro 打开「选项 → 自定义键盘」，搜索扩展命令并分配按键。VEGAS 扩展的内置组合键仍会生效。[查看命令名和改键步骤](docs/guide.md#自定义快捷键)

### 第一次使用

点击「下一步」查看本机已找到的组件。四季动效台和 FFmpeg 分别勾选，默认不下载。选择「跳过并安装」可离线安装，快速对轨、打开文件和快速铺满仍可用。需要补装时重新运行安装器。MIDI 时间轴已附带 NAudio。

快速 MSST 需要本机可运行的 MSST WebUI、配套 Python 和模型，Quick Roto 需要 After Effects。安装时可以指定位置，也可以等用到时再选。

使用到 FFmpeg 时可选择现有文件、按需下载或暂不配置。下载完成后重新执行刚才的操作。[查看依赖和手动安装方法](docs/guide.md#按需配置)

## 致谢

- [Shikieiki78 / 四季动效台](https://github.com/Shikieiki78/Eiki-YTPMV-Maker) 提供网页编辑器与动效引擎。MAD Tools 负责 VEGAS 预览、对轨和原生 FX 回传。
- MIDI 对轨和贝兹蒙板写入参考了 Chaosinism、兰音的 [Otomad Helper](https://github.com/otomad/OtomadHelper)。

- REAPER → VEGAS 的跨软件粘贴参考了 **zzzzzz9125** 的 [UltraPaste!（超级粘贴）](https://github.com/zzzzzz9125/UltraPaste) 源码。
- **ePi** 编写了 midi2item、item2midi 和 midi2item(drum)，由 **まいまい** [介绍并再发布](https://ytpmv.info/ReaScript-midi2item/)。这里收录了 midi2item 的修复版。

[参考版本、改动和许可](ThirdParty.md)
