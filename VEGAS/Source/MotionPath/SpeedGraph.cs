using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace MotionPath {
    public partial class Editor {
        enum Gesture { Idle, Scrub, Box, ShiftTime, Node, Arm, Pan }
        Gesture gesture;
        Point press,mouse;
        Key picked;
        bool incoming,modified,extra,toggle;
        double leftFrame,span,initialLeft,yMax=1;
        int baseFrame;
        HashSet<Key> initial;
        sealed class Before {
            public int Frame;
            public double In,Out,Left,Right,RawIn,RawOut;
            public bool Join;
        }
        Dictionary<Key,Before> before;
        int x0{get{return U(65);}}
        int x1{get{return ruler.Width-U(21);}}
        int y0{get{return U(89);}}
        int y1{get{return ruler.Height-U(15);}}
        int row{get{return U(42);}}
        double WidthFrames{get{return span>0?span:Math.Max(1,Model.End);}}
        double Px{get{return (x1-x0)/WidthFrames;}}
        float X(double t){return (float)(x0+(t-leftFrame)*Px);}
        float Y(double value){return (float)(y1-value/yMax*(y1-y0));}
        int TimeAt(double x){return (int)Clamp(Math.Round((x-x0)/Px+leftFrame),0,Model.End);}
        void Reveal(int n){
            if(span<=0)return;
            if(n<leftFrame)leftFrame=n;
            if(n>leftFrame+span)leftFrame=n-span;
        }
        void WireGraph(){
            ruler.MouseDown+=GraphDown;
            ruler.MouseMove+=GraphMove;
            ruler.MouseUp+=GraphUp;
            ruler.MouseCaptureChanged+=delegate{if(!ruler.Capture&&gesture!=Gesture.Idle)FinishGraph();};
            ruler.MouseDoubleClick+=(o,e)=>{
                if(e.Button!=MouseButtons.Left||e.Y>U(55))return;
                int t=TimeAt(e.X);
                if(Model.Find(t)==null){Goto(t);Edit(k=>{});}
            };
            ruler.MouseWheel+=(o,e)=>{
                if(Model.End<2||gesture!=Gesture.Idle)return;
                double fraction=Clamp((double)(e.X-x0)/(x1-x0),0,1),at=leftFrame+WidthFrames*fraction;
                span=Clamp(WidthFrames*Math.Pow(.76,e.Delta/120.0),Math.Min(4,Model.End),Model.End);
                leftFrame=Clamp(at-span*fraction,0,Model.End-span);
                if(span>=Model.End)span=0;
                ruler.Invalidate();
            };
        }
        sealed class Spot {
            public Key Key;
            public bool Input;
            public PointF Node,Handle;
            public bool HasHandle;
        }
        IEnumerable<Spot> Spots(){
            foreach(var s in Model.Segments){
                if(X(s.B.F)<x0||X(s.A.F)>x1)continue;
                foreach(bool input in new[]{false,true}){
                    var k=input?s.B:s.A;
                    var v=Side(k,input);
                    var x=X(k.F);var y=Y(Segment.Speed(v,s.Mean));
                    var px=X(input?s.A.F:s.B.F);
                    float hx=x+(float)v.Influence*(px-x);
                    yield return new Spot{Key=k,Input=input,Node=new PointF(x,y),Handle=new PointF(hx,y),
                        HasHandle=selection.Contains(k)&&Math.Abs(hx-x)>=U(7)&&hx>=x0&&hx<=x1};
                }
            }
        }
        static double Gap(PointF p,Point q){return Math.Max(Math.Abs(p.X-q.X),Math.Abs(p.Y-q.Y));}
        Spot Hit(Point p,out bool arm){
            var dots=Spots().ToList();
            arm=false;
            var hit=dots.Where(z=>Gap(z.Node,p)<U(7)).OrderBy(z=>Gap(z.Node,p)).FirstOrDefault();
            if(hit!=null)return hit;
            hit=dots.Where(z=>z.HasHandle&&Gap(z.Handle,p)<U(8)).OrderBy(z=>Gap(z.Handle,p)).FirstOrDefault();
            arm=hit!=null;return hit;
        }
        void GraphDown(object sender,MouseEventArgs e){
            ruler.Focus();Stop();press=mouse=e.Location;modified=false;picked=null;
            gesture=Gesture.Idle;
            if(e.Button==MouseButtons.Middle){gesture=Gesture.Pan;initialLeft=leftFrame;return;}
            if(e.Button!=MouseButtons.Left)return;
            extra=Shift;toggle=(ModifierKeys&Keys.Control)!=0;
            initial=new HashSet<Key>(selection);
            if(e.Y<U(28)){
                gesture=Gesture.Scrub;Goto(TimeAt(e.X));return;
            }
            if(Math.Abs(e.Y-row)<=U(10)){
                picked=Model.Keys.Where(k=>Math.Abs(X(k.F)-e.X)<=U(9)).OrderBy(k=>Math.Abs(X(k.F)-e.X)).FirstOrDefault();
                gesture=Gesture.ShiftTime;
            }else if(e.Y>=y0-U(8)){
                bool arm;var hit=Hit(press,out arm);
                if(hit!=null){
                    picked=hit.Key;incoming=hit.Input;
                    gesture=arm?Gesture.Arm:Gesture.Node;
                }
            }
            if(picked==null){
                gesture=Gesture.Box;
                if(!extra&&!toggle)selection.Clear();
                Sync();return;
            }
            if((extra||toggle)&&selection.Contains(picked)&&gesture!=Gesture.Arm){
                selection.Remove(picked);gesture=Gesture.Idle;Sync();return;
            }
            if(!selection.Contains(picked)&&!extra&&!toggle)selection.Clear();
            selection.Add(picked);f=baseFrame=picked.F;
            before=selection.ToDictionary(k=>k,k=>new Before{Frame=k.F,In=SpeedOf(k,true),Out=SpeedOf(k,false),
                Left=k.In.Influence,Right=k.Out.Influence,RawIn=k.In.Speed,RawOut=k.Out.Speed,Join=k.Joined});
            Sync();
        }
        Rectangle Marquee(){
            return Rectangle.FromLTRB(Math.Min(press.X,mouse.X)-1,Math.Min(press.Y,mouse.Y)-1,Math.Max(press.X,mouse.X)+2,Math.Max(press.Y,mouse.Y)+2);
        }
        void SelectBox(){
            var rect=Marquee();var hits=new HashSet<Key>();
            foreach(Key k in Model.Keys)if(rect.Contains((int)X(k.F),row))hits.Add(k);
            foreach(var z in Spots())if(rect.Contains(Point.Round(z.Node)))hits.Add(z.Key);
            selection.Clear();
            if(extra||toggle)selection.UnionWith(initial);
            if(toggle)selection.SymmetricExceptWith(hits);else selection.UnionWith(hits);
            Sync();
        }
        void MoveTime(int dx){
            int delta=(int)Math.Round(dx/Px);
            int lo=-Model.End,hi=Model.End;
            for(int i=0;i<Model.Keys.Count;i++){
                Key k=Model.Keys[i];
                if(!selection.Contains(k))continue;
                int at=before[k].Frame;
                if(i==0||!selection.Contains(Model.Keys[i-1]))lo=Math.Max(lo,(i==0?0:Model.Keys[i-1].F+1)-at);
                if(i==Model.Keys.Count-1||!selection.Contains(Model.Keys[i+1]))hi=Math.Min(hi,(i==Model.Keys.Count-1?Model.End:Model.Keys[i+1].F-1)-at);
            }
            delta=Math.Min(hi,Math.Max(lo,delta));
            foreach(var kv in before)kv.Key.F=kv.Value.Frame+delta;
            f=baseFrame+delta;Model.Rebuild();Sync();
        }
        void MoveVelocity(int dx,int dy){
            var part=Model.Adjacent(picked,incoming);if(part==null)return;
            if(Shift){if(Math.Abs(dx)>Math.Abs(dy))dy=0;else dx=0;}
            double dv=-dy*yMax/(y1-y0);
            double di=gesture==Gesture.Arm?dx*(incoming?-1:1)/(Px*(part.B.F-part.A.F)):0;
            foreach(var kv in before){
                var k=kv.Key;var b=kv.Value;
                k.In.Speed=b.RawIn;k.Out.Speed=b.RawOut;k.In.Influence=b.Left;k.Out.Influence=b.Right;
                k.Joined=b.Join;
                bool input=incoming;
                if(Model.Adjacent(k,input)==null){
                    if(gesture==Gesture.Arm)continue;
                    input=!input;
                }
                if(Alt)k.Joined=false;
                double original=input?b.In:b.Out;
                if(gesture==Gesture.Node&&!Alt&&Math.Abs(b.In-b.Out)<1e-10&&Model.Adjacent(k,true)!=null&&Model.Adjacent(k,false)!=null)k.Joined=true;
                if(di!=0)SetInfluence(k,input,(input?b.Left:b.Right)+di);
                if(dy!=0)SetVelocity(k,input,original+dv);
            }
            Sync();
        }
        void GraphMove(object sender,MouseEventArgs e){
            mouse=e.Location;
            if(gesture==Gesture.Idle){
                bool arm=false;var spot=e.Y>=y0-U(8)?Hit(mouse,out arm):null;
                ruler.Cursor=spot!=null?(arm?Cursors.SizeAll:Cursors.SizeNS):
                    Math.Abs(e.Y-row)<U(9)&&Model.Keys.Any(k=>Math.Abs(X(k.F)-e.X)<U(9))?Cursors.SizeWE:
                    e.Y<U(28)?Cursors.Hand:Cursors.Cross;
                return;
            }
            int dx=e.X-press.X,dy=e.Y-press.Y;
            if(gesture==Gesture.Pan){leftFrame=Clamp(initialLeft-dx/Px,0,Math.Max(0,Model.End-WidthFrames));ruler.Invalidate();return;}
            if(gesture==Gesture.Scrub){Goto(TimeAt(e.X));return;}
            if(!modified&&Math.Abs(dx)+Math.Abs(dy)<U(3))return;
            if(!modified){if(gesture!=Gesture.Box)Mark();modified=true;}
            if(gesture==Gesture.Box)SelectBox();
            else if(gesture==Gesture.ShiftTime)MoveTime(dx);
            else MoveVelocity(dx,dy);
        }
        void GraphUp(object sender,MouseEventArgs e){
            if(gesture==Gesture.Box&&!modified&&!toggle&&!extra)Goto(TimeAt(e.X));
            if(gesture==Gesture.ShiftTime&&!modified&&!toggle&&!extra)FocusKey(picked);
            if((gesture==Gesture.Box||gesture==Gesture.Idle)&&selection.Count>0&&!selection.Contains(Model.Find(f)))
                f=selection.OrderBy(k=>Math.Abs(k.F-f)).First().F;
            FinishGraph();
        }
        void FinishGraph(){
            gesture=Gesture.Idle;before=null;picked=null;Sync();
        }
        void DrawTime(Graphics g){
            if(x1<=x0||y1<=y0)return;
            var visible=Model.Segments.Where(s=>X(s.B.F)>=x0&&X(s.A.F)<=x1).ToArray();
            if(gesture!=Gesture.Arm&&gesture!=Gesture.Node){
                double peak=0;
                foreach(var s in visible)
                    for(int i=0;i<=100;i++)peak=Math.Max(peak,s.VelocityAt(i/100.0));
                yMax=peak>0?peak*1.28:100/units;
            }
            using(var fade=new SolidBrush(muted))
            using(var yellow=new SolidBrush(gold))
            using(var mint=new SolidBrush(accent))
            using(var label=new SolidBrush(ink))
            using(var line=new Pen(C(0x444b57),dpi))
            using(var playLine=new Pen(gold,1.4f*dpi))
            using(var small=new Font(Font.FontFamily,8.2f)){
                g.DrawString("位置",small,fade,U(12),row-U(9));
                g.DrawString("速度",small,mint,U(12),U(59));
                g.DrawLine(line,0,U(56),ruler.Width,U(56));
                g.DrawLine(line,x0,row,x1,row);
                double current=0;
                foreach(var s in visible)if(f>=s.A.F&&f<=s.B.F)current=s.VelocityAt(s.Solve((double)(f-s.A.F)/(s.B.F-s.A.F)))*units;
                string prompt="在空白处框选    ·    圆柄 ↔ 影响    ↕ 速度    ·    Alt 拆分";
                if(gesture==Gesture.Arm||gesture==Gesture.Node){
                    var v=Side(picked,incoming);
                    prompt=(incoming?"入速  ":"出速  ")+(SpeedOf(picked,incoming)*units).ToString("0.0")+" px/s      影响  "+(v.Influence*100).ToString("0.0")+"%";
                }else if(Model.Keys.Count<2)prompt="移到另一帧并拖动素材，创建第二个位置点";
                g.DrawString((current).ToString("0.0")+" px/s",small,label,x0,U(59));
                g.DrawString(prompt,small,fade,U(177),U(59));
                if(ruler.Width>U(630))g.DrawString("已选 "+selection.Count+" / "+Model.Keys.Count,small,yellow,x1-U(78),U(59));
                for(int j=0;j<=2;j++){
                    float yy=Y(yMax*j/2);
                    g.DrawLine(line,x0,yy,x1,yy);
                    double value=yMax*units*j/2;
                    string v=value>=10000?(value/1000).ToString("0.#")+"k":value.ToString(value<10?"0.#":"0");
                    g.DrawString(v,small,fade,x0-U(10)-g.MeasureString(v,small).Width,yy-U(8));
                }
                double raw=U(65)/Px;
                double order=Math.Pow(10,Math.Floor(Math.Log10(Math.Max(1,raw))));
                int step=Math.Max(1,(int)(order*(raw<=order?1:raw<=2*order?2:raw<=5*order?5:10)));
                for(double t=Math.Ceiling(leftFrame/step)*step;t<=leftFrame+WidthFrames+.0001;t+=step){
                    float x=X(t);
                    g.DrawString(t+"f",small,fade,x-U(6),U(3));
                    g.DrawLine(line,x,U(21),x,U(27));g.DrawLine(line,x,y0,x,y1);
                }
                g.SmoothingMode=SmoothingMode.AntiAlias;
                var state=g.Save();g.SetClip(new Rectangle(x0-U(9),y0-U(8),x1-x0+U(18),y1-y0+U(18)));
                using(var trace=new Pen(accent,2*dpi))
                using(var shade=new LinearGradientBrush(new Rectangle(0,y0,1,y1-y0+2),Color.FromArgb(63,accent),Color.FromArgb(6,accent),90f))
                using(var control=new Pen(gold,1.5f*dpi)){
                    foreach(var s in visible){
                        double lo=s.Solve((leftFrame-s.A.F)/(s.B.F-s.A.F));
                        double hi=s.Solve((leftFrame+WidthFrames-s.A.F)/(s.B.F-s.A.F));
                        int steps=Math.Max(12,Math.Min(512,(int)(Math.Min(x1,X(s.B.F))-Math.Max(x0,X(s.A.F)))));
                        var points=new PointF[steps+1];
                        for(int i=0;i<=steps;i++){
                            double u=lo+(hi-lo)*i/steps;
                            points[i]=new PointF(X(s.A.F+(s.B.F-s.A.F)*s.TimeFraction(u)),Y(s.VelocityAt(u)));
                        }
                        if(hi<=lo)continue;
                        using(var area=new GraphicsPath()){
                            area.AddLines(points);
                            area.AddLine(points[steps].X,y1,points[0].X,y1);area.CloseFigure();g.FillPath(shade,area);
                        }
                        g.DrawLines(trace,points);
                    }
                    var dots=Spots().ToList();
                    foreach(var z in dots.Where(z=>z.HasHandle)){
                        g.DrawLine(control,z.Node,z.Handle);
                        Dot(g,z.Handle,4.8f*dpi,gold,false);
                    }
                    foreach(var z in dots)Dot(g,z.Node,4.6f*dpi,selection.Contains(z.Key)?gold:accent,true);
                }
                g.Restore(state);
                float cursor=X(f);
                if(cursor>=x0&&cursor<=x1){
                    g.DrawLine(playLine,cursor,U(20),cursor,U(55));
                    g.DrawLine(playLine,cursor,y0,cursor,y1+U(9));
                    g.FillPolygon(yellow,new[]{new PointF(cursor-U(6),U(18)),new PointF(cursor+U(6),U(18)),new PointF(cursor,U(27))});
                }
                foreach(Key k in Model.Keys){
                    float x=X(k.F),y=row,d=U(7);if(x<x0||x>x1)continue;
                    var points=new[]{new PointF(x,y-d),new PointF(x+d,y),new PointF(x,y+d),new PointF(x-d,y)};
                    g.FillPolygon(selection.Contains(k)?yellow:mint,points);g.DrawPolygon(Pens.Black,points);
                }
                if(gesture==Gesture.Box&&modified){
                    using(var fill=new SolidBrush(Color.FromArgb(54,accent)))g.FillRectangle(fill,Marquee());
                    using(var border=new Pen(accent,dpi))g.DrawRectangle(border,Marquee());
                }
            }
        }
    }
}
