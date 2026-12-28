import os
import sys
import subprocess
import traceback
from pathlib import Path

root, ffdir, speech_assets = map(Path, sys.argv[2:5])
job = Path(sys.argv[1])
log = (job / "run.log").open("w", encoding="utf8", buffering=1)
sys.stdout = sys.stderr = log
os.chdir(root)
sys.path.insert(0, str(root))
os.environ["PATH"] = str(ffdir) + os.pathsep + os.environ["PATH"]

def run():
    import numpy as np
    import soundfile as sf
    source, start, duration, group, model, config, kind, stem = (job / "request").read_text("utf8").splitlines()
    assets = speech_assets
    if kind in {"mossformer2", "bandit_split"}:
        sys.path.insert(0, str(assets))
        sys.path.insert(0, str(Path(__file__).resolve().parent / "speech_models"))
        from speaker_models import bandit_split, mossformer
        sr = 16000 if kind == "mossformer2" else 44100
    else:
        from inference.msst_infer import MSSeparator
        sep = MSSeparator(kind, config, str(root / "pretrain" / group / model))
        sr = int(sep.config.audio.get("sample_rate", 44100))
    cmd = [str(ffdir / "ffmpeg.exe"), "-v", "error", "-ss", start, "-i", source,
           "-t", duration, "-map", "0:a:0", "-ac", "2", "-ar", str(sr), "-f", "f32le", "-"]
    raw = subprocess.check_output(cmd, stderr=log)
    data = np.frombuffer(raw, dtype="<f4").reshape(-1, 2)
    n = round(float(duration) * sr)
    if len(data) < n - sr // 20 or not len(data):
        raise ValueError("文件内的音频长度不足")
    data = np.pad(data[:n], ((0, max(0, n-len(data))), (0,0)))
    if kind == "mossformer2":
        out = mossformer(data, sr, stem, assets)
    elif kind == "bandit_split":
        out = bandit_split(data, sr, stem, assets)
    else:
        padded = np.pad(data, ((0, max(0, sr*3-n)), (0,0)))
        out = sep.separate(padded.T.copy())[stem][:n]
    if len(out) != n or not np.isfinite(out).all():
        raise ValueError("模型返回的音频长度或数值无效")
    sf.write(str(job / "result.wav"), out, sr, subtype="FLOAT")
    preview(job,source,start,duration)

def preview(folder,source,start,duration):
    import uuid
    # One video take with lossless stem audio. Never mux the source soundtrack.
    probe = str(ffdir / "ffprobe.exe")
    video = subprocess.check_output([probe, "-v", "error", "-select_streams", "V:0",
        "-show_entries", "stream=index", "-of", "csv=p=0", source], stderr=log).strip()
    if video:
        temp = folder / (uuid.uuid4().hex + ".tmp.mov")
        command = [str(ffdir / "ffmpeg.exe"), "-v", "error", "-nostdin",
            "-n", "-ss", start, "-i", source, "-i", str(folder / "result.wav"),
            "-map", "0:V:0", "-map", "1:a:0", "-map_metadata", "-1", "-map_chapters", "-1",
            "-vf", "scale=w='min(1280,iw)':h='min(720,ih)':force_original_aspect_ratio=decrease:force_divisible_by=2,tpad=stop_mode=clone:stop_duration=0.1",
            "-t", duration, "-c:v", "libx264", "-threads", "4", "-preset", "veryfast",
            "-crf", "18", "-g", "12", "-pix_fmt", "yuv420p", "-c:a", "pcm_s24le",
            "-movflags", "+faststart", str(temp)]
        try:
            subprocess.run(command, check=True, stdout=log, stderr=log)
            found = subprocess.check_output([probe, "-v", "error", "-select_streams", "V:0",
                "-show_entries", "stream=nb_frames", "-of", "csv=p=0", str(temp)], stderr=log).strip()
            if not found or found==b"0":
                raise ValueError("该范围没有可解码的视频帧")
            final = folder / "result.mov"
            if not final.exists():
                temp.rename(final)
        finally:
            if temp.exists():
                temp.unlink()
    elif Path(source).suffix.lower() in (".mp4",".mov",".avi",".webm",".mkv",".m4v"):
        raise ValueError("没有检测到可用视频流，分离音频已保留")

def restore():
    import uuid
    for line in (job/"relink").read_text("utf8").splitlines():
        try:
            folder=Path(line)
            if (folder.parent.name.lower()!="msst takes" or not folder.drive.endswith(":")
                    or not folder.is_absolute() or str(uuid.UUID(folder.name))!=folder.name.lower()):
                raise ValueError("不是本地 MSST 目录")
            if not (folder/"result.mov").exists():
                source,start,duration,*_= (folder/"request").read_text("utf8").splitlines()
                if not Path(source).is_absolute() or not Path(source).drive.endswith(":"):
                    raise ValueError("源文件路径无效")
                preview(folder,source,start,duration)
        except Exception:
            print(line)
            traceback.print_exc()

try:
    if (job/"relink").is_file():
        restore()
    else:
        run()
    message = "OK"
except ImportError as error:
    message = "MSST 配套 Python 无法加载模块 " + str(error.name or error) + "。请检查所选 WebUI 的环境和模型依赖。\n" + str(error)
    traceback.print_exc()
except subprocess.CalledProcessError as error:
    message = "FFmpeg 或 FFprobe 处理素材失败。请检查输入文件、音视频流和 libx264 编码支持。\n" + str(error)
    traceback.print_exc()
except BaseException:
    message = traceback.format_exc()
    print(message)
(job / "pending").write_text(message, encoding="utf8")
(job / "pending").replace(job / "status")
