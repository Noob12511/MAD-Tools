using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Forms;
using ScriptPortal.Vegas;
namespace OtmTimeline {
 internal sealed class SeasonLink:IDisposable {
    readonly Vegas host;
    readonly HelperWindow window;
    readonly Project project;
    readonly TrackEvent[] refs;
    readonly VideoEvent source;
    readonly string fromFile;
    readonly int stretch,frames;
    readonly long origin;
    readonly double fps;
    readonly int grid;
    readonly string[] stamp;
    readonly DeskHost desk;
    volatile bool closed;
    public string Url {get{return desk.Url;}}
    static long Frame(TrackEvent e,bool end){
        return (long)Math.Round((end?e.End:e.Start).ToMilliseconds()*.001*e.Project.Video.FrameRate,MidpointRounding.AwayFromZero);
    }
    static string Stamp(TrackEvent e){
        return String.Join("|",new object[]{e.Start.Nanos,e.Length.Nanos,e.PlaybackRate,e.Loop,e.ActiveTake.Index,e.ActiveTake.MediaPath,e.ActiveTake.Offset.Nanos});
    }
    public SeasonLink(Vegas vegas,HelperWindow ui,IEnumerable<TrackEvent> clips,VideoEvent video,int part,int flip,int fit):this(vegas,ui,clips,video,part,flip,fit,null){}
    public SeasonLink(Vegas vegas,HelperWindow ui,IEnumerable<TrackEvent> clips,VideoEvent video,int part,int flip,int fit,string file){
        fromFile=file;
        host=vegas;window=ui;project=host.Project;source=video;refs=clips.OrderBy(r=>r.Start.Nanos).ToArray();stretch=fit;
        if(refs.Length==0||refs.Any(e=>!e.IsValid()||!Timeline.IsReference(e)||!e.Track.Equals(refs[0].Track)))
            throw new Exception("请先选择同一轨上的 MIDI 参考块。");
        if(file==null?(source==null||!source.IsValid()||source.ActiveTake==null||!File.Exists(source.ActiveTake.MediaPath)):!File.Exists(file))throw new Exception("请选择一个有本地文件的视频或图片事件。");
        stamp=refs.Concat(new TrackEvent[]{source}.Where(z=>z!=null)).Select(Stamp).ToArray();
        fps=project.Video.FrameRate;grid=fps<=30.001?30:60;
        origin=Frame(refs[0],false);frames=checked((int)(refs.Max(r=>Frame(r,true))-origin));
        if(frames<=0||frames>108000)throw new Exception("请选择 1 至 108000 帧的 MIDI 范围。");
        var beats=new SortedSet<int>();
        foreach(var e in refs){
            var score=Score.Read(e.ActiveTake.MediaPath);
            foreach(double pos in score.Attacks(e.ActiveTake.Offset.ToMilliseconds()*.001,e.Length.ToMilliseconds()*.001,e.PlaybackRate,e.Loop,part)){
                int n=(int)(Math.Round((e.Start.ToMilliseconds()*.001+pos)*fps,MidpointRounding.AwayFromZero)-origin);
                if(n>=0&&n<frames)beats.Add(n);
            }
        }
        if(beats.Count==0||beats.Count>50000)throw new Exception("所选声部范围没有起音，或超过 5 万个切点。");
        string parent=String.IsNullOrEmpty(project.FilePath)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"OtmHelper"):Path.GetDirectoryName(project.FilePath);
        string key=(file??"")+"\n"+String.Join("\n",stamp)+"\n"+fps+"|"+part;
        string hash;
        using(var sha=System.Security.Cryptography.SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key)),0,10).Replace("-","");
        string dir=Path.Combine(parent,"四季动效台",hash);
        desk=new DeskHost(dir,frames,Receive);
        desk.Meta=DeskHost.Json().Serialize(new{fps,grid,frames,beats=beats.ToArray(),flip,fit,name=Path.GetFileName(file??source.ActiveTake.MediaPath),fromFile=file!=null,
            hasVelocity=source!=null&&source.Envelopes.FindByType(EnvelopeType.Velocity)!=null,pan=source==null?1:source.VideoMotion.Keyframes.Count,fx=source==null?0:source.Effects.Count});
    }
    public async void Launch(bool show=true){
        try{
            var t=source==null?null:source.ActiveTake;string path=fromFile??t.MediaPath;
            double rate=source==null?1:source.PlaybackRate,len=source==null?0:source.Length.ToMilliseconds()*.001,offset=t==null?0:t.Offset.ToMilliseconds()*.001*rate;
            bool loop=source!=null&&source.Loop,image=new[]{".jpg",".jpeg",".png",".bmp",".webp",".tiff",".tif",".tga",".psd"}.Contains(Path.GetExtension(path).ToLowerInvariant());
            if(fromFile!=null&&image)len=1;
            if(len<0||len>600)throw new Exception("视频取样请控制在 10 分钟内。");
            string exe=Environment.GetEnvironmentVariable("MAD_FFMPEG");
            if(!File.Exists(exe))exe=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"FFmpeg","ffmpeg.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"FFmpeg","bin","ffmpeg.exe")}.FirstOrDefault(File.Exists);
            if(!File.Exists(exe))exe=ReaperAudio.GetFFmpeg();
            if(!File.Exists(exe))throw new Exception("需要 FFmpeg 读取视频选段。");
            window.Status("");
            await Task.Run(()=>desk.ConvertClip(exe,path,offset,len,rate,grid,image,loop));
            if(closed)return;
            desk.Start();
            if(show)Process.Start(new ProcessStartInfo(desk.Url){UseShellExecute=true});
        }catch(Exception ex){if(!closed){window.Status("四季动效台 · "+ex.GetBaseException().Message);Dispose();}}
    }
    string Receive(DeskPlan p,string dir){
        if(closed||window.IsDisposed)throw new Exception("面板已关闭。");
        return (string)window.Invoke(new Func<string>(delegate{
            if(closed||!object.ReferenceEquals(host.Project,project)||Math.Abs(project.Video.FrameRate-fps)>0.000001||host.Transport.IsPlaying)
                throw new Exception("请停止播放并确认工程未切换。");
            var events=refs.Concat(new TrackEvent[]{source}.Where(z=>z!=null)).ToArray();
            if(events.Any(e=>!e.IsValid()||e.ActiveTake==null)||!events.Select(Stamp).SequenceEqual(stamp))
                throw new Exception("参考块或采样事件已经改变，请从 VEGAS 重新打开。");
            var fx=new NativeFx(host,p);Timeline.Edit(project,"四季动效台 · 逐音回传",()=>Apply(p,dir,fx));
            host.UpdateUI();string msg="已在 MIDI 下方新建 "+(p.cuts.Length-1)+" 个"+(p.png?"透明序列":"原素材")+"事件。";
            return msg+fx.Report();
        }));
    }
    void Apply(DeskPlan p,string dir,NativeFx fx){
        VideoStream external=source==null?Media.CreateInstance(project,fromFile).GetVideoStreamByIndex(0):null;
        var tr=new VideoTrack(project,refs[0].Track.Index+1,"四季 · "+(p.png?"透明 · ":"")+(source==null?Path.GetFileName(fromFile):source.ActiveTake.Name));
        project.Tracks.Add(tr);
        VideoStream stream=null;
        if(p.png){
            string file=Path.Combine(dir,"Eiki_0000000.png");
            var media=frames==1?Media.CreateInstance(project,file):project.MediaPool.AddImageSequence(file,frames,fps);
            stream=media.GetVideoStreamByIndex(0);stream.AlphaChannel=VideoAlphaType.Straight;
        }
        for(int i=0;i<p.cuts.Length-1;i++){
            int lo=p.cuts[i],hi=p.cuts[i+1];
            var start=ProjectTimecode.FromFrames(project,origin+lo);
            var len=ProjectTimecode.FromFrames(project,origin+hi)-start;
            VideoEvent ev;
            if(source==null){
                ev=new VideoEvent(project,start,len,"四季");tr.Events.Add(ev);ev.AddTake(external,true,Path.GetFileName(fromFile));ev.Loop=false;
            }else ev=(VideoEvent)source.Copy(tr,start);
            if(source!=null&&ev.Effects.Count!=source.Effects.Count)throw new Exception("未能复制全部事件 FX，已回退。");
            ev.Locked=false;ev.Selected=false;ev.Mute=false;
            if(p.png){
                var envelope=ev.Envelopes.FindByType(EnvelopeType.Velocity);
                if(envelope!=null)ev.Envelopes.Remove(envelope);
                ev.PlaybackRate=1;ev.Loop=false;ev.Length=len;
                var take=ev.AddTake(stream,true,"四季 · "+(i+1));
                take.Offset=ProjectTimecode.FromFrames(project,lo);
            }else{
                double time=len.ToMilliseconds()*.001;
                var v=(source??ev).Envelopes.FindByType(EnvelopeType.Velocity);
                if(v!=null&&(p.start>1e-6||Math.Abs(p.speed-1)>1e-6))throw new Exception("源事件已有速度包络。请保持网页原起点与 1 倍速度。");
                double factor=p.speed*(1+(p.span/time-1)*stretch/100.0);
                int direction=p.dir[i];
                if(v!=null&&direction!=1)throw new Exception("源已有速度包络，无法叠加反向或前置停帧。请先取消反向并对齐首音。");
                double startAt=direction==1?p.start:p.last;
                if(startAt>1e-7)ev.ActiveTake.Offset=ev.ActiveTake.Offset+ProjectTimecode.FromMilliseconds(project,1000*startAt);
                if(!Timeline.FitSample(source??ev,ev,len,0,factor))throw new Exception("变速超过 VEGAS 范围，请调低拉伸或用透明模式。");
                int held=Math.Max(1,(int)Math.Ceiling(p.span*p.speed/factor*fps-1e-6));
                if((held<hi-lo||direction!=1)&&v==null){
                    var env=ev.Envelopes.FindByType(EnvelopeType.Velocity);
                    if(env==null){env=new Envelope(EnvelopeType.Velocity);ev.Envelopes.Add(env);}
                    if(direction<0){
                        if(env.Points[0].Y>1)throw new Exception("反向速度超过 VEGAS 范围，请降低速度。");
                        env.Points[0].Y=-env.Points[0].Y;
                    }
                    if(direction==0||held<=1)env.Points[0].Y=0;
                    else if(held<hi-lo){
                        var y=env.Points[0].Y;
                        if(held>2)env.Points.Add(new EnvelopePoint(ProjectTimecode.FromFrames(project,held-2),y,CurveType.Linear));
                        env.Points.Add(new EnvelopePoint(ProjectTimecode.FromFrames(project,held-1),0,CurveType.Linear));
                    }
                }
                fx.Apply(ev,lo,hi);
            }
            ev.Length=len;
        }
    }
    public void Dispose(){closed=true;desk.Dispose();}
 }
}
