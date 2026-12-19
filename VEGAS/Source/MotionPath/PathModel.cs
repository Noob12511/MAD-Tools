using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace MotionPath {
    public struct V {
        public double X,Y;
        public V(double x,double y){X=x;Y=y;}
        public static V operator +(V a,V b){return new V(a.X+b.X,a.Y+b.Y);}
        public static V operator -(V a,V b){return new V(a.X-b.X,a.Y-b.Y);}
        public static V operator *(V a,double b){return new V(a.X*b,a.Y*b);}
        public double Length(double aspect){return Math.Sqrt(X*X*aspect*aspect+Y*Y);}
        public void Put(BinaryWriter w){w.Write(X);w.Write(Y);}
        public static V Read(BinaryReader r){
            var v=new V(r.ReadDouble(),r.ReadDouble());
            if(!(v.Length(1)<5000))throw new InvalidDataException();
            return v;
        }
    }
    public enum Tangent { Auto, Linked, Split, Corner }
    // Speed is measured in display heights per frame. Negative one follows the
    // segment mean, preserving linear interpolation when a key is retimed.
    public sealed class Velocity {
        public double Speed=-1,Influence=1.0/3;
        public void Reset(bool eased){Speed=eased?0:-1;Influence=1.0/3;}
        public void Write(BinaryWriter w){w.Write(Speed);w.Write(Influence);}
        public void Load(BinaryReader r){
            Speed=r.ReadDouble();Influence=r.ReadDouble();
            if(!(Speed==-1||Speed>=0&&Speed<=1e7)||!(Influence>=.001&&Influence<=.995))throw new InvalidDataException();
        }
    }
    public class Key {
        public int F;
        public V P,Left,Right;
        public Tangent Mode;
        public readonly Velocity In=new Velocity(),Out=new Velocity();
        public bool Joined;
        public bool EaseIn { get{return In.Speed==0;} set{In.Reset(value);} }
        public bool EaseOut { get{return Out.Speed==0;} set{Out.Reset(value);} }
        public int Preset {
            get {
                if(In.Speed>0||Out.Speed>0||Math.Abs(In.Influence-1.0/3)>1e-6||Math.Abs(Out.Influence-1.0/3)>1e-6)return -1;
                return (EaseIn?1:0)+(EaseOut?2:0);
            }
        }
        public Key(int f,V p){F=f;P=p;}
    }
    // Invert cumulative distance separately from the easing curve.
    public class Segment {
        const int N=512;
        readonly double[] lengths=new double[N+1];
        readonly V a,b,c,d;
        readonly Key k,l;
        public Segment(Key from,Key to,double aspect){
            k=from;l=to;
            a=k.P;b=a+k.Right;d=l.P;c=d+l.Left;
            V prev=a;
            for(int i=1;i<=N;i++){
                V cur=Cubic((double)i/N);
                lengths[i]=lengths[i-1]+(cur-prev).Length(aspect);
                prev=cur;
            }
        }
        V Cubic(double t){
            double u=1-t;
            return a*(u*u*u)+b*(3*u*u*t)+c*(3*u*t*t)+d*(t*t*t);
        }
        public Key A{get{return k;}}
        public Key B{get{return l;}}
        public double Mean{get{return lengths[N]/(l.F-k.F);}}
        public static double Speed(Velocity v,double mean){
            // Keep both distance controls in [0,1]. The time and distance
            // cubics are then monotone, even when influence handles overlap.
            return v.Speed<0?mean:Math.Min(v.Speed,mean/v.Influence);
        }
        static double Bezier(double t,double p,double q){
            double u=1-t;
            return 3*t*u*(u*p+t*q)+t*t*t;
        }
        static double Rate(double t,double p,double q){
            double u=1-t;
            return u*u*p+2*u*t*(q-p)+t*t*(1-q);
        }
        public double TimeFraction(double u){return Bezier(u,k.Out.Influence,1-l.In.Influence);}
        public double Solve(double fraction){
            if(fraction<=0)return 0;
            if(fraction>=1)return 1;
            if(k.Out.Influence==1.0/3&&l.In.Influence==1.0/3)return fraction;
            double lo=0,hi=1;
            for(int i=0;i<40;i++){
                double mid=(lo+hi)*.5;
                if(TimeFraction(mid)<fraction)lo=mid;else hi=mid;
            }
            return (lo+hi)*.5;
        }
        public double DistanceFraction(double u){
            double m=Mean;
            if(m<1e-14)return 0;
            return Bezier(u,k.Out.Influence*Speed(k.Out,m)/m,1-l.In.Influence*Speed(l.In,m)/m);
        }
        public double VelocityAt(double u){
            double m=Mean;
            if(m<1e-14)return 0;
            double a=k.Out.Influence,b=l.In.Influence;
            return Math.Max(0,m*Rate(u,a*Speed(k.Out,m)/m,1-b*Speed(l.In,m)/m)/Rate(u,a,1-b));
        }
        public V At(double f){return Cubic(Parameter(f));}
        double Parameter(double f){
            double s=DistanceFraction(Solve((f-k.F)/(l.F-k.F)));
            double dist=s*lengths[N];
            int i=Array.BinarySearch(lengths,dist);
            if(i>=0)return (double)i/N;
            i=~i;
            if(i<=0)return 0;
            if(i>N)return 1;
            return (i-1+(dist-lengths[i-1])/(lengths[i]-lengths[i-1]))/N;
        }
        // De Casteljau subdivision preserves the spatial path when inserting a key.
        public Key SplitAt(int f){
            double t=Parameter(f),u=1-t;
            V ab=a*u+b*t,bc=b*u+c*t,cd=c*u+d*t;
            V j=ab*u+bc*t,h=bc*u+cd*t,pt=j*u+h*t;
            if(k.Mode==Tangent.Auto)k.Mode=Tangent.Linked;
            if(l.Mode==Tangent.Auto)l.Mode=Tangent.Linked;
            k.Right=ab-a;l.Left=cd-d;
            return new Key(f,pt){Left=j-pt,Right=h-pt,Mode=Tangent.Linked};
        }
    }
    public class Curve {
        public List<Key> Keys=new List<Key>();
        public double Scale=1,Aspect;
        public int End;
        public int EffectIndex=-1;
        public string Signature="";
        List<Segment> parts=new List<Segment>();
        public IEnumerable<Segment> Segments {get{return parts;}}
        public Segment Adjacent(Key k,bool input){
            int i=Keys.IndexOf(k)-(input?1:0);
            return i>=0&&i<parts.Count?parts[i]:null;
        }
        public Curve(int last,double aspect){End=last;Aspect=aspect;}
        public void Rebuild(){
            Keys.Sort((a,b)=>a.F.CompareTo(b.F));
            parts.Clear();
            for(int i=0;i<Keys.Count;i++){
                Key k=Keys[i];
                if(k.Mode==Tangent.Corner)k.Left=k.Right=new V();
                if(k.Mode==Tangent.Auto){
                    V a=i==0?k.P:Keys[i-1].P,b=i+1==Keys.Count?k.P:Keys[i+1].P;
                    V v=b-a; double m=v.Length(Aspect);
                    v=m>1e-9?v*(1/(3*m)):new V();
                    k.Left=v*(-(k.P-a).Length(Aspect));
                    k.Right=v*(b-k.P).Length(Aspect);
                }
                if(i>0)parts.Add(new Segment(Keys[i-1],k,Aspect));
            }
        }
        public V At(int f){
            if(f<=Keys[0].F)return Keys[0].P;
            int a=0,b=Keys.Count-1;
            while(a<b){
                int m=(a+b+1)/2;
                if(Keys[m].F<=f)a=m;else b=m-1;
            }
            return Keys[a].F==f||a==parts.Count?Keys[a].P:parts[a].At(f);
        }
        public Key Find(int f){return Keys.Find(k=>k.F==f);}
        public Key Add(int f,V pos){
            Key k=Find(f);
            if(k==null){
                int i=Keys.FindIndex(point=>point.F>f);
                k=i>0?parts[i-1].SplitAt(f):new Key(f,pos);
                k.P=pos;Keys.Add(k);
            }else k.P=pos;
            Rebuild();return k;
        }
        public byte[] Encode(){
            using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){
                w.Write(0x4D500002);w.Write(End);w.Write(Scale);w.Write(EffectIndex);w.Write(Signature);
                w.Write(Keys.Count);
                foreach(Key k in Keys){
                    w.Write(k.F);k.P.Put(w);k.Left.Put(w);k.Right.Put(w);
                    w.Write((byte)k.Mode);k.In.Write(w);k.Out.Write(w);w.Write(k.Joined);
                }
                return s.ToArray();
            }
        }
        public static Curve Decode(byte[] data,double aspect){
            using(var r=new BinaryReader(new MemoryStream(data))){
                int version=r.ReadInt32();
                if(version!=0x4D500001&&version!=0x4D500002)throw new InvalidDataException("无法读取此版本的轨迹。");
                var m=new Curve(r.ReadInt32(),aspect);
                m.Scale=r.ReadDouble();m.EffectIndex=r.ReadInt32();m.Signature=r.ReadString();
                int count=r.ReadInt32(),last=-1;
                if(count<1||count>data.Length/55||!(m.Scale>=.01&&m.Scale<=10))throw new InvalidDataException();
                for(int i=0;i<count;i++){
                    var k=new Key(r.ReadInt32(),V.Read(r));
                    k.Left=V.Read(r);k.Right=V.Read(r);k.Mode=(Tangent)r.ReadByte();
                    if(version==0x4D500001){k.EaseIn=r.ReadBoolean();k.EaseOut=r.ReadBoolean();k.Joined=k.EaseIn&&k.EaseOut;}
                    else{k.In.Load(r);k.Out.Load(r);k.Joined=r.ReadBoolean();}
                    if(k.F<=last||k.F>m.End||k.Mode>Tangent.Corner)throw new InvalidDataException();
                    m.Keys.Add(k);last=k.F;
                }
                m.Rebuild();return m;
            }
        }
    }
}
