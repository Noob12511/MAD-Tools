using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using ScriptPortal.Vegas;

namespace QuickReplace {
    public static class Engine {
        static Timecode At(Project p,long n){return ProjectTimecode.FromNanos(p,n);}
        static bool Use(Pick flags,Pick option){return (flags&option)!=0;}

        public static void FromTimeline(Project project,Selection selection,Pick flags){
            selection.Check(project);
            Run(project,selection,flags,selection.Sources(),null);
        }
        public static void FromFile(Project project,Selection selection,Pick flags,string path){
            selection.Check(project);
            if(!File.Exists(path))throw new IOException("找不到所选文件。");
            if(String.Equals(path,project.FilePath,StringComparison.OrdinalIgnoreCase))throw new Exception("不能把当前工程用作自己的素材。");
            Run(project,selection,flags,new TrackEvent[0],path);
        }
        static void Run(Project p,Selection targets,Pick flags,TrackEvent[] donors,string path){
            using(var undo=new UndoBlock(p,"快速替换 · "+targets.Items.Length+" 个事件")){
                try{
                    Media file=path==null?null:Media.CreateInstance(p,path);
                    var temp=new List<TrackEvent>();
                    var sources=new Dictionary<bool,TrackEvent>();
                    foreach(var donor in donors)sources.Add(donor.IsVideo(),donor);
                    foreach(bool video in targets.Items.Select(e=>e.IsVideo()).Distinct()){
                        if(sources.ContainsKey(video))continue;
                        var refEvent=donors.FirstOrDefault();
                        var media=file??refEvent.ActiveTake.Media;
                        if(media==null||media.IsOffline()||!(video?media.HasVideo():media.HasAudio()))
                            throw new Exception("来源缺少可用的"+(video?"视频":"音频")+"流，未替换任何事件。");
                        var target=targets.Items.First(e=>e.IsVideo()==video);
                        var start=p.Length+ProjectTimecode.FromFrames(p,2);
                        string name=Path.GetFileNameWithoutExtension(media.FilePath);
                        TrackEvent d=video?(TrackEvent)new VideoEvent(p,start,target.Length,name):new AudioEvent(p,start,target.Length,name);
                        target.Track.Events.Add(d);
                        var s=video?(MediaStream)media.GetVideoStreamByIndex(0):media.GetAudioStreamByIndex(0);
                        var take=d.AddTake(s,true,Path.GetFileName(media.FilePath));
                        if(refEvent!=null){d.PlaybackRate=refEvent.PlaybackRate;take.Offset=refEvent.ActiveTake.Offset;d.Loop=refEvent.Loop;}
                        temp.Add(d);sources.Add(video,d);
                    }
                    foreach(var d in sources.Values)if(!d.IsValid()||d.ActiveTake.MediaStream.IsOffline)
                        throw new Exception("来源媒体离线，请检查素材。");
                    var results=new List<TrackEvent>();
                    foreach(var target in targets.Items){
                        var donor=sources[target.IsVideo()];
                        results.Add(ReplaceOne(p,target,donor,flags));
                    }
                    foreach(var t in temp)t.Track.Events.Remove(t);
                    foreach(var e in donors)e.Selected=false;
                    foreach(var e in results)e.Selected=true;
                }catch{undo.Cancel=true;throw;}
            }
        }
        static int Effects(TrackEvent e){
            return e.IsVideo()?((VideoEvent)e).Effects.Count:((AudioEvent)e).Effects.Count;
        }
        static TrackEvent ReplaceOne(Project p,TrackEvent old,TrackEvent donor,Pick flags){
            var track=old.Track;var start=old.Start;var length=old.Length;
            bool native=Use(flags,Pick.FX);
            var basis=native?donor:old;
            var src=donor.ActiveTake;
            var rate=Use(flags,Pick.Rate)?donor.PlaybackRate:old.PlaybackRate;
            var offsetFrom=Use(flags,Pick.Offset)?donor:old;
            // VEGAS take offset is in event time. Retain the requested source frame
            // independently of the selected playback rate.
            long offset=checked((long)Math.Round(offsetFrom.ActiveTake.Offset.Nanos*offsetFrom.PlaybackRate/rate));
            var e=basis.Copy(track,start);
            e.Locked=false;
            if(e.IsGrouped)e.Group.Remove(e);
            if(!native){
                var previous=e.ActiveTake;
                e.AddTake(src.MediaStream,true,src.Name);
                if(!e.Takes.Remove(previous)||e.ActiveTake==null||e.ActiveTake.Media!=src.Media)throw new Exception("无法更新活动 Take。");
            }
            if(Math.Abs(e.PlaybackRate-rate)>1e-8)e.PlaybackRate=rate;
            if(Math.Abs(e.PlaybackRate-rate)>1e-6)throw new Exception("VEGAS 不支持目标播放速率。");
            if(e.Length.Nanos!=length.Nanos)e.Length=length;
            if(e.ActiveTake.Offset.Nanos!=offset)e.ActiveTake.Offset=At(p,offset);
            e.Name=(Use(flags,Pick.Label)?donor:old).Name;
            e.ActiveTake.Name=(Use(flags,Pick.Label)?src:old.ActiveTake).Name;
            e.Mute=(Use(flags,Pick.Mute)?donor:old).Mute;
            e.Loop=(Use(flags,Pick.Loop)?donor:old).Loop;
            var snap=(Use(flags,Pick.Snap)?donor:old).SnapOffset;
            e.SnapOffset=At(p,Math.Min(snap.Nanos,length.Nanos));
            FadeFrom(p,e.FadeIn,(Use(flags,Pick.FadeIn)?donor:old).FadeIn,length);
            FadeFrom(p,e.FadeOut,(Use(flags,Pick.FadeOut)?donor:old).FadeOut,length);
            var gain=Use(flags,Pick.Gain)?donor:old;
            e.FadeIn.Gain=gain.FadeIn.Gain;e.FadeOut.Gain=gain.FadeOut.Gain;
            if(e.IsVideo())Video(p,(VideoEvent)e,(VideoEvent)old,(VideoEvent)donor,flags,native);
            else Audio((AudioEvent)e,(AudioEvent)old,(AudioEvent)donor,flags,native);
            if(Effects(e)!=Effects(basis))throw new Exception("事件特效数量不一致，已取消。");
            if(old.IsGrouped)old.Group.Add(e);
            if(!track.Events.Remove(old)||!e.IsValid()||e.Start.Nanos!=start.Nanos||e.Length.Nanos!=length.Nanos||
                e.ActiveTake.Media!=src.Media)throw new Exception("事件位置、长度或素材校验失败。");
            return e;
        }
        static void FadeFrom(Project p,Fade dst,Fade src,Timecode length){
            long n=Math.Min(src.Length.Nanos,length.Nanos);
            if(dst.Length.Nanos!=n)dst.Length=At(p,n);
            if(dst.Curve!=src.Curve)dst.Curve=src.Curve;
            if(dst.ReciprocalCurve!=src.ReciprocalCurve)dst.ReciprocalCurve=src.ReciprocalCurve;
        }
        static void Video(Project p,VideoEvent e,VideoEvent old,VideoEvent d,Pick f,bool native){
            e.MaintainAspectRatio=(Use(f,Pick.Aspect)?d:old).MaintainAspectRatio;
            e.ReduceInterlace=(Use(f,Pick.Interlace)?d:old).ReduceInterlace;
            e.ResampleMode=(Use(f,Pick.Resample)?d:old).ResampleMode;
            e.UnderSampleRate=(Use(f,Pick.Undersample)?d:old).UnderSampleRate;
            if(native!=Use(f,Pick.Motion))Motion(p,e,Use(f,Pick.Motion)?d:old);
            if(native!=Use(f,Pick.Velocity)){
                var from=(Use(f,Pick.Velocity)?d:old).Envelopes.FindByType(EnvelopeType.Velocity);
                var existing=e.Envelopes.FindByType(EnvelopeType.Velocity);
                if(existing!=null)e.Envelopes.Remove(existing);
                if(from!=null){
                    var env=new Envelope(EnvelopeType.Velocity);e.Envelopes.Add(env);
                    foreach(EnvelopePoint pt in from.Points){
                        if(pt.X.Nanos==0){env.Points[0].Y=pt.Y;env.Points[0].Curve=pt.Curve;}
                        else env.Points.Add(new EnvelopePoint(pt.X,pt.Y,pt.Curve));
                    }
                }
            }
        }
        static void Motion(Project p,VideoEvent e,VideoEvent from){
            var original=(VideoStream)from.ActiveTake.MediaStream;
            var media=(VideoStream)e.ActiveTake.MediaStream;
            double sx=(double)media.Width/Math.Max(1,original.Width),sy=(double)media.Height/Math.Max(1,original.Height);
            var keys=e.VideoMotion.Keyframes;keys.Clear();
            e.VideoMotion.ScaleToFill=from.VideoMotion.ScaleToFill;
            foreach(VideoMotionKeyframe k in from.VideoMotion.Keyframes){
                VideoMotionKeyframe q;
                if(k.Position.Nanos==0&&keys.Count>0)q=keys[0];
                else{q=new VideoMotionKeyframe(p,k.Position);keys.Add(q);}
                // Bounds contains the rotated corners. The setter expects an
                // axis-aligned box and computes the rotation separately.
                var center=k.Center;
                double c=Math.Cos(k.Rotation),s=Math.Sin(k.Rotation); // Pan/Crop angles are measured in raw media pixels.
                Func<VideoMotionVertex,VideoMotionVertex> flat=v=>{
                    double x=v.X-center.X,y=v.Y-center.Y;
                    return new VideoMotionVertex((float)((center.X+c*x+s*y)*sx),(float)((center.Y-s*x+c*y)*sy));
                };
                q.Rotation=0;
                q.Bounds=new VideoMotionBounds(flat(k.TopLeft),flat(k.TopRight),flat(k.BottomRight),flat(k.BottomLeft));
                q.Center=new VideoMotionVertex((float)(center.X*sx),(float)(center.Y*sy));
                q.Rotation=k.Rotation;q.Type=k.Type;q.Smoothness=k.Smoothness;
            }
        }
        static void Audio(AudioEvent e,AudioEvent old,AudioEvent d,Pick f,bool native){
            var method=Use(f,Pick.Method)?d:old;var pitch=Use(f,Pick.Pitch)?d:old;
            if(e.Method!=method.Method)e.Method=method.Method;
            if(e.Method==TimeStretchPitchShift.Classic&&e.ClassicAttribute!=method.ClassicAttribute)e.ClassicAttribute=method.ClassicAttribute;
            if(e.Method==TimeStretchPitchShift.Elastique&&e.ElastiqueAttribute!=method.ElastiqueAttribute)e.ElastiqueAttribute=method.ElastiqueAttribute;
            if(e.PitchSemis!=pitch.PitchSemis)e.PitchSemis=pitch.PitchSemis;
            if(e.PitchLock!=pitch.PitchLock)e.PitchLock=pitch.PitchLock;
            if(e.Method==TimeStretchPitchShift.Elastique&&pitch.Method==TimeStretchPitchShift.Elastique&&
                e.ElastiqueAttribute==ElastiqueStretchAttributes.Pro&&pitch.ElastiqueAttribute==ElastiqueStretchAttributes.Pro&&native!=Use(f,Pick.Pitch)){
                e.FormantLock=pitch.FormantLock;if(!pitch.FormantLock)e.FormantShift=pitch.FormantShift;
            }
            var norm=Use(f,Pick.Normal)?d:old;
            if(native!=Use(f,Pick.Normal))e.SetNormalize(norm.Normalize,norm.NormalizeGain);
            e.InvertPhase=(Use(f,Pick.Phase)?d:old).InvertPhase;
            var ch=Use(f,Pick.Channels)?d:old;
            if(((AudioStream)e.ActiveTake.MediaStream).Channels>2&&ch.ActiveTake.AudioChannelCount>0)
                e.ActiveTake.SetAudioChannels(ch.ActiveTake.FirstAudioChannelIndex,ch.ActiveTake.AudioChannelCount);
            if(e.Channels!=ch.Channels)e.Channels=ch.Channels;
        }
    }
}
