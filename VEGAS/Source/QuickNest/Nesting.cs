using System;
using System.IO;
using System.Linq;
using ScriptPortal.Vegas;

namespace QuickNest {
    public static class Nesting {
        static Timecode At(Project p,long n){return ProjectTimecode.FromNanos(p,n);}
        static bool Animated(TrackMotion m){
            return m!=null&&((m.HasMotionData&&m.MotionKeyframes.Count>1)||
                (m.HasGlowData&&m.GlowKeyframes.Count>1)||(m.HasShadowData&&m.ShadowKeyframes.Count>1));
        }
        static bool NeedsClock(Track t){
            // Event FX use local time. Track motion, envelopes, track FX and
            // custom compositors may sample absolute project time.
            try{
                if(t.Envelopes.Cast<Envelope>().Any(env=>env.Points.Count>1))return true;
                foreach(Effect fx in t.Effects){
                    if(!fx.IsOFX){if(t.IsVideo()||fx.Keyframes.Count>1)return true;continue;}
                    if(fx.OFXEffect.Parameters.Cast<OFXParameter>().Any(a=>a.CanAnimate&&a.IsAnimated))return true;
                }
                var v=t as VideoTrack;
                return v!=null&&(v.CompositeMode==CompositeMode.Custom||Animated(v.TrackMotion)||
                    v.IsCompositingParent&&(v.ParentCompositeMode==CompositeMode.Custom||Animated(v.ParentTrackMotion)));
            }catch{return true;}
        }
        static long BuildChild(Project child,Plan plan){
            plan.Verify(child,false);
            bool clock=false;
            using(var u=new UndoBlock(child,"提取嵌套序列")){
                try{
                    for(int n=plan.Lanes.Length-1;n>=0;n--){
                        var l=plan.Lanes[n];
                        if(!l.Keep){child.Tracks.RemoveAt(n);continue;}
                        var t=child.Tracks[n];
                        for(int i=l.Items.Length-1;i>=0;i--)if(!l.Items[i].Move)t.Events.RemoveAt(i);
                    }
                    int ix=0;
                    foreach(var l in plan.Lanes.Where(l=>l.Keep)){
                        var t=child.Tracks[ix++];
                        if(l.Video&&((VideoTrack)t).CompositeNestingLevel!=l.Level)
                            throw new Exception("子工程合成层级校验失败。");
                        if(t.Events.Count!=l.Items.Count(e=>e.Move))throw new Exception("子工程事件数量校验失败。");
                        if(plan.Start>0&&NeedsClock(t))clock=true;
                    }
                    // An offset in the parent preserves earlier interpolation,
                    // even if the first visible frame lies between two keys.
                    foreach(Track t in child.Tracks){
                        t.Selected=false;
                        foreach(var e in t.Events.Cast<TrackEvent>().ToArray()){
                            if(!clock&&plan.Start!=0)e.Start=At(child,e.Start.Nanos-plan.Start);
                            e.Selected=false;
                        }
                    }
                    // Output processing belongs to the parent. Reapplying it
                    // in the nested project would process the same pixels twice.
                    if(child.VideoBus.Effects.Count>0)child.VideoBus.Effects.Clear();
                    if(child.VideoBus.Envelopes.Count>0)child.VideoBus.Envelopes.Clear();
                    if(child.MasterBus.Effects.Count>0)child.MasterBus.Effects.Clear();
                    if(child.MasterBus.Envelopes.Count>0)child.MasterBus.Envelopes.Clear();
                    child.Markers.Clear();child.Regions.Clear();child.CommandMarkers.Clear();
                    child.MediaPool.RemoveUnusedMedia();
                }catch{u.Cancel=true;throw;}
            }
            return clock?plan.Start:0;
        }
        static long SaveChild(Plan plan,string target){
            Directory.CreateDirectory(plan.Folder);
            string tmp=Path.Combine(plan.Folder,"qn"+Guid.NewGuid().ToString("N").Substring(0,10)+".veg");
            if(File.Exists(tmp))throw new IOException("临时工程路径已占用。");
            long offset;
            using(var c=plan.Project.CloneProject(null))
            using(c.CreateBackgroundProjectActiveState()){
                offset=BuildChild(c,plan);
                if(!c.SaveProject(tmp)||!File.Exists(tmp)||new FileInfo(tmp).Length==0)
                    throw new IOException("嵌套工程写入失败。");
            }
            File.Move(tmp,target);
            return offset;
        }
        static int InsertIndex(Plan plan,int before){
            return plan.Lanes.Count(l=>l.Index<before&&!l.Drop);
        }
        static TrackEvent Place(Project p,Plan plan,Media source,string name,int index,bool video,long offset){
            Track t;
            TrackEvent e;
            MediaStream stream;
            var start=At(p,plan.Start);var length=At(p,plan.End-plan.Start);
            if(video){
                t=new VideoTrack(p,index,name);
                e=new VideoEvent(p,start,length,name);
                stream=source.GetVideoStreamByIndex(0);
            }else{
                t=new AudioTrack(p,index,name);
                e=new AudioEvent(p,start,length,name);
                stream=source.GetAudioStreamByIndex(0);
            }
            if(stream==null||stream.IsOffline)throw new Exception("无法读取嵌套工程中的"+(video?"视频":"音频")+"流。");
            p.Tracks.Add(t);
            if(t.Effects.Count>0)t.Effects.Clear();
            if(video){
                var v=(VideoTrack)t;
                if(v.CompositeNestingLevel!=0)v.CompositeNestingLevel=0;
                if(v.CompositeMode!=CompositeMode.SrcAlpha)v.CompositeMode=CompositeMode.SrcAlpha;
                v.CompositeLevel=1;
            }else{
                var a=(AudioTrack)t;a.Volume=1;a.PanX=0;
            }
            t.Mute=false;
            if(plan.Lanes.Any(l=>l.Drop&&l.Video==video&&l.Solo))t.Solo=true;
            t.Events.Add(e);
            var take=e.AddTake(stream,true,name);
            if(offset!=0)take.Offset=At(p,offset);
            e.Loop=false;e.Selected=true;t.Selected=true;
            if(e.Start.Nanos!=plan.Start||e.Length.Nanos!=plan.End-plan.Start||
                Math.Abs(take.Offset.Nanos-offset)>100)throw new Exception("嵌套事件时间校验失败。");
            return e;
        }
        static void Replace(Project p,Plan plan,string target,long offset){
            var name=Path.GetFileNameWithoutExtension(target);
            using(var u=new UndoBlock(p,"快速嵌套 · "+name)){
                try{
                    var source=Media.CreateInstance(p,target);
                    if(source==null||source.IsOffline()||plan.VideoIndex>=0&&!source.HasVideo()||plan.AudioIndex>=0&&!source.HasAudio())
                        throw new Exception("VEGAS 无法读取嵌套工程所需的媒体流。");
                    for(int n=plan.Lanes.Length-1;n>=0;n--){
                        var l=plan.Lanes[n];
                        if(l.Drop){p.Tracks.RemoveAt(n);continue;}
                        if(!l.HasSelection)continue;
                        var t=p.Tracks[n];
                        for(int i=l.Items.Length-1;i>=0;i--)if(l.Items[i].Move)t.Events.RemoveAt(i);
                    }
                    int vi=plan.VideoIndex,ai=plan.AudioIndex;
                    TrackEvent video=null,audio=null;
                    if(vi>=0)video=Place(p,plan,source,name,InsertIndex(plan,vi),true,offset);
                    if(ai>=0)audio=Place(p,plan,source,name,InsertIndex(plan,ai)+(vi>=0&&vi<ai?1:0),false,offset);
                    if(video!=null&&audio!=null){
                        var group=new TrackEventGroup(p);p.TrackEventGroups.Add(group);group.Add(video);group.Add(audio);
                    }
                    int j=0;
                    foreach(var t in p.Tracks.Cast<Track>()){
                        if(video!=null&&t==video.Track||audio!=null&&t==audio.Track)continue;
                        while(j<plan.Lanes.Length&&plan.Lanes[j].Drop)j++;
                        if(j>=plan.Lanes.Length)throw new Exception("原轨道数量校验失败。");
                        var l=plan.Lanes[j++];
                        if(l.Video!=t.IsVideo()||l.Items.Count(a=>!a.Move)!=t.Events.Count||
                            l.Video&&((VideoTrack)t).CompositeNestingLevel!=l.Level)
                            throw new Exception("未选轨道的合成层级或内容发生变化，已取消替换。");
                    }
                }catch{u.Cancel=true;throw;}
            }
        }
        public static string Create(Vegas host,Plan plan,string name){
            string target=plan.Target(name);
            plan.Verify(host.Project,true);
            long offset=SaveChild(plan,target);
            try{
                plan.Verify(host.Project,true);
                Replace(host.Project,plan,target,offset);
            }catch(Exception ex){
                throw new Exception(ex.Message+"\n子工程已保留在\n"+target,ex);
            }
            return target;
        }
    }
}
