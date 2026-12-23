using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using ScriptPortal.Vegas;

namespace QuickReplace {
    [Flags] public enum Pick {
        FX=1, Offset=2, Rate=4, Loop=8, Mute=16, Label=32, Snap=64, Gain=128, FadeIn=256, FadeOut=512,
        Motion=1024, Velocity=2048, Aspect=4096, Resample=8192, Interlace=16384, Undersample=32768,
        Pitch=65536, Method=131072, Normal=262144, Channels=524288, Phase=1048576, All=2097151
    }
    public static class Settings {
        static readonly string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VegasQuickReplace");
        static readonly string file=Path.Combine(dir,"options.txt");
        public static Pick Load(){
            int flags;
            try{if(File.Exists(file)&&int.TryParse(File.ReadAllText(file),out flags)&&flags>=0&&flags<=(int)Pick.All)return (Pick)flags;}catch{}
            return Pick.All;
        }
        public static void Save(Pick options){
            Directory.CreateDirectory(dir);
            var temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
            File.WriteAllText(temp,((int)options).ToString());
            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
        }
    }
    public sealed class Selection {
        static readonly System.Reflection.PropertyInfo Adjustment = typeof(TrackEvent).GetProperty("IsAdjustmentEvent");
        static bool MadIsAdjustment(TrackEvent item){
            return Adjustment!=null && (bool)Adjustment.GetValue(item,null);
        }
        public readonly Project Project;
        internal readonly TrackEvent[] Items;
        readonly long[] starts,lengths;
        readonly HashSet<TrackEvent> targets;
        public readonly int Videos,Audios;
        public static IEnumerable<TrackEvent> Selected(Project p){
            return p.Tracks.Cast<Track>().SelectMany(t=>t.Events.Cast<TrackEvent>()).Where(e=>e.Selected);
        }
        public Selection(Project p){
            Project=p;Items=Selected(p).ToArray();
            if(Items.Length==0)throw new Exception("先在时间轴上选中要换掉的事件，可跨轨多选。");
            if(Items.Any(e=>e.Locked||MadIsAdjustment(e)||e.ActiveTake==null))
                throw new Exception("目标中有锁定、调整或空白事件，请解锁或取消选择这些事件。");
            targets=new HashSet<TrackEvent>(Items);
            if(targets.Count!=Items.Length)throw new Exception("无法区分目标事件，请重新选择。");
            starts=Items.Select(e=>e.Start.Nanos).ToArray();
            lengths=Items.Select(e=>e.Length.Nanos).ToArray();
            Videos=Items.Count(e=>e.IsVideo());Audios=Items.Length-Videos;
        }
        public void Check(Project p){
            if(!Object.ReferenceEquals(p,Project))throw new Exception("当前工程已切换，请重新选取目标。");
            for(int i=0;i<Items.Length;i++){
                var e=Items[i];
                if(!e.IsValid()||!targets.Contains(e)||e.Start.Nanos!=starts[i]||e.Length.Nanos!=lengths[i]||
                    e.Locked||e.ActiveTake==null)throw new Exception("目标事件已更改，请重新选取目标。");
            }
        }
        public bool IsTarget(TrackEvent e){return targets.Contains(e);}
        public TrackEvent[] Sources(){
            var candidates=Selected(Project).Where(e=>!IsTarget(e)&&e.ActiveTake!=null&&!MadIsAdjustment(e)).ToArray();
            TrackEvent[] v=candidates.Where(e=>e.IsVideo()).ToArray(),a=candidates.Where(e=>e.IsAudio()).ToArray();
            if(Videos>0&&v.Length>1||Audios>0&&a.Length>1)
                throw new Exception("请只选一个新来源，每种类型最多一块。");
            var list=new List<TrackEvent>();
            if(Videos>0&&v.Length==1)list.Add(v[0]);
            if(Audios>0&&a.Length==1)list.Add(a[0]);
            if(list.Count==0)throw new Exception("目标已记住。请在时间轴点选另一块同类型素材。");
            if(Videos>0&&v.Length==0&&!list[0].ActiveTake.Media.HasVideo()||
               Audios>0&&a.Length==0&&!list[0].ActiveTake.Media.HasAudio())
                throw new Exception("目标包含音频和视频，请同时选择对应的音视频来源。");
            return list.ToArray();
        }
    }
}
