# 安装与使用

以下路径以完整 ZIP 解压后的 MAD-Release 目录为准。已用安装器的用户可以直接查看各软件的快捷键表。

## 一键安装

1. 先启动过要安装的宿主，然后保存工程并退出。双击 MAD-Tools-Setup-*.exe。此预览版未签名，请核对下载来源和 SHA256SUMS.txt，或直接使用手动安装。
2. 勾选 REAPER、VEGAS 或两者。便携版请选含 reaper.ini 的资源目录。多版本 VEGAS 请指定含 ScriptPortal.Vegas.dll 的程序目录，扩展写入当前账户的文档目录，其他版本也可能扫描到。
3. 点「下一步」。检查列出的本地资源，按需选择四季动效台、媒体工具和本机路径，再点「确认安装」或「下载并安装」。点「跳过并安装」会略过本页所有下载及路径写入，保留原有资源。
4. 默认注册 10 个 REAPER 主区动作，保留已有键位。两个原生扩展随 REAPER 一起安装。VEGAS 22 Build 250 直接安装 6 个模块，其他版本尝试本机构建。请看结果中跳过的项目。已装旧版如果路径不同，请先把旧版移到扫描目录之外。
5. 重启后在 REAPER 动作列表或 VEGAS「工具 → 扩展」找到功能。MAD - Check.lua 可选，用于排查接口。只想要个别插件时，请点「仅解压」或使用 ZIP 手动安装。

## 自定义快捷键

**REAPER**　打开「动作 → 显示动作列表」（默认按 `?`），右上角区域选择「主区 / Main」。搜索脚本名，例如 `MSST.lua`，或用 `MAD:` 搜隔选与淡化复制。选中命令，在下方快捷键区域点「添加 / Add」，按下组合键并确定。要换键，先添加新键，再选中旧键点「删除 / Delete」。如果提示已被占用，核对原命令再决定是否替换。表里的键位是建议，安装器不会替你覆盖已有绑定。[REAPER 用户指南](https://www.reaper.fm/userguide.php)

**VEGAS Pro**　打开「选项 → 自定义键盘 / Options → Customize Keyboard」，选择主窗口或全局范围，搜索命令名称。点选命令，在快捷键输入框按下新组合键，查看是否冲突，点「分配 / Assign」并保存。命令名称随语言与版本略有差异，可以试试下表的英文标识。[VEGAS 键盘设置](https://help.magix-hub.com/video/vegas/en/content/topics/customizing_keyboard_shortcuts.htm)

| 功能 | 命令标识 |
| --- | --- |
| 发送至动效编辑器 | EikiSend |
| 快速对轨、粘贴 REAPER 物件 | OtmHelperTimeline、OtmReaperPaste |
| 隔选、水平翻转、锁定选区、启停联动 | MadAlternate、MadMirror、MadPin、MadLink |
| 嵌套、替换、运动轨迹、抠图 | QuickNestSelected、QuickReplaceEvents、BezierMotionPath、QuickRotoAE |

VEGAS 主窗口激活时，扩展还会直接注册表中默认组合键。在宿主里添加快捷键可以多一个入口，删除宿主绑定也不会释放扩展内置的组合键。建议给其他命令避开这些按键。面板内部操作和鼠标拖动也不受这个设置影响。

## 按需配置

基础安装可离线完成。安装器按所选软件检查资源，默认不勾选下载。四季动效台（约 680 KiB）和 FFmpeg / FFprobe（约 114 MiB）分别选择。可改用本地文件。下载失败时基础插件仍会安装，稍后可重新运行安装器。

使用快速 MSST 时请选择 MSST WebUI 目录，使用 Quick Roto 时请选择 After Effects 的 `Support Files\AfterFX.exe`。这两项只连接本机程序，跳过后可在使用时再指定。普通 MIDI 工具、批量编辑、嵌套和替换不需要这些软件。

**FFmpeg**　先查找已有路径、常用目录和 PATH。若没有可用文件，在弹窗里选择本地 `ffmpeg.exe`，或按「下载 FFmpeg」从 [Gyan 的 Windows 构建](https://github.com/GyanD/codexffmpeg/releases/tag/9.1) 下载约 114 MiB 的压缩包。下载完成会校验 SHA-256，然后将 ffmpeg.exe 和 ffprobe.exe 解压到 `%LOCALAPPDATA%\MADTools`，请预留约 350 MiB 空间。完成后重试刚才的操作。不会修改系统 PATH。

两个软件可共用上次选择的路径。MSST 要求同一文件夹内还有 `ffprobe.exe`，视频回传需支持 libx264。可以直接选 MSST 整合包的 ffmpeg/bin/ffmpeg.exe。下载失败或离线也可手选。选择「暂不配置」后，Motion Path 可以用占位画面继续编辑，其他依赖 FFmpeg 的步骤会中止或跳过受影响的素材。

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
| reaper_madfades.dll                 | Ctrl + Alt + I、Ctrl + Alt + Shift + F | 按时间隔选物件，或将鼠标下已选音频块的两端手动淡化复制给其他选中块。        |
| reaper_msstclock.dll                | 已有 F2 属性窗口                       | 单选关联块可读原片区间。窗口标签没出现时，通过 MSST.lua 的原片菜单查看。                   |

### REAPER 的淡入淡出

**拖动多个物件的淡化手柄** 是 REAPER 原生功能。选中多个物件，按住 Ctrl + Alt 左拖其中一个的左上角或右上角，起止位置不同也可以一起调。

习惯直接拖动的话，按 Ctrl + P 打开首选项，在「编辑行为 → 鼠标修饰器」中选择 Media item fade/autocrossfade 和 left drag。双击 Default action，改成当前 Ctrl + Alt 行对应的 Move fade ignoring snap (relative edge edit)。可把原来的默认动作记下，或换到 Ctrl + Alt 上。这里只改淡化手柄的左拖，不用改物件边缘或全局鼠标设置。[REAPER 用户手册](https://dlz.reaper.fm/userguide/ReaperUserGuide726c.pdf#page=143)

**复制一整套手动淡化** 时，先把一个音频块的淡入、淡出和曲线调好，再多选包含它在内的音频块。鼠标放在样板块上，按 Ctrl + Alt + Shift + F，一次套用两端的长度、形状和曲率。锁定块、MIDI 块和自动交叉淡化所在的一端会跳过。若两端都可复制但总长超过目标块，就按比例缩短。

Ctrl + Alt + I 按时间顺序保留第 1、3、5… 个未锁定物件。两个动作都可在主动作列表搜索 MAD:。

从 beta.1 升级时，请退出 REAPER 后覆盖原来的 reaper_madfades.dll，再重新启动。新版移除了后台拖动联动和启停动作，不会修改你的鼠标设置。若给旧启停动作单独绑过键或做过工具栏按钮，可自行移除。

**MSST**　需要已有的 MSST WebUI 环境。第一次选中普通素材运行 MSST.lua 时会定位资源，找到后记住路径。需要改路径时，可运行 MSST - Check.lua。自动尝试 MAD_MSST_ROOT、上次选择、脚本相邻目录、用户目录及常见盘符下的 MSST、MSST/msst、MSST-WebUI 等目录。找不到时弹窗，可选择安装目录中的 webUI.py 或 webui.exe。环境变量指向安装根目录。如果配置了 MAD_MSST_ROOT，它优先于手选记录。

- 需要配套 python.exe（workenv、venv/Scripts、.venv/Scripts、python、runtime 或根目录），以及同一目录下的 ffmpeg.exe 和 ffprobe.exe。优先识别整合包的 ffmpeg/bin，也可用 PATH 或把 MAD_FFMPEG 指向 ffmpeg.exe 的完整路径。
- 普通模型要有 inference/msst_infer.py、pretrain/分组/权重和对应配置。只列出 models.tsv 里文件齐全的组合，自定义模型要按清单增加映射。特殊模型另查 speech_models、旧版 Scripts/MSST_Local/speech_models、安装根目录的 speech_models 或 pretrain。Bandit Split 需要 bandit-split.ckpt 和相应模块，MossFormer2 需要 moss16.pt、配置和配套代码。第三方文件请自行从可信来源安装。
- MSST-Start.exe 是本包的启动器，源码在 REAPER/Source。它从 MSST 的工作目录启动 Python。检查文件存在不能证明显存、模型版本和 Python 包都可用。失败后看弹窗及任务目录 run.log。不要移动或只复制结果 WAV，保留原片和整个 MSST Takes 任务目录。
- RapGrid 可直接用能量检测。可选 Silero VAD v4 需要 Python、numpy、onnxruntime 和匹配的 silero_vad.onnx。支持 MAD_VAD_PYTHON、MAD_VAD_MODEL 完整文件路径，也识别原 RapGrid_Local.lua 的简单路径配置及脚本目录中的模型。未找到或推理超时会显示回退状态。

## VEGAS 手动安装与快捷键

**VEGAS 19 Build 341**　旧包如提示 CS1061（EventID）或 CS1501（SetValueAtTime），请退出 VEGAS，运行本版完整安装器，选择 VEGAS Pro 19.0 程序目录。只更新 VEGAS 时取消勾选 REAPER。不要复制 VP22 的 DLL。编译时无需下载插件。重启后选一个视频事件按 Ctrl + Alt + J，或在「工具 → 扩展」找 Motion Path。缺少 FFmpeg 时，首次预览本地素材才会提示。若仍有模块被跳过，请发回安装结果中列出的错误及 API 版本。

1. 退出宿主。22 Build 250 可从 VEGAS/VP22 选择需要的 DLL。其他版本建议在有该版本的电脑解压到可写目录，使用 PowerShell 进入 VEGAS 文件夹，运行下方构建脚本。只读取本机 API，输出到新的 Build 文件夹，不会安装、自动下载或更改软件设置。多版本共存时应指定目标版本实际安装目录。

   ```powershell
   .\Build.ps1
   # 多版本示例，改为实际目录
   .\Build.ps1 -VegasDir "C:\Program Files\VEGAS\VEGAS Pro 22.0"
   ```

   需要 Windows .NET Framework 4 的 x64 csc.exe。使用允许执行本地脚本的 PowerShell 环境。查看 check.txt，只取 OK 对应的 DLL。SKIP 或 FAIL 不影响其他已通过的模块。不要复制宿主的 ScriptPortal.Vegas.dll。不要把多个版本的同名扩展同时放入共享目录。
2. 手动安装 MIDI 时间轴时，将 VEGAS/NAudio 文件夹复制到系统「文档」下的 OtmHelper，文件夹重命名为 NAudio-2.4.0。使用四季动效台、运动轨迹、粘贴或抠图时，将 VEGAS/Tools/MAD-Media.exe 复制到「文档」下的 OtmHelper/Tools。
3. 所选 DLL 放在 Windows「文档」下的 Vegas Application Extensions。可通过资源管理器 shell:Personal 找到真实的文档目录。重启后先看「工具 → 扩展」。若菜单能用而热键无效，先回主窗口并排除其他程序占键。

| DLL               | 快捷键                                  | 用法及依赖                                                                                                          |
| ----------------- | --------------------------------------- | ------------------------------------------------------------------------------------------------------------------- |
| MadMultiEdit      | Ctrl + Alt + I / H / G                  | 隔选、翻转、锁定选区。自动联动修边、Ctrl 拖边变速、Alt 拖内部滑移、FX 增删与参数。Ctrl + Alt + Shift + L 切换联动。 |
| QuickReplace      | Ctrl + Alt + B                          | 先选目标，打开面板后再点来源或从文件取样。勾选项采用新来源属性。                                                    |
| QuickNest         | Ctrl + Alt + N                          | 先保存主工程。选事件输入序列名，子工程放在工程旁的嵌套序列目录。                                                    |
| BezierMotionPath  | Ctrl + Alt + J                          | 选一个块，设置空间轨迹，框选关键帧按 F9 后拖速度手柄。依赖内置画中画。缺 FFmpeg 时提示并使用占位画面。              |
| EikiSend | Ctrl + Alt + Shift + M | 先选 MIDI，再点一个视频事件。网页中按 Ctrl + S 逐音写回 VEGAS。 |
| OtmHelperTimeline | Ctrl + Alt + M / Ctrl + Alt + Shift + V | M 打开快速对轨，V 组合键粘贴 REAPER 物件或已保存的 RPP。支持参考轨、模板生成和原工程模式。                        |
| QuickRotoCommand  | Ctrl + Alt + Shift + R                  | 手动安装时额外复制下方两个文件，再选择单个视频事件。                                                                          |

**跨软件粘贴**　参考了 zzzzzz9125 的 [UltraPaste!（超级粘贴）](https://github.com/zzzzzz9125/UltraPaste) 源码。打开「工具 → 扩展 → 音 MAD · 粘贴 REAPER 物件」，选择「原工程 · 音视频分轨」，点「粘贴」或「保存设置」。此后可按 Ctrl + Alt + Shift + V 沿用上次选项。勾选「原工程位置」按原时间粘贴，取消「连续铺满」保留物件之间的间隙。详见[第三方署名](../ThirdParty.md)。

**多选联动**　平移/裁剪会覆盖选中块的整段裁剪动画、翻转及多余帧。FX 独立联动，私有控件、蒙版路径和效果排序不保证同步。一次操作可能分两次撤销。正式工程先做副本。

**MIDI 时间轴**　安装包附带 NAudio.Core.dll 和 NAudio.Midi.dll 2.4.0，优先读取文档下的 OtmHelper/NAudio-2.4.0。打开文件和四季回传无需原版 Otomad Helper.cs。AAC 转码需要 FFmpeg。直接拖放失效可拖入面板，剪贴板失效可复制已保存的 RPP 或改用导出的 MID。不能搬运整个 REAPER 混音器和插件链。

**Quick Roto**　使用一键安装时已放好两个文件。手动安装时，把 VEGAS/Source/QuickRoto 中的 Quick Roto.cs 复制到文档下 Vegas Script Menu，把 Brush.jsx 放进文档下 OtmHelper/QuickRoto。启动时检测正在运行的 AE、上次选择、系统注册和 Adobe 标准安装目录。缺文件时会弹窗，可手选 AfterFX.exe、ffmpeg.exe、Brush.jsx，找到后记住位置。AE 目录还需要 AfterFX.com。也可设置 MAD_AFTERFX 和 MAD_FFMPEG 为可执行文件完整路径。多版本时建议先打开打算使用的 AE。需要 AE 原生 Roto 笔刷、脚本文件写入能力及中文或英文的无损 Alpha 输出模板，当前回传要求 AVI、RGB + Alpha。先用短镜头试，手动涂抹、检查传播后点回传。缓存可能很大。

## 恢复和卸载

退出宿主后，在 `%LOCALAPPDATA%\MADTools\Backups` 里按安装时间找 files.tsv。每一行的左栏是备份名，右栏是原位置。恢复时请先核对文件，原有文件从备份复制回原处，标记 NEW 的仅移走本次新装的文件。若安装后改过键位，请在动作列表移除相关脚本，避免整份还原 reaper-kb.ini 丢掉新键位。安装遇到写入错误会尝试回退本次改动。手动安装需自己保存旧版本。

按需下载的 FFmpeg 和共享路径记录保存在 %LOCALAPPDATA%\MADTools 下，可在两边均不用时移除相应的 ffmpeg-9.1 目录、ffmpeg-path.txt 和 msst-root.txt。请保留 Backups 中需要的备份。

卸载时退出宿主，移走对应 DLL 或脚本，删除相应动作绑定。工程使用的原始媒体、分离结果、嵌套工程和抠图缓存需要继续保留。



# 四季动效台 × VEGAS

网页编辑器与动效引擎来自 [Shikieiki78 的四季动效台 v1.0.0](https://github.com/Shikieiki78/Eiki-YTPMV-Maker)。MAD Tools 提供 VEGAS 端的传送、预览和事件 FX 回传。预览需要 FFmpeg，浏览器推荐新版 Edge 或 Chrome。

**首次接入**　安装器选中 VEGAS 后点「下一步」，勾选「下载四季动效台」并点「下载并安装」。已有官方包可点「选择本地 ZIP」。升级旧版内置编辑器时也需要完成这一步。已核验过的本地 ZIP 会自动复用。

**手动安装**　从[原作者发布页](https://github.com/Shikieiki78/Eiki-YTPMV-Maker/releases/tag/v1.0.0)的 Assets 下载 `Eiki-YTPMV-Maker-v1.0.0.zip`，原样放入 `%LOCALAPPDATA%\MADTools\Desk`，无需解压。此版本校验的 SHA-256 为 `9a6558ee99db5a1854e2b2409f13e5c993c03adca7c318cab3a4c611723d113f`。重启 VEGAS 后使用。

**跳过**　按 `Ctrl+Alt+M` 打开「快速对轨」，选中 MIDI 和视频，点「快速铺满」。也可以用「打开文件」选择本地视频再铺满。此时「打开四季动效台」呈灰色。

## 第一次发送

1. 在 VEGAS 里选中用本工具导入的 MIDI 参考块。也可选同一轨上的几段，或用 REAPER 粘贴生成的参考块。
2. 按 **Ctrl + Alt + Shift + M**，再点要取样的一个视频事件。MIDI 和视频已同时选中时，可直接按快捷键。也可以从「工具 → 扩展 → 发送至动效编辑器」进入。
3. 保留 VEGAS 面板。浏览器会打开四季动效台，自动装入视频取样和当前参考块的起音。进入「MIDI 对轨」播放画面。如果需要声音，在「项目」中另选从第一个参考块左端开始的同步音频。本工具不会自动混录 VEGAS 音轨。
4. 在「素材动效」里点「添加动效 → 缩放」，设 125% 到 100%，时长 5 帧。勾选「左右翻转」。用「动效预览 → 触发单音」看一次，再用「MIDI 对轨」看全段。
5. 停止 VEGAS 播放，在网页点 **保存并回传** 或按 **Ctrl + S**。收到成功提示后切回 VEGAS。新轨在 MIDI 正下方，按起音分割，事件可独立移动、删改。每次回传新建一轨，方便比较。要撤销本次生成，请回到 VEGAS 按 Ctrl + Z。撤销不会删除磁盘上的序列文件。

## 另两种入口

- **Ctrl + Alt + M** 打开「快速对轨」。选声部、方向、拉伸比例，点「打开四季动效台」。未选视频时面板会等你点一下视频。关闭面板或重新发送会结束上一次连接。需要快速交替翻转时仍可用「快速铺满」。
- 接入后，面板底部的「打开文件」允许直接从硬盘选择素材，在网页「素材处理」里改起止帧。无需安装原版 Otomad Helper.cs。

## 可编辑回传

默认 **自动逐音 · FX**。每段使用原视频，保留选中事件的原有 FX、平移/裁剪、基础速度和取样位置。在 VEGAS 点单个事件的 **事件 FX**，在链条后部找到新增效果。若素材原本就有画中画，调后面新增的那一个。

| 四季动效台 | VEGAS 事件 FX | 可以继续改什么 |
| --- | --- | --- |
| 旋转、位移、抖动、缩放、翻转、透明度 | 画中画 | 角度、位置、X/Y 缩放、不透明度 |
| 闪光 | 色阶 | 输入、输出范围和 Gamma，近似网页的线性光曝光和提亮 |
| 方向模糊 | 线性模糊 | 角度和数量，强度近似 |
| 矩形、椭圆、多边形、星形、圆角及框的运动 | 贝兹蒙板 | 形状、位置、尺寸、角度，自定义曲线可拉动顶点 |
| 描边 | 层维度 | 用边缘发光近似，颜色、方向和强度可调 |

同一层的多次位移、缩放、旋转会合并为最终的画中画参数。按工程帧率计算每帧的曲线值，保留斜率变化点。曲线在 VEGAS 中表现为采样关键帧，原始贝塞尔控制柄保存在网页配置中。每个新音符重新触发。多个闪光和模糊按添加顺序分开写入。网页与 VEGAS 的颜色、模糊核、采样边缘可能有差异。组合框的独立子框、描边单独的像素动效等无法完整转换时，网页会提醒。超出原生参数上下限时会提示。

**手动 PNG** 仅供主动选择。确认后生成一套透明图片序列供所有事件共用。只需要可编辑的原视频时请保持默认模式。

旧工程里已有的 PNG 块不会被改动。重新选择相同的 MIDI 和原视频事件，用相同声部进入，看到「已恢复配置」后再回传。若选段位置等发生了改变，点「载入动效」，选择原工程旁「四季动效台」子目录中的 Motion.effects.json。支持单素材、相同帧率且选段未超出当前视频的配置。先把旧透明轨静音，确认新轨无误再决定是否清理。旧工程仍在引用的图片请保留。


## 预览范围

从时间轴发送时，FFmpeg 根据所选事件的取样起点、时长和基础速度，在后台从原文件准备静音预览。打开网页不调用 VEGAS 渲染。「打开文件」允许直接选择本地素材。若网页已打开，请保留 VEGAS 面板，关闭它会结束连接。

网页只显示原片选段和四季动效。已有的平移/裁剪、事件 FX、速度包络、轨道及总线效果不会进入网页预览。自动逐音回传时复制原事件，保留原有裁剪与事件 FX，再写入新的动效。手动 PNG 使用网页画面，在 VEGAS 中叠加原有裁剪和事件 FX。预览不保留原片 Alpha。

过去按工程画幅保存的配置会尽量等比适配原素材。画幅不同、已有复杂裁剪或速度包络时，两边的构图或时点可能有差异，最终以 VEGAS 为准。修改取样后请重新发送。

原素材模式的拉伸沿用面板百分比。0% 保持基础速度，选段短于音间距时尽量停末帧，100% 让选段适配间距。已有速度包络时保留源曲线，不另外强制停帧，也不要同时改变网页选段起点或倍速。透明模式以网页选段为准，忽略面板拉伸和原事件速度包络。网页采用 30 或 60 fps，回传切点按 VEGAS 工程帧率取整。同帧合并，首音之前、休止和多块间隔也会铺满，首尾以参考块选区为界。

## 保存与注意事项

- **Ctrl + Shift + S** 仅保存。右上角「导出项目配置」仍可下载 JSON，弹窗里另外有「保存并回传 VEGAS」。只下载 JSON 不会写入时间轴。
- 对接时从参考块传入当前声部的实际起音时间，不重建 MIDI 音源。工程配置通过桥接自动恢复。重新选相同 MIDI、同一个视频事件和同一声部再打开即可。发送时选的方向只作为首次默认值。要换声部、素材或项目，请从 VEGAS 面板重新发送。网页只回传本次关联的一条视频。
- 数据在 VEG 工程旁的「四季动效台」目录。未保存的工程在「文档/OtmHelper/四季动效台」。Motion.effects.json 为最近保存的配置，Sample.mp4 为网页预览，手动 PNG 和旧版生成的 Alpha-… 是正式视频素材，工程引用期间不能删除。另存工程时请一并保管序列。取样或参考事件的时间、长度、偏移等改变后请重新发送。
- 连接通过本机 127.0.0.1 随机端口建立。关闭面板、切换工程或重新发送会结束原连接。网页请用新版 Edge 或 Chrome。首次无 FFmpeg 时可按工具提示指定路径。视频采样上限 10 分钟、代理 512 MB，时间轴范围上限 108000 帧。长素材建议先剪好再发送。透明序列会占用较多磁盘空间。

使用了 [Shikieiki78 / Eiki-YTPMV-Maker](https://github.com/Shikieiki78/Eiki-YTPMV-Maker) 的四季动效台 v1.0.0。桥接版在原界面加入选区起音、项目时钟、配置保存和 VEGAS 回传。上游 MIT 声明及所附库的许可见随包文件。
