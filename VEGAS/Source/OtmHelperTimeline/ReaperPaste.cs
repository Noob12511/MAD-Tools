using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using ScriptPortal.Vegas;

// REAPER clipboard and event mapping reference: UltraPaste! by zzzzzz9125.
// https://github.com/zzzzzz9125/UltraPaste (see ThirdParty.md for revisions)
namespace OtmTimeline {
    internal sealed class ReaperPaste {
        public bool Absolute, Original, Fill, Rate=true, Audio, ReferenceOnly;
        public int Flip, Stretch;
        static Timecode At(Project p,double sec){return ProjectTimecode.FromSeconds(p,sec);}
        static int Index(Project p) {
            var sel=p.Tracks.Cast<Track>().FirstOrDefault(t=>t.Selected);
            return sel==null ? 0 : sel.Index;
        }
        public string Apply(Project p,ReaperCopy copy,Timecode cursor,VideoEvent template) {
            double origin=Absolute ? copy.First : cursor.ToMilliseconds()/1000;
            if(origin<0 || origin+copy.Span>360000)throw new InvalidOperationException("时间超出范围，请改为从光标粘贴。");
            int idx=Index(p), count=0, limited=0;
            if(Original || copy.ProjectFile) {
                if(copy.Smf!=null)throw new InvalidOperationException("复制的只有 MIDI 音符，请选自动对轨或仅粘贴参考轨。");
                if(copy.ProjectFile && Absolute)origin=0;
                string report="";
                Timeline.Edit(p,"OTM · REAPER 原工程分轨",delegate {
                    report=Sources(p,copy,origin,idx);
                });
                return report;
            }
            bool render=template!=null && !ReferenceOnly;
            if(render && (!template.IsValid() || template.ActiveTake==null))
                throw new InvalidOperationException("请选中一个有效的视频事件。");
            if(render)idx=template.Track.Index;
            var score=copy.Rhythm(p.Ruler.BeatsPerMinute);
            string name="REAPER";
            if(copy.Items.Count>0) {
                var label=copy.Items[0].Name;
                if(label.Length>0)name+=" · "+label;
                if(copy.Items.Count>1)name+=" 等 "+copy.Items.Count+" 块";
            }
            score.Save(name);
            Timeline.Edit(p,"OTM · REAPER 对轨",delegate {
                foreach(var e in Timeline.Events(p).Where(e=>e.Selected && Timeline.IsReference(e)))e.Selected=false;
                var reference=Timeline.Insert(p,score,At(p,origin),idx);
                reference.Track.Name="REAPER · "+score.Bpm.ToString("0.##")+" BPM";
                if(render)count=Timeline.Generate(p,new TrackEvent[]{reference},template,Flip,-1,Stretch,out limited);
            });
            return (render?"已生成参考轨和 "+count+" 个连续视频块。":"已粘贴参考轨。选中视频后点「生成连续视频块」。")+
                (limited>0?limited+" 块达到速度上限。":"Ctrl+Z 可整体撤销。");
        }

        sealed class Source {
            public Media File, Sound;
            public double Base;
            public bool Linked, Proxy;
            public bool Video,Audio;
        }
        static Source Open(Project p,string path,bool includeAudio) {
            if(path.Length<3 || !Char.IsLetter(path[0]) || path[1]!=':' ||
               (path[2]!='\\' && path[2]!='/') || path.IndexOf('"')>=0)
                throw new IOException("需要本地绝对路径，请复制原工程文件或重新链接媒体。");
            if(!System.IO.File.Exists(path))throw new IOException("找不到素材，请检查原路径。");
            if(ReaperAudio.RawAAC(path)){
                if(!includeAudio)return null;
                path=ReaperAudio.Decode(path);
            }
            var media=p.MediaPool.Find(path)??Media.CreateInstance(p,path);
            if(media==null || media.IsOffline())throw new IOException("素材离线。");
            var f=new Source{File=media,Sound=media,Video=media.HasVideo(),Audio=media.HasAudio()};
            if(!f.Video && !f.Audio)throw new IOException("没有可用的音视频流。");
            return f.Video || includeAudio ? f : null;
        }
        static bool Local(string s) {
            return s.Length>3 && Char.IsLetter(s[0]) && s[1]==':' && s[2]=='\\' &&
                s.IndexOf(':',2)<0 && !s.Contains("..\\") && !s.Contains("../");
        }
        static string Job(string path){
            if(!Local(path))return null;
            var dir=new DirectoryInfo(Path.GetDirectoryName(path));Guid id;
            if(!Guid.TryParseExact(dir.Name,"D",out id) || dir.Parent==null ||
              !String.Equals(dir.Parent.Name,"MSST Takes",StringComparison.OrdinalIgnoreCase))return null;
            var request=new FileInfo(Path.Combine(dir.FullName,"request"));
            return request.Exists && request.Length<32768 ? dir.FullName:null;
        }
        static Source Resolve(Project p,ReaperClip row,bool audio) {
            var path=row.Path;
            var name=Path.GetFileName(path).ToLowerInvariant();
            if(name!="result.mov" && name!="result.wav")return Open(p,path,audio);
            string job=Job(path);
            if(job==null && String.Equals(Path.GetFileName(row.LinkedMedia),name,StringComparison.OrdinalIgnoreCase))
                job=Job(row.LinkedMedia);
            if(job==null)return Open(p,path,audio);
            var req=File.ReadAllLines(Path.Combine(job,"request"));
            double offset;
            if(req.Length!=8 || !Local(req[0]) ||
              !"|.mp4|.m4v|.mov|.mkv|.avi|.webm|.ts|.mts|.m2ts|.wmv|.flv|.mpg|.mpeg|".Contains("|"+Path.GetExtension(req[0]).ToLowerInvariant()+"|") ||
              !double.TryParse(req[1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out offset) ||
              !(offset>=0 && offset<1e7))return Open(p,path,audio);
            Source picture=null,stem=null;
            try{picture=Open(p,req[0],false);}catch(Exception){}
            bool proxy=picture==null;
            if(proxy){
                offset=0;
                try{picture=Open(p,name=="result.mov"?path:Path.Combine(job,"result.mov"),false);}catch(Exception){}
            }
            if(audio){
                try{stem=Open(p,Path.Combine(job,"result.wav"),true);}catch(Exception){}
                if(stem==null || !stem.Audio){
                    stem=Open(p,name=="result.mov"?path:Path.Combine(job,"result.mov"),true);
                    if(stem==null || !stem.Audio)throw new IOException("无法读取 MSST 分离音频。");
                }
            }
            if(picture==null && stem==null)throw new IOException("原片与 MSST 预览均离线。");
            return new Source{File=picture==null?null:picture.File,Sound=stem==null?null:stem.File,
                Video=picture!=null,Audio=stem!=null,Base=offset,Linked=true,Proxy=proxy};
        }
        static string Friendly(Exception ex) {
            return ex is System.Runtime.InteropServices.COMException ?
                "VEGAS 无法读取该媒体或设置事件，请检查编码和采样位置。":ex.Message;
        }
        string Sources(Project p,ReaperCopy copy,double origin,int idx) {
            int vc=0, ac=0, skipped=0, mc=0, failed=0;
            string warning="";
            var files=new Dictionary<string,Source>(StringComparer.OrdinalIgnoreCase);
            var rows=new List<ReaperClip>();
            var midi=new List<ReaperClip>();
            double first=copy.ProjectFile ? 0 : copy.First;
            foreach(var it in copy.Items) {
                if(it.Midi){
                    if(it.Muted || (it.Raw.Count==0 && it.PPQ>0 && it.Period>0)){skipped++;continue;}
                    midi.Add(it);continue;
                }
                if(it.Type=="EMPTY"){skipped++;continue;}
                if(it.Path.Length==0 || it.ComplexSource || it.Offset<0){
                    failed++;
                    if(warning=="")warning="特殊源或拉伸标记请先在 REAPER 粘合。";
                    continue;
                }
                Source src;
                if(!files.TryGetValue(it.Path,out src)) {
                    try {src=Resolve(p,it,Audio);}
                    catch(Exception ex) {
                        if(warning=="")warning=Path.GetFileName(it.Path)+" · "+Friendly(ex);
                        failed++;src=null;
                    }
                    files[it.Path]=src;
                }
                if(src!=null && it.HasMarkers){
                    var parts=src.Linked && Rate?it.Segments():null;
                    if(parts==null){
                        failed++;
                        if(warning=="")warning=src.Linked?"MSST 仅支持两端有锚点的线性拉伸，请勾选继承速度。":"特殊拉伸标记请先在 REAPER 粘合。";
                        continue;
                    }
                    if(rows.Count+parts.Count>100000)throw new InvalidOperationException("拉伸片段太多，请分次复制。");
                    rows.AddRange(parts);
                }
                else if(src!=null)rows.Add(it);
                else skipped++;
            }
            if(rows.Count==0 && midi.Count==0)
                throw new InvalidOperationException(warning!=""?warning:"没有可用的视频。仅复制了音频时请勾选「含音频」。");
            var lanes=rows.Concat(midi).GroupBy(i=>i.Lane).OrderBy(g=>g.Key);
            foreach(var group in lanes){
                string name;
                if(!copy.Names.TryGetValue(group.Key,out name) || String.IsNullOrWhiteSpace(name))
                    name=(group.Key+1).ToString();
                bool muted=copy.MutedTracks.Contains(group.Key);
                var lane=group.Where(i=>!i.Midi).OrderBy(i=>i.Position).ToList();
                var visual=lane.Where(i=>files[i.Path].Video).ToList();
                VideoTrack vt=null;AudioTrack at=null;
                var boundaries=new Dictionary<double,double>();
                if(visual.Count>0) {
                    vt=new VideoTrack(p,idx++,"REAPER · 画面 "+name);
                    p.Tracks.Add(vt);vt.Mute=muted;
                    if(Fill) {
                        // Only a video onset on this lane can end a picture. An
                        // audio-only tail must not stretch it to the end of the mix.
                        double next=visual.Max(i=>i.Position+i.Length);
                        foreach(double pos in visual.Select(i=>i.Position).Distinct().OrderByDescending(x=>x)){
                            boundaries[pos]=next;next=pos;
                        }
                    }
                }
                if(Audio && lane.Any(i=>files[i.Path].Audio)) {
                    at=new AudioTrack(p,idx++,"REAPER · 声音 "+name);
                    p.Tracks.Add(at);at.Mute=muted;
                }
                foreach(var row in lane){
                    try {
                        var src=files[row.Path];
                        var start=At(p,origin+(row.Position-first));
                        string label=String.IsNullOrWhiteSpace(row.Name)?Path.GetFileName(row.Path):row.Name;
                        if(src.Linked && !src.Proxy && src.Video){
                            var clock=TimeSpan.FromSeconds(row.Offset+src.Base);
                            string timing=String.Format("{0:00}:{1:00}:{2:00}.{3:000}",(int)clock.TotalHours,clock.Minutes,clock.Seconds,clock.Milliseconds);
                            label=timing+" · "+(label.StartsWith("MSST · ") || label=="result.wav" || label=="result.mov" ?
                                Path.GetFileName(src.File.FilePath):label);
                        }
                        VideoEvent video=null;
                        if(src.Video){
                            var length=Fill?At(p,origin+(boundaries[row.Position]-first))-start:At(p,row.Length);
                            if(length.Nanos<=0)throw new InvalidOperationException("两个视频起点过近，请取消连续铺满。");
                            video=new VideoEvent(p,start,length,label);
                            vt.Events.Add(video);
                            video.AddTake(src.File.GetVideoStreamByIndex(0),true,label);
                            Setup(p,video,row,length,src.Base);
                            vc++;
                        }
                        if(Audio && src.Audio) {
                            var length=At(p,row.Length);
                            var sound=new AudioEvent(p,start,length,label);
                            at.Events.Add(sound);
                            sound.AddTake(src.Sound.GetAudioStreamByIndex(0),true,label);
                            Setup(p,sound,row,length,0);
                            sound.FadeIn.Gain=(float)Math.Min(row.Gain,1);
                            sound.FadeIn.Length=At(p,Math.Min(row.FadeIn,row.Length));
                            sound.FadeOut.Length=At(p,Math.Min(row.FadeOut,row.Length));
                            double pitch=row.Pitch;
                            if(!row.PreservePitch && Rate)pitch+=12*Math.Log(row.Speed,2);
                            sound.PitchSemis=(float)Math.Max(-24,Math.Min(24,pitch));
                            if(video!=null){
                                var pair=new TrackEventGroup(p);p.TrackEventGroups.Add(pair);pair.Add(video);pair.Add(sound);
                            }
                            ac++;
                        }
                    }catch(Exception ex) {
                        throw new InvalidOperationException(String.Format("第 {0} 轨 {1:0.###} 秒 · {2} · {3}",group.Key+1,
                            row.Position,Path.GetFileName(row.Path),Friendly(ex)),ex);
                    }
                }
                var part=new ReaperCopy();
                part.Items.AddRange(group.Where(i=>i.Midi && !i.Muted));
                if(part.Items.Count>0) {
                    Score score;
                    try{score=part.Rhythm(copy.ProjectTempo>0?copy.ProjectTempo:p.Ruler.BeatsPerMinute);}
                    catch(InvalidDataException ex){failed++;if(warning=="")warning=ex.Message;continue;}
                    score.Save("REAPER MIDI · "+name);
                    var clip=Timeline.Insert(p,score,At(p,origin+(part.First-first)),idx++);
                    clip.Selected=false;mc++;
                }
            }
            if(vc+ac+mc==0)throw new InvalidOperationException("未找到可粘贴的事件。"+warning);
            string result="视频 "+vc+" · 音频 "+ac+(mc>0?" · MIDI 参考轨 "+mc:"");
            if(files.Values.Any(x=>x!=null && x.Proxy))result+=" · 原片离线或不可读，使用 MSST 可用流";
            if(failed>0)return result+"。已跳过部分素材。"+warning;
            return result+(skipped>0?" · 跳过 "+skipped+" 个空块或未选流":"")+
                (Fill && vc>0?"。画面已铺满。":"。保留原长度。")+"Ctrl+Z 撤销。";
        }

        void Setup(Project p,TrackEvent ev,ReaperClip row,Timecode length,double sourceBase) {
            double rate=Rate?row.Speed:1;
            ev.PlaybackRate=rate;
            if(Math.Abs(ev.PlaybackRate-rate)>1e-6)throw new InvalidOperationException("来源速度超出 VEGAS 范围，请取消「继承速度」。");
            ev.ActiveTake.Offset=At(p,(row.Offset+sourceBase)/rate);
            ev.Loop=row.Loop;ev.Mute=row.Muted;
            ev.Length=length;
            ev.Selected=false;
        }
    }
}
