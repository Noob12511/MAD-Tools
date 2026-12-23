using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using ScriptPortal.Vegas;

namespace MadEdit {
 // A slot is one independently comparable parameter. No wholesale FX chains or
 // TrackEvents are pasted, so media, offsets, groups and unrelated FX survive.
 internal class Slot {
    public string Key;
    public OFXEffect Refresh;
    public object Value;
    public Action<object> Put;
 }
 internal class Param {
    public object Scalar;
    public readonly List<Node> Keys=new List<Node>();
    class Info {
        public PropertyInfo Value,Frames;
        public MethodInfo Set;
        public Info(Type t) {
            Value=t.GetProperty("Value");Frames=t.GetProperty("Keyframes");
            if(Value!=null)Set=t.GetMethod("SetValueAtTime",new[]{typeof(Timecode),Value.PropertyType});
        }
    }
    static readonly Dictionary<Type,Info> Cache=new Dictionary<Type,Info>();
    static Info Props(Type t) { Info inf;if(!Cache.TryGetValue(t,out inf))Cache[t]=inf=new Info(t);return inf; }
    public class Node {
        public long Time;
        public object Val;
        public OFXInterpolationType Curve;
        public Dictionary<string,OFXControlPoint> Handles=new Dictionary<string,OFXControlPoint>();
    }
    static string Id(object x) {
        if(x==null)return "null";
        if(x is OFXChoice)return "c"+((OFXChoice)x).Index;
        if(x is string)return ((string)x).Length+":"+x;
        if(x is double)return ((double)x).ToString("R",CultureInfo.InvariantCulture);
        if(x.GetType().IsPrimitive)return x.ToString();
        return string.Join(",",x.GetType().GetFields(BindingFlags.Instance|BindingFlags.Public).Select(f=>Id(f.GetValue(x))));
    }
    public static Slot Read(OFXParameter parm,Project p) {
        if(parm is OFXPushButtonParameter || parm.Secret)return null;
        var meta=Props(parm.GetType());
        if(meta.Value==null || !meta.Value.CanWrite)return null;
        var data=new Param();
        string id;
        if(parm.CanAnimate && parm.IsAnimated) {
            if(meta.Frames==null || meta.Set==null)return null;
            var key=new StringBuilder("K");
            foreach(OFXKeyframe frame in (IEnumerable)meta.Frames.GetValue(parm,null)) {
                var node=new Node{Time=frame.Time.Nanos,Val=Props(frame.GetType()).Value.GetValue(frame,null),Curve=frame.Interpolation};
                key.Append(node.Time).Append('/').Append((int)node.Curve).Append('/').Append(Id(node.Val)).Append('|');
                foreach(var prop in frame.GetType().GetProperties().Where(f=>f.PropertyType==typeof(OFXControlPoint) && f.CanWrite)) {
                    try{
                        var cp=(OFXControlPoint)prop.GetValue(frame,null);
                        if(cp.Time!=null){node.Handles[prop.Name]=cp;key.Append(cp.Time.Nanos).Append(':').Append(Id(cp.Value)).Append('|');}
                    }catch{}
                }
                data.Keys.Add(node);
            }
            if(data.Keys.Count==0)return null;
            id=key.ToString();
        } else {
            data.Scalar=meta.Value.GetValue(parm,null);id="S"+Id(data.Scalar);
        }
        return new Slot{Key=id,Value=data,Put=x=>((Param)x).Write(parm,meta,p)};
    }
    void Write(OFXParameter dest,Info m,Project p) {
        if(Keys.Count==0){
            if(dest.CanAnimate && dest.IsAnimated)dest.IsAnimated=false;
            m.Value.SetValue(dest,Scalar,null);
        }else{
            if(!dest.IsAnimated)dest.IsAnimated=true;
            var frames=(IList)m.Frames.GetValue(dest,null);
            frames.Clear();
            foreach(var k in Keys)m.Set.Invoke(dest,new object[]{ProjectTimecode.FromNanos(p,k.Time),k.Val});
            var result=((IEnumerable)m.Frames.GetValue(dest,null)).Cast<OFXKeyframe>().ToArray();
            foreach(var frame in result){
                Node src=Keys.FirstOrDefault(q=>q.Time==frame.Time.Nanos);
                if(src==null)continue;
                if(frame.Interpolation!=src.Curve)frame.Interpolation=src.Curve;
                if(src.Curve==OFXInterpolationType.Manual || src.Curve==OFXInterpolationType.Split ||
                   src.Curve==OFXInterpolationType.BezierLocked || src.Curve==OFXInterpolationType.BezierSplit)
                foreach(var cp in src.Handles)frame.GetType().GetProperty(cp.Key).SetValue(frame,cp.Value,null);
            }
        }
        dest.ParameterChanged();
    }
 }
 // Keep an immutable snapshot. VEGAS invalidates keyframe wrappers on Clear/Add.
 internal sealed class MotionTrack {
    internal sealed class Frame {
        public long Time;
        public VideoKeyframeType Type;
        public float Smoothness;
        public double Rotation;
        public VideoMotionVertex Center,TL,TR,BR,BL;
        public Frame(VideoMotionKeyframe k){
            Time=k.Position.Nanos;Type=k.Type;Smoothness=k.Smoothness;Rotation=k.Rotation;
            Center=k.Center;TL=k.TopLeft;TR=k.TopRight;BR=k.BottomRight;BL=k.BottomLeft;
        }
        public void Append(StringBuilder s){
            s.Append('|').Append(Time).Append('/').Append((int)Type);
            foreach(double x in new double[]{Smoothness,Rotation,Center.X,Center.Y,TL.X,TL.Y,TR.X,TR.Y,BR.X,BR.Y,BL.X,BL.Y})
                s.Append(',').Append(x.ToString("R",CultureInfo.InvariantCulture));
        }
        VideoMotionVertex Flat(VideoMotionVertex v){
            double c=Math.Cos(Rotation),s=Math.Sin(Rotation);
            // Rotation on the scripting API turns the rectangle about its
            // geometric midpoint. Center is a separately editable pivot.
            double cx=((double)TL.X+BR.X)/2,cy=((double)TL.Y+BR.Y)/2;
            double x=v.X-cx,y=v.Y-cy;
            return new VideoMotionVertex((float)(cx+c*x+s*y),(float)(cy-s*x+c*y));
        }
        public void Apply(VideoMotionKeyframe k){
            k.Rotation=0;
            k.Bounds=new VideoMotionBounds(Flat(TL),Flat(TR),Flat(BR),Flat(BL));
            k.Center=Center;k.Rotation=Rotation;
        }
        static bool Near(VideoMotionVertex a,VideoMotionVertex b){
            return Math.Abs(a.X-b.X)<.002 && Math.Abs(a.Y-b.Y)<.002;
        }
        public bool Matches(Frame f){
            return Time==f.Time && Type==f.Type && Math.Abs(Smoothness-f.Smoothness)<1e-6 &&
                Math.Abs(Rotation-f.Rotation)<1e-6 && Near(Center,f.Center) &&
                Near(TL,f.TL) && Near(TR,f.TR) && Near(BR,f.BR) && Near(BL,f.BL);
        }
    }
    public readonly Frame[] Frames;
    public readonly bool Fill,Aspect;
    public readonly string Key;
    public MotionTrack(VideoEvent v){
        Fill=v.VideoMotion.ScaleToFill;Aspect=v.MaintainAspectRatio;
        Frames=v.VideoMotion.Keyframes.Cast<VideoMotionKeyframe>().Select(k=>new Frame(k)).ToArray();
        var sig=new StringBuilder().Append(Fill).Append(Aspect);
        foreach(var f in Frames)f.Append(sig);
        Key=sig.ToString();
    }
    public bool Matches(MotionTrack b){
        return Fill==b.Fill && Aspect==b.Aspect && Frames.Length==b.Frames.Length &&
            Frames.Zip(b.Frames,(x,y)=>x.Matches(y)).All(ok=>ok);
    }
    public void Write(VideoEvent v){
        var keys=v.VideoMotion.Keyframes;
        v.MaintainAspectRatio=Aspect;
        v.VideoMotion.ScaleToFill=Fill;
        keys.Clear();
        foreach(var f in Frames){
            if(f.Time==0 && keys.Count>0)continue;
            keys.Add(new VideoMotionKeyframe(v.Project,ProjectTimecode.FromNanos(v.Project,f.Time)));
        }
        if(keys.Count!=Frames.Length)throw new InvalidOperationException("平移/裁剪关键帧数不一致。");
        for(int i=0;i<Frames.Length;i++)Frames[i].Apply(keys[i]);
        for(int i=0;i<Frames.Length;i++){
            keys[i].Smoothness=Frames[i].Smoothness;
            keys[i].Type=Frames[i].Type;
        }
    }
 }
 internal class State {
    public TrackEvent E;
    public long Id,Start,Len,Off;
    public double Rate;
    public string Path;
    public int TakeIndex;
    public bool Selected;
    public readonly List<string> Chain=new List<string>();
    public readonly Dictionary<string,PlugInNode> Nodes=new Dictionary<string,PlugInNode>();
    public readonly Dictionary<string,Slot> Slots=new Dictionary<string,Slot>();
    void Add(string id,object val,Action<object> put) {Slots[id]=new Slot{Key=Convert.ToString(val,CultureInfo.InvariantCulture),Value=val,Put=put};}
    public State(TrackEvent e,long id) {
        Id=id;E=e;Start=e.Start.Nanos;Len=e.Length.Nanos;Rate=e.PlaybackRate;Selected=e.Selected;
        var take=e.ActiveTake;
        if(take!=null){TakeIndex=take.Index;Off=take.Offset.Nanos;Path=take.MediaPath;}
        var v=e as VideoEvent;var a=e as AudioEvent;
        if(v!=null){
            var motion=new MotionTrack(v);
            Slots["pan"]=new Slot{Key=motion.Key,Value=motion,Put=x=>((MotionTrack)x).Write(v)};
            Add("resample",v.ResampleMode,x=>v.ResampleMode=(VideoResampleMode)x);
            Add("deinterlace",v.ReduceInterlace,x=>v.ReduceInterlace=(bool)x);
            Add("undersample",v.UnderSampleRate,x=>v.UnderSampleRate=(double)x);
        }
        if(a!=null){
            Add("pitch",a.PitchSemis,x=>a.PitchSemis=(double)x);
            Add("phase",a.InvertPhase,x=>a.InvertPhase=(bool)x);
        }
        Add("loop",e.Loop,x=>e.Loop=(bool)x);
        Add("mute",e.Mute,x=>e.Mute=(bool)x);
        Add("gain",e.FadeIn.Gain,x=>e.FadeIn.Gain=(float)x);
        if(v==null && a==null)return;
        var occurrences=new Dictionary<string,int>();
        foreach(Effect effect in (v!=null?(IEnumerable)v.Effects:(IEnumerable)a.Effects)){
            try{
                string uid=effect.PlugIn.UniqueID;
                if(string.IsNullOrEmpty(uid))continue;
                int index;occurrences.TryGetValue(uid,out index);occurrences[uid]=index+1;
                string pre="fx:"+uid+"/"+index+"/";
                Chain.Add(pre);Nodes[pre]=effect.PlugIn;
                Add(pre+"bypass",effect.Bypass,x=>effect.Bypass=(bool)x);
                if(effect.IsOFX){
                    var ofx=effect.OFXEffect;
                    foreach(OFXParameter parm in ofx.Parameters){
                        try{
                            var slot=Param.Read(parm,e.Project);
                            if(slot!=null){slot.Refresh=ofx;Slots[pre+"param/"+parm.Name]=slot;}
                        }catch{} // Third-party private controls need not expose a serializable value.
                    }
                } else {
                    string preset=effect.CurrentPreset==null?null:effect.CurrentPreset.Name;
                    if(!string.IsNullOrEmpty(preset))Add(pre+"preset",preset,x=>effect.Preset=(string)x);
                }
            }catch{}
        }
    }
    public bool Geometry(State s){return Start==s.Start && Len==s.Len && Math.Abs(Rate-s.Rate)<1e-8;}
    public bool Changed(State old,string id) {
        Slot b,c;return old.Slots.TryGetValue(id,out b) && Slots.TryGetValue(id,out c) && b.Key!=c.Key;
    }
 }
}
