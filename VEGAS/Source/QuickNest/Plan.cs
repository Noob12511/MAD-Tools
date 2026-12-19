using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ScriptPortal.Vegas;

namespace QuickNest {
    internal sealed class EventInfo {
        public long Start,Length;
        public bool Move;
        public EventInfo(TrackEvent e){
            Start=e.Start.Nanos;Length=e.Length.Nanos;Move=e.Selected;
        }
    }
    internal sealed class Lane {
        public int Index,Parent=-1,Level;
        public bool Video,Keep,Drop,HasSelection,Solo;
        public EventInfo[] Items;
        public string Name;
        public Lane(Track t,int n){
            Name=t.Name;Index=n;Video=t.IsVideo();Solo=t.Solo;
            if(Video)Level=((VideoTrack)t).CompositeNestingLevel;
            Items=t.Events.Cast<TrackEvent>().Select(e=>new EventInfo(e)).ToArray();
            Keep=HasSelection=Items.Any(e=>e.Move);
        }
    }
    public sealed class Plan {
        internal readonly Project Project;
        internal readonly Lane[] Lanes;
        internal readonly string Source;
        internal int VideoIndex=-1,AudioIndex=-1;
        internal long Start=long.MaxValue,End=long.MinValue;
        public readonly string Folder;
        public static Plan Capture(Project project){return new Plan(project);}
        Plan(Project project){
            Project=project;Source=project.FilePath;
            if(project.IsUntitled||String.IsNullOrEmpty(Source)||!Path.IsPathRooted(Source))
                throw new Exception("请先保存当前工程，嵌套序列会放在它旁边的「嵌套序列」文件夹里。");
            Folder=Path.Combine(Path.GetDirectoryName(Source),"嵌套序列");
            Lanes=project.Tracks.Cast<Track>().Select((t,i)=>new Lane(t,i)).ToArray();
            var last=new List<int>();
            foreach(var lane in Lanes){
                if(lane.Video){
                    if(lane.Level>last.Count)throw new Exception("无法确定视频轨的合成层级。请检查第 "+(lane.Index+1)+" 轨。");
                    if(lane.Level>0)lane.Parent=last[lane.Level-1];
                    if(last.Count>lane.Level)last.RemoveRange(lane.Level,last.Count-lane.Level);
                    last.Add(lane.Index);
                }
                if(!lane.HasSelection)continue;
                for(int i=0;i<lane.Items.Length;i++){
                    var e=lane.Items[i];if(!e.Move)continue;
                    if(project.Tracks[lane.Index].Events[i].Locked)
                        throw new Exception("选区里有锁定事件，请先解锁，或将它从选区中移除。");
                    Start=Math.Min(Start,e.Start);End=Math.Max(End,e.Start+e.Length);
                }
                if(!lane.Video){if(AudioIndex<0)AudioIndex=lane.Index;continue;}
                // A compositing parent may be empty, yet its motion, plug-ins and
                // composite mode still participate in the selected child's output.
                int root=lane.Index;
                while(Lanes[root].Parent>=0){
                    root=Lanes[root].Parent;Lanes[root].Keep=true;
                }
                if(VideoIndex<0)VideoIndex=root;
            }
            if(Start>=End)throw new Exception("请先选中要嵌套的视频或音频事件。可跨轨多选。");
            // Keep an original parent if unselected material still depends on it.
            foreach(var lane in Lanes)lane.Drop=lane.Keep&&lane.Items.All(e=>e.Move);
            for(int i=Lanes.Length-1;i>=0;i--){
                Lane l=Lanes[i];
                if(l.Parent>=0&&!l.Drop)Lanes[l.Parent].Drop=false;
            }
        }
        internal void Verify(Project p,bool selection){
            if(p.Tracks.Count!=Lanes.Length||selection&&!String.Equals(Source,p.FilePath,StringComparison.OrdinalIgnoreCase))throw Changed();
            foreach(var l in Lanes){
                var t=p.Tracks[l.Index];
                if(t.IsVideo()!=l.Video||t.Events.Count!=l.Items.Length||(l.Video&&((VideoTrack)t).CompositeNestingLevel!=l.Level))throw Changed();
                for(int i=0;i<l.Items.Length;i++){
                    var e=t.Events[i];var info=l.Items[i];
                    if(e.Start.Nanos!=info.Start||e.Length.Nanos!=info.Length||selection&&(info.Move!=e.Selected||info.Move&&e.Locked))throw Changed();
                }
            }
        }
        static Exception Changed(){return new Exception("轨道、选择或事件时间发生了变化。为避免移动错误素材，请重新选择后再试。");}
        public string Suggest(){
            for(int n=1;;n++){
                string name="嵌套 "+n.ToString("000");
                if(!File.Exists(Path.Combine(Folder,name+".veg")))return name;
            }
        }
        public string Target(string name){
            name=(name??"").Trim();
            if(name.EndsWith(".veg",StringComparison.OrdinalIgnoreCase))name=name.Substring(0,name.Length-4).Trim();
            if(name.Length==0||name.EndsWith(".")||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||
                System.Text.RegularExpressions.Regex.IsMatch(name,@"(?i)^(CON|AUX|PRN|NUL|COM[1-9]|LPT[1-9])\s*(\.|$)"))
                throw new Exception("请输入有效的序列名，不要包含路径或文件名禁用字符。");
            var target=Path.Combine(Folder,name+".veg");
            if(target.Length>=258)throw new Exception("完整路径太长，请缩短序列名。");
            if(File.Exists(target)||Directory.Exists(target))throw new Exception("同名序列已存在，请换一个名字。");
            return target;
        }
    }
}
