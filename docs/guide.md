# 安装与使用

以下路径以完整 ZIP 解压后的 MAD-Release 目录为准。已用安装器的用户可以直接查看各软件的快捷键表。

## 一键安装

1. 先启动过要安装的宿主，然后保存工程并退出。双击 MAD-Tools-Setup-*.exe。此预览版未签名，请核对下载来源和 SHA256SUMS.txt，或直接使用手动安装。
2. 勾选 REAPER、VEGAS 或两者。便携版请选含 reaper.ini 的资源目录。多版本 VEGAS 请指定含 ScriptPortal.Vegas.dll 的程序目录，扩展写入当前账户的文档目录，其他版本也可能扫描到。
3. 点「一键安装」。默认注册 10 个 REAPER 主区动作，保留已有键位。两个原生扩展随 REAPER 一起安装。VEGAS 22 Build 250 直接安装 6 个模块，其他版本尝试本机构建。请看结果中跳过的项目。已装旧版如果路径不同，请先把旧版移到扫描目录之外。
4. 重启后，在 REAPER 动作列表运行 MAD - Check.lua，再自行绑定快捷键。VEGAS 请看「工具 → 扩展」。MSST、模型、NAudio、AE 和 FFmpeg 需另备，具体见下文。只想要个别插件时，请点「仅解压」或使用 ZIP 手动安装。

## REAPER 手动安装与快捷键

1. 从「选项 → 在资源管理器中显示 REAPER 资源路径」打开当前实例实际使用的目录。便携版也走这里。将包内 REAPER/Scripts/MAD 整个文件夹复制到该目录的 Scripts 下，保留子目录结构。
2. 原生扩展按需安装。退出 REAPER，把 REAPER/UserPlugins 中需要的 DLL 放到资源目录的 UserPlugins 后重启。它们只用于 Windows x64。
3. 在动作列表主区选择「新建动作 → 加载 ReaScript」，按下表加载入口，再选中动作添加喜欢的快捷键。先运行 MAD - Check.lua。它检查调用接口，不会修改工程。不要把库文件、启动器或 Python 脚本作为动作导入。

| 入口                                | 建议键位                               | 怎么用                                                                                     |
| ----------------------------------- | -------------------------------------- | ------------------------------------------------------------------------------------------ |
| Detect BPM of selected item.lua     | F12                                    | 选一个带节奏的媒体块，读取 BPM，先听强拍再决定用原速还是倍半速。                           |
| MSST_Local/MSST - Check.lua         | 不绑                                   | 列出资源位置和缺失模型，也可改选目录。                                                     |
| MSST_Local/MSST.lua                 | 数字键盘 Del                           | 选普通素材分离，选结果查看原片、切回原声或补画面。                                         |
| RapGrid/RapGrid.lua                 | Ctrl + 数字键盘 0                      | 选一段干声，分析、校正音节、选节奏方案并试听。                                             |
| OTM - Export selected MIDI item.lua | 数字键盘 1                             | 选一个 MIDI 块，从块左边缘导出。先填名字，默认目录是工程旁的 mid。保留块内休止。           |
| MIDI/midi2item.lua                  | 按需                                   | 选 MIDI 块，按音符生成带移调值的空块，和弦可分轨。                                         |
| MIDI/item2midi.lua                  | 按需                                   | 按选中块的位置、长度和 Take 移调值生成 MIDI，不分析录音的实际音高。                        |
| MIDI/midi2item(drum).lua            | 按需                                   | 将鼓谱中不同音高拆到不同轨，按音符生成节奏块。                                             |
| 给选中鼓点装入采样.lua              | 按需                                   | 只识别备注以“鼓点 / ”开头的对象。加入新 Take，可选整条标注过的鼓轨。不是通用鼓点识别器。 |
| reaper_madfades.dll                 | Ctrl + Alt + I、Ctrl + Alt + Shift + F | 多选后拖淡化手柄，I 组合键隔选，F 组合键复制鼠标下事件的两端淡化。动作列表搜 MAD:。        |
| reaper_msstclock.dll                | 已有 F2 属性窗口                       | 单选关联块可读原片区间。窗口标签没出现时，通过 MSST.lua 的原片菜单查看。                   |

**MSST**　需要已有的 MSST WebUI 环境。启动器不下载依赖，不附带任何模型。刚装好先运行资源检查。自动尝试 MAD_MSST_ROOT、上次选择、脚本相邻目录、用户目录及常见盘符下的 MSST、MSST/msst、MSST-WebUI 等目录。找不到时弹窗，可选择安装目录中的 webUI.py 或 webui.exe。环境变量指向安装根目录。如果配置了 MAD_MSST_ROOT，它优先于手选记录。

- 需要配套 python.exe（workenv、venv/Scripts、.venv/Scripts、python、runtime 或根目录），以及同一目录下的 ffmpeg.exe 和 ffprobe.exe。优先识别整合包的 ffmpeg/bin，也可用 PATH 或把 MAD_FFMPEG 指向 ffmpeg.exe 的完整路径。
- 普通模型要有 inference/msst_infer.py、pretrain/分组/权重和对应配置。只列出 models.tsv 里文件齐全的组合，自定义模型要按清单增加映射。特殊模型另查 speech_models、旧版 Scripts/MSST_Local/speech_models、安装根目录的 speech_models 或 pretrain。Bandit Split 需要 bandit-split.ckpt 和相应模块，MossFormer2 需要 moss16.pt、配置和配套代码。第三方文件请自行从可信来源安装。
- MSST-Start.exe 是本包的启动器，源码在 REAPER/Source。它从 MSST 的工作目录启动 Python。检查文件存在不能证明显存、模型版本和 Python 包都可用。失败后看弹窗及任务目录 run.log。不要移动或只复制结果 WAV，保留原片和整个 MSST Takes 任务目录。
- RapGrid 可直接用能量检测。可选 Silero VAD v4 需要 Python、numpy、onnxruntime 和匹配的 silero_vad.onnx。支持 MAD_VAD_PYTHON、MAD_VAD_MODEL 完整文件路径，也识别原 RapGrid_Local.lua 的简单路径配置及脚本目录中的模型。未找到或推理超时会显示回退状态。

## VEGAS 手动安装与快捷键

1. 退出宿主。22 Build 250 可从 VEGAS/VP22 选择需要的 DLL。其他版本建议在有该版本的电脑解压到可写目录，使用 PowerShell 进入 VEGAS 文件夹，运行下方构建脚本。只读取本机 API，输出到新的 Build 文件夹，不会安装、自动下载或更改软件设置。多版本共存时应指定目标版本实际安装目录。

   ```powershell
   .\Build.ps1
   # 多版本示例，改为实际目录
   .\Build.ps1 -VegasDir "C:\Program Files\VEGAS\VEGAS Pro 22.0"
   ```

   需要 Windows .NET Framework 4 的 x64 csc.exe。使用允许执行本地脚本的 PowerShell 环境。查看 check.txt，只取 OK 对应的 DLL。SKIP 或 FAIL 不影响其他已通过的模块。不要复制宿主的 ScriptPortal.Vegas.dll。不要把多个版本的同名扩展同时放入共享目录。
2. 所选 DLL 放在 Windows「文档」下的 Vegas Application Extensions。可通过资源管理器 shell:Personal 找到真实的文档目录。重启后先看「工具 → 扩展」。若菜单能用而热键无效，先回主窗口并排除其他程序占键。

| DLL               | 快捷键                                  | 用法及依赖                                                                                                          |
| ----------------- | --------------------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| MadMultiEdit      | Ctrl + Alt + I / H / G                  | 隔选、翻转、锁定选区。自动联动修边、Ctrl 拖边变速、Alt 拖内部滑移、FX 增删与参数。Ctrl + Alt + Shift + L 切换联动。 |
| QuickReplace      | Ctrl + Alt + B                          | 先选目标，打开面板后再点来源或从文件取样。勾选项采用新来源属性。                                                    |
| QuickNest         | Ctrl + Alt + N                          | 先保存主工程。选事件输入序列名，子工程放在工程旁的嵌套序列目录。                                                    |
| BezierMotionPath  | Ctrl + Alt + J                          | 选一个块，设置空间轨迹，框选关键帧按 F9 后拖速度手柄。依赖内置画中画。缺 FFmpeg 时提示并使用占位画面。              |
| OtmHelperTimeline | Ctrl + Alt + M / Ctrl + Alt + Shift + V | M 打开 MIDI 面板，V 组合键粘贴 REAPER 物件或已保存的 RPP。支持参考轨、模板生成和原工程模式。                        |
| QuickRotoCommand  | Ctrl + Alt + Shift + R                  | 手动安装时额外复制下方两个文件，再选择单个视频事件。                                                                          |

**跨软件粘贴**　参考了 zzzzzz9125 的 [UltraPaste!（超级粘贴）](https://github.com/zzzzzz9125/UltraPaste) 源码。首次复制后按 Ctrl + Alt + M，选择「原工程 · 音视频分轨」，点「粘贴 REAPER 物件」。粘贴成功后可按 Ctrl + Alt + Shift + V 沿用上次选项。勾选「原工程位置」按原时间粘贴，取消「连续铺满」保留物件之间的间隙。详见[第三方署名](../ThirdParty.md)。

**多选联动**　平移/裁剪会覆盖选中块的整段裁剪动画、翻转及多余帧。FX 独立联动，私有控件、蒙版路径和效果排序不保证同步。一次操作可能分两次撤销。正式工程先做副本。

**MIDI 时间轴**　需要配套的 NAudio.Core.dll 和 NAudio.Midi.dll，本次验证使用 2.4.0.0。检测 VEGAS 安装目录或文档下的 Script Menu 对应 DLL 目录、文档下 OtmHelper/DLL、扩展目录或 MAD_NAUDIO 指定的目录。原版采样按钮另需自行安装 Otomad Helper.cs。AAC 转码需要 FFmpeg。直接拖放失效可拖入面板，剪贴板失效可复制已保存的 RPP 或改用导出的 MID。不能搬运整个 REAPER 混音器和插件链。

**Quick Roto**　使用一键安装时已放好两个文件。手动安装时，把 VEGAS/Source/QuickRoto 中的 Quick Roto.cs 复制到文档下 Vegas Script Menu，把 Brush.jsx 放进文档下 OtmHelper/QuickRoto。启动时检测正在运行的 AE、上次选择、系统注册和 Adobe 标准安装目录。缺文件时会弹窗，可手选 AfterFX.exe、ffmpeg.exe、Brush.jsx，找到后记住位置。AE 目录还需要 AfterFX.com。也可设置 MAD_AFTERFX 和 MAD_FFMPEG 为可执行文件完整路径。多版本时建议先打开打算使用的 AE。需要 AE 原生 Roto 笔刷、脚本文件写入能力及中文或英文的无损 Alpha 输出模板，当前回传要求 AVI、RGB + Alpha。先用短镜头试，手动涂抹、检查传播后点回传。缓存可能很大。

## 恢复和卸载

退出宿主后，在 `%LOCALAPPDATA%\MADTools\Backups` 里按安装时间找 files.tsv。每一行的左栏是备份名，右栏是原位置。恢复时请先核对文件，原有文件从备份复制回原处，标记 NEW 的仅移走本次新装的文件。若安装后改过键位，请在动作列表移除相关脚本，避免整份还原 reaper-kb.ini 丢掉新键位。安装遇到写入错误会尝试回退本次改动。手动安装需自己保存旧版本。

卸载时退出宿主，移走对应 DLL 或脚本，删除相应动作绑定。工程使用的原始媒体、分离结果、嵌套工程和抠图缓存需要继续保留。

