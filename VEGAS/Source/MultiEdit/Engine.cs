using System;
using System.Collections.Generic;
using System.Linq;
using ScriptPortal.Vegas;

namespace MadEdit {
 internal static class Engine {
        static readonly System.Reflection.PropertyInfo Adjustment = typeof(TrackEvent).GetProperty("IsAdjustmentEvent");
        static bool MadIsAdjustment(TrackEvent item){
            return Adjustment!=null && (bool)Adjustment.GetValue(item,null);
        }
    public static TrackEvent[] Selection(Project p){
        return p.Tracks.Cast<Track>().SelectMany(t=>t.Events.Cast<TrackEvent>())
          .Where(e=>e.Selected && !e.Locked && !MadIsAdjustment(e) && e.ActiveTake!=null).ToArray();
    }
    public static void Edit(Project p,string label,Action work) {
        using(var u=new UndoBlock(p,label)){
            try{work();}catch{u.Cancel=true;throw;}
        }
    }
    public static void Alternate(Project p){
        var all=Selection(p);
        // Count video and sound independently. Aligned A/V pairs on two tracks stay together.
        var drop=all.GroupBy(e=>e.IsVideo()).SelectMany(g=>g.OrderBy(x=>x.Start.Nanos).ThenBy(x=>x.Track.Index)
          .ThenBy(x=>x.Index).Where((x,i)=>i%2==1)).ToArray();
        if(drop.Length==0)return;
        Edit(p,"间隔选择 · 保留第 1、3、5… 块",delegate{
            foreach(var e in drop)e.Selected=false;
        });
    }
    public static void Mirror(Project p){
        var a=Selection(p).OfType<VideoEvent>().ToArray();
        if(a.Length==0)return;
        Edit(p,"水平翻转 · "+a.Length+" 块",delegate{
            foreach(var v in a)foreach(VideoMotionKeyframe f in v.VideoMotion.Keyframes)
                f.ScaleBy(new VideoMotionVertex(-1,1));
        });
    }
    static Timecode At(Project p,long n){return ProjectTimecode.FromNanos(p,n);}
    static void Size(Project p,State before,State now,long start,long len,bool stretch,long slip){
        var e=now.E;
        if(stretch){
            var rate=before.Rate*before.Len/len;
            // Take offsets in VEGAS use event time, so rescale when changing rate.
            e.AdjustStartLength(At(p,start),At(p,len),false);
            e.AdjustPlaybackRate(rate,true);
            e.Length=At(p,len);
            if(Math.Abs(e.PlaybackRate-rate)>1e-6)throw new Exception("目标事件超出可用拉伸范围。");
            long off=(long)Math.Round(before.Off*before.Rate/rate);
            if(Math.Abs(e.ActiveTake.Offset.Nanos-off)>1)e.ActiveTake.Offset=At(p,off);
        }else{
            e.AdjustStartLength(At(p,start),At(p,len),true);
            // A ripple head trim can hold the timeline start fixed. The
            // source offset still advances by the duration cut off its head.
            if(slip!=0)foreach(Take t in e.Takes)t.Offset=At(p,t.Offset.Nanos+slip);
        }
        if(Math.Abs(e.Start.Nanos-start)>1 || Math.Abs(e.Length.Nanos-len)>1)
            throw new Exception("目标事件无法调整到指定位置。");
    }
    static bool Near(long x,long y){return Math.Abs(x-y)<1000;}
    internal static string PositionKey(Dictionary<long,State> data) {
        return string.Join(";",data.Values.OrderBy(s=>s.Id).Select(s=>s.Id+","+s.Start+","+s.Len+","+s.Off+","+Math.Round(s.Rate,8)));
    }
    // A default FX added through the chooser has no old parameter to compare.
    // Only propagate additions. Never turn a reordering or replacement into an append.
    static void AddEffects(State[] peers,Dictionary<long,State> old,List<Action> changes){
        var sources=peers.Where(s=>s.Chain.Count>old[s.Id].Chain.Count).ToArray();
        if(sources.Length==0)return;
        var src=sources[0];
        var added=src.Chain.Where(k=>!old[src.Id].Nodes.ContainsKey(k)).ToArray();
        foreach(var s in sources){
            var prev=old[s.Id];
            if(!s.Chain.Where(prev.Nodes.ContainsKey).SequenceEqual(prev.Chain) ||
               !s.Chain.Where(k=>!prev.Nodes.ContainsKey(k)).SequenceEqual(added))return;
        }
        foreach(var peer in peers){
            if(peer.Chain.Count!=old[peer.Id].Chain.Count)continue;
            foreach(string key in added){
                if(peer.Nodes.ContainsKey(key))continue;
                changes.Add(delegate{
                    var effect=new Effect(src.Nodes[key]);
                    var video=peer.E as VideoEvent;
                    if(video!=null)video.Effects.Add(effect);
                    else ((AudioEvent)peer.E).Effects.Add(effect);
                    var fresh=new State(peer.E,peer.Id);
                    if(fresh.Chain.Count==0)return;
                    string prefix=fresh.Chain.Last();
                    bool update=false;
                    foreach(var kv in src.Slots){
                        if(!kv.Key.StartsWith(key,StringComparison.Ordinal))continue;
                        Slot dest;
                        if(!fresh.Slots.TryGetValue(prefix+kv.Key.Substring(key.Length),out dest) ||
                            dest.Key==kv.Value.Key)continue;
                        dest.Put(kv.Value.Value);
                        if(dest.Refresh!=null)update=true;
                    }
                    if(update)effect.OFXEffect.AllParametersChanged();
                });
            }
        }
    }
    // Match survivors in chain order. When several instances share a UID,
    // prefer the alignment that keeps their existing parameter values.
    static string[] Removed(State before,State after){
        int n=before.Chain.Count,m=after.Chain.Count;
        int[,] scores=new int[n+1,m+1];
        bool[,] keep=new bool[n,m];
        for(int j=0;j<m;j++)scores[n,j]=-100000;
        for(int i=n-1;i>=0;i--)for(int j=m-1;j>=0;j--){
            string a=before.Chain[i],b=after.Chain[j];
            scores[i,j]=scores[i+1,j];
            if(before.Nodes[a].UniqueID!=after.Nodes[b].UniqueID)continue;
            bool equal=before.Slots.Where(x=>x.Key.StartsWith(a,StringComparison.Ordinal)).All(x=>{
                Slot slot;return after.Slots.TryGetValue(b+x.Key.Substring(a.Length),out slot) && slot.Key==x.Value.Key;
            });
            int score=scores[i+1,j+1]+(equal?1:0);
            if(score>=scores[i,j]){scores[i,j]=score;keep[i,j]=true;}
        }
        if(scores[0,0]<0)return null;
        var deleted=new List<string>();
        for(int i=0,j=0;i<n;i++){
            if(j<m && keep[i,j])j++;
            else deleted.Add(before.Chain[i]);
        }
        return deleted.ToArray();
    }
    static void DeleteEffects(State[] peers,Dictionary<long,State> old,List<Action> changes){
        string[] removed=null;
        foreach(var s in peers){
            var prev=old[s.Id];
            if(prev.Chain.SequenceEqual(s.Chain))continue;
            if(prev.Chain.Count<=s.Chain.Count)return;
            var keys=Removed(prev,s);
            if(keys==null || (removed!=null && !removed.SequenceEqual(keys)))return;
            removed=keys;
        }
        if(removed==null)return;
        foreach(var peer in peers){
            if(!old[peer.Id].Chain.SequenceEqual(peer.Chain))continue;
            var video=peer.E as VideoEvent;
            var list=video!=null?video.Effects:((AudioEvent)peer.E).Effects;
            if(list.Count!=peer.Chain.Count)continue;
            foreach(int pos in removed.Select(k=>peer.Chain.IndexOf(k)).Where(i=>i>=0).OrderByDescending(i=>i)){
                int index=pos;
                string uid=peer.Nodes[peer.Chain[index]].UniqueID;
                changes.Add(delegate{
                    if(list[index].PlugIn.UniqueID==uid)list.RemoveAt(index);
                });
            }
        }
    }
    public static int Sync(Project p,Dictionary<long,State> old,Dictionary<long,State> cur,bool alt,bool allowTime,bool restoreSelection=false){
        if(old.Count<2 || old.Count!=cur.Count || cur.Values.Any(s=>!old.ContainsKey(s.Id)||old[s.Id].Path!=s.Path || old[s.Id].TakeIndex!=s.TakeIndex))return 0;
        var changes=new List<Action>();
        var refresh=new HashSet<OFXEffect>();
        bool slipping=false;
        var moved=cur.Values.Where(s=>!s.Geometry(old[s.Id])).ToArray();
        if(moved.Length>0){
            if(!allowTime)return 0;
            var resized=moved.Where(x=>!Near(x.Len,old[x.Id].Len)).ToArray();
            if(resized.Length==0)return 0;
            var lead=resized[0];var b=old[lead.Id];
            var left=lead.Start-b.Start;
            var right=lead.Start+lead.Len-b.Start-b.Len;
            if(Near(left,0)==Near(right,0))return 0; // Ignore translations, slips and two-edge changes.
            bool stretch=alt || moved.Any(s=>Math.Abs(s.Rate-old[s.Id].Rate)>1e-7);
            long slip=Near(left,0) && Near(lead.Off-b.Off,-right)?-right:0;
            // An already processed A/V partner must never be adjusted a second time.
            if(resized.Any(x=>!Near(x.Start-old[x.Id].Start,left) || !Near(x.Len-old[x.Id].Len,right-left)))return 0;
            foreach(var now in cur.Values){
                State prev=old[now.Id];
                bool native=!Near(now.Len,prev.Len);
                if(native && !(alt && Math.Abs(now.Rate-prev.Rate)<1e-7))continue;
                if(!native && (now.Off!=prev.Off || Math.Abs(prev.Rate-now.Rate)>1e-7))continue;
                // With ripple on, later items may have moved, but haven't been resized.
                long start=(native?prev.Start:now.Start)+left,len=prev.Len+right-left;
                if(start<0 || len<=0 || (now.E.IsVideo() && len<Math.Min(prev.Len,ProjectTimecode.FromFrames(p,1).Nanos)-1000))continue;
                if(stretch && now.E.Takes.Count!=1)continue;
                changes.Add(()=>Size(p,prev,now,start,len,stretch,slip));
            }
        }else{
            // A slip has no change to start, duration or speed. Read the actual
            // snapped movement, not the cursor distance or absolute source time.
            var shifted=cur.Values.Where(x=>!Near(x.Off,old[x.Id].Off)).ToArray();
            if(shifted.Length>0 && allowTime && alt){
                long delta=shifted[0].Off-old[shifted[0].Id].Off;
                if(shifted.All(x=>Near(x.Off-old[x.Id].Off,delta))){
                    slipping=true;
                    foreach(var x in cur.Values){
                        if(!Near(x.Off,old[x.Id].Off))continue;
                        long n=old[x.Id].Off+delta;
                        changes.Add(()=>x.E.ActiveTake.Offset=At(p,n));
                    }
                }
            }
            // FX and motion have independent keys. Never replace an entire chain.
            foreach(var audio in new[]{false,true}){
                var peers=cur.Values.Where(x=>x.E.IsAudio()==audio).ToArray();
                if(peers.Length<2)continue;
                bool deleting=peers.Any(x=>old[x.Id].Chain.Count>x.Chain.Count);
                if(deleting)DeleteEffects(peers,old,changes);
                else AddEffects(peers,old,changes);
                var delta=peers.SelectMany(s=>s.Slots.Keys.Where(k=>s.Changed(old[s.Id],k))
                    .Select(k=>new{key=k,source=s})).GroupBy(x=>x.key);
                foreach(var g in delta){
                    bool fx=g.Key.StartsWith("fx:",StringComparison.Ordinal);
                    if(fx && deleting)continue;
                    bool independent=fx || g.Key=="pan";
                    if(!independent && g.Count()!=1)continue;
                    var from=g.First().source;
                    var input=from.Slots[g.Key];string previous=old[from.Id].Slots[g.Key].Key;
                    if(independent && g.Any(x=>x.source.Slots[g.Key].Key!=input.Key))continue;
                    foreach(var peer in peers){
                        Slot target;
                        if(from.Id==peer.Id || !peer.Slots.TryGetValue(g.Key,out target) || (!independent && target.Key!=previous) || target.Key==input.Key)continue;
                        if(g.Key=="pan" && ((MotionTrack)input.Value).Matches((MotionTrack)target.Value))continue;
                        var dest=target;
                        changes.Add(()=>dest.Put(input.Value));
                        if(dest.Refresh!=null)refresh.Add(dest.Refresh);
                    }
                }
            }
        }
        if(changes.Count==0)return 0;
        Edit(p,slipping?"多选联动 · 内部滑移":moved.Length==0?"多选联动 · 事件属性和特效":"多选联动 · 修边和拉伸",delegate{
            foreach(var f in changes)f();
            foreach(var effect in refresh)effect.AllParametersChanged();
            if(restoreSelection)foreach(var s in cur.Values)s.E.Selected=true;
        });
        return changes.Count;
    }
 }
}
