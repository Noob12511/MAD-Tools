using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace MotionPath {
    public partial class Editor {
        PointF pan,originPan;
        Point start;
        V original;
        Key held;
        Dictionary<Key,V> moving;
        enum Drag {None,Move,In,Out,Pull,Pan,Place}
        Drag drag;
        bool marked;
        RectangleF Stage {
            get{
                float height=(float)(Math.Min((view.Width-U(70))/Model.Aspect,view.Height-U(64))*zoom);
                float width=(float)(height*Model.Aspect);
                return new RectangleF((view.Width-width)/2+pan.X,(view.Height-height)/2+pan.Y,width,height);
            }
        }
        PointF Pt(V v){
            var r=Stage;return new PointF(r.X+(float)v.X*r.Width,r.Y+(float)v.Y*r.Height);
        }
        V Loc(Point p){var r=Stage;return new V((p.X-r.X)/r.Width,(p.Y-r.Y)/r.Height);}
        bool Near(Point p,V v){
            PointF q=Pt(v);double dx=p.X-q.X,dy=p.Y-q.Y;
            return dx*dx+dy*dy<=U(9)*U(9);
        }
        static bool Shift{get{return (ModifierKeys&Keys.Shift)!=0;}}
        static bool Alt{get{return (ModifierKeys&Keys.Alt)!=0;}}
        V Snap(V v){
            if(!Shift)return v;
            double a=Math.Round(4*Math.Atan2(v.Y,v.X*Model.Aspect)/Math.PI)*Math.PI/4;
            return new V(Math.Cos(a)/Model.Aspect,Math.Sin(a))*v.Length(Model.Aspect);
        }
        IEnumerable<Key> Handles(){
            var k=Model.Find(f);
            if(k!=null)yield return k;
            var prev=Model.Keys.LastOrDefault(a=>a.F<f);
            var next=Model.Keys.FirstOrDefault(a=>a.F>f);
            if(prev!=null)yield return prev;
            if(next!=null)yield return next;
        }
        bool VisibleArm(V v){return v.Length(Model.Aspect)*Stage.Height>U(6);}
        int ClosestFrame(Point p){
            int best=-1;double dist=U(7)*U(7);
            for(int i=1;i<Model.Keys.Count;i++){
                int a=Model.Keys[i-1].F,b=Model.Keys[i].F,step=Math.Max(1,(b-a)/900);
                for(int t=a+1;t<b;t+=step){
                    PointF q=Pt(Model.At(t));
                    double d=(p.X-q.X)*(p.X-q.X)+(p.Y-q.Y)*(p.Y-q.Y);
                    if(d<dist){dist=d;best=t;}
                }
            }
            return best;
        }
        void Down(object sender,MouseEventArgs e){
            view.Focus();Stop();start=e.Location;marked=false;drag=Drag.None;moving=null;
            if(e.Button==MouseButtons.Middle){drag=Drag.Pan;originPan=pan;return;}
            if(e.Button!=MouseButtons.Left)return;
            foreach(var k in Handles()){
                if(VisibleArm(k.Left)&&Near(start,k.P+k.Left))drag=Drag.In;
                else if(VisibleArm(k.Right)&&Near(start,k.P+k.Right))drag=Drag.Out;
                else continue;
                held=k;Goto(k.F);return;
            }
            var cur=Model.At(f);
            // When the playhead is beyond the last key, dragging the held image creates a new key.
            var hit=Model.Keys.OrderBy(k=>Math.Abs(k.F-f)).FirstOrDefault(k=>Near(start,k.P));
            if(hit!=null&&(hit.F==f||Alt||!Near(start,cur))){
                held=hit;
                if(selection.Count>1&&selection.Contains(hit)&&!Alt){
                    moving=selection.ToDictionary(k=>k,k=>k.P);f=hit.F;Reveal(f);Sync();
                }else Goto(hit.F);
                original=hit.P;drag=Alt?Drag.Pull:Drag.Move;
                return;
            }
            if(drawing&&!Alt){
                int closest=ClosestFrame(start);
                if(closest>=0){
                    Goto(closest);Mark();marked=true;original=Model.At(f);
                    held=Model.Add(f,original);FocusKey(held);drag=Drag.Move;Sync();return;
                }
            }
            held=Model.Find(f);
            original=cur;
            if(drawing||!BoundsAt(cur).Contains(start)){
                Mark();marked=true;held=Model.Add(f,Loc(start));FocusKey(held);
                drag=drawing?Drag.Pull:Drag.Move;original=held.P;Sync();
            }else{
                if(held!=null&&selection.Count>1&&selection.Contains(held))moving=selection.ToDictionary(k=>k,k=>k.P);
                drag=Drag.Place;
            }
        }
        void MovePointer(object sender,MouseEventArgs e){
            if(drag==Drag.None){
                view.Cursor=drawing?Cursors.Cross:BoundsAt(Model.At(f)).Contains(e.Location)?Cursors.SizeAll:Cursors.Cross;
                return;
            }
            if(e.Button==MouseButtons.None){drag=Drag.None;return;}
            int dx=e.X-start.X,dy=e.Y-start.Y;
            if(drag==Drag.Pan){pan=new PointF(originPan.X+dx,originPan.Y+dy);view.Invalidate();return;}
            if(!marked&&Math.Abs(dx)+Math.Abs(dy)<U(2))return;
            if(!marked){Mark();marked=true;}
            if(held==null)held=Model.Add(f,original);
            if(moving==null)FocusKey(held);
            if(drag==Drag.Move||drag==Drag.Place){
                V offset=Snap(Loc(e.Location)-Loc(start));
                if(moving!=null){foreach(var kv in moving)kv.Key.P=kv.Value+offset;}
                else held.P=original+offset;
            }
            else{
                V arm=Snap(Loc(e.Location)-held.P);
                if(drag==Drag.Pull){
                    held.Mode=Tangent.Linked;held.Left=arm*(-1);held.Right=arm;
                }else{
                    if(Alt)held.Mode=Tangent.Split;
                    else if(held.Mode!=Tangent.Split)held.Mode=Tangent.Linked;
                    bool input=drag==Drag.In;
                    V other=input?held.Right:held.Left;
                    double len=arm.Length(Model.Aspect),old=other.Length(Model.Aspect);
                    if(held.Mode==Tangent.Linked&&len>0)other=arm*(-(old>0?old/len:1));
                    held.Left=input?arm:other;held.Right=input?other:arm;
                }
            }
            Model.Rebuild();Sync();
        }
        RectangleF BoundsAt(V v){
            PointF q=Pt(v);
            float width=(float)(Stage.Width*Model.Scale),height=(float)(Stage.Height*Model.Scale);
            return new RectangleF(q.X-width/2,q.Y-height/2,width,height);
        }
        void Wire(){
            view.MouseDown+=Down;view.MouseMove+=MovePointer;
            view.MouseUp+=delegate{drag=Drag.None;held=null;};
            view.MouseCaptureChanged+=delegate{if(!view.Capture)drag=Drag.None;};
            view.MouseWheel+=(o,e)=>{
                V p=Loc(e.Location);zoom=Math.Min(5,Math.Max(.18,zoom*(e.Delta>0?1.16:1/1.16)));
                var q=Pt(p);pan.X+=e.X-q.X;pan.Y+=e.Y-q.Y;Sync();
            };
            view.Paint+=(o,e)=>DrawScene(e.Graphics);
            ruler.Paint+=(o,e)=>DrawTime(e.Graphics);
            WireGraph();
        }
        void Dot(Graphics g,PointF p,float radius,Color color,bool square){
            using(var b=new SolidBrush(color))using(var border=new Pen(bg,Math.Max(1,dpi))){
                var r=new RectangleF(p.X-radius,p.Y-radius,2*radius,2*radius);
                if(square){g.FillRectangle(b,r);g.DrawRectangle(border,r.X,r.Y,r.Width,r.Height);}
                else{g.FillEllipse(b,r);g.DrawEllipse(border,r);}
            }
        }
        void DrawScene(Graphics g){
            RectangleF r=Stage;var current=Model.At(f);var bounds=BoundsAt(current);
            using(var fill=new SolidBrush(C(0x242932)))g.FillRectangle(fill,r);
            using(var edge=new Pen(C(0x656c79),dpi))g.DrawRectangle(edge,r.X,r.Y,r.Width,r.Height);
            var saved=g.Save();g.SetClip(r);
            if(preview.Image!=null){
                var img=preview.Image;float scaleFactor=Math.Min(bounds.Width/img.Width,bounds.Height/img.Height);
                float iw=img.Width*scaleFactor,ih=img.Height*scaleFactor;
                var center=Pt(current);
                g.InterpolationMode=InterpolationMode.Bilinear;
                g.DrawImage(img,center.X-iw/2,center.Y-ih/2,iw,ih);
            }else{
                using(var brush=new HatchBrush(HatchStyle.LargeCheckerBoard,C(0x3a414b),C(0x343b45)))g.FillRectangle(brush,bounds);
            }
            if(showGrid)using(var line=new Pen(Color.FromArgb(46,Color.White),dpi)){
                for(int i=1;i<4;i++){
                    float x=r.Left+r.Width*i/4,y=r.Top+r.Height*i/4;
                    g.DrawLine(line,x,r.Top,x,r.Bottom);g.DrawLine(line,r.Left,y,r.Right,y);
                }
            }
            g.Restore(saved);g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var box=new Pen(Color.FromArgb(185,accent),dpi)){
                box.DashStyle=DashStyle.Dash;
                g.DrawRectangle(box,bounds.X,bounds.Y,bounds.Width,bounds.Height);
            }
            for(int i=1;i<Model.Keys.Count;i++){
                Key a=Model.Keys[i-1],b=Model.Keys[i];
                using(var shadow=new Pen(Color.FromArgb(150,Color.Black),4*dpi))
                using(var stroke=new Pen(accent,1.75f*dpi)){
                    foreach(var line in new[]{shadow,stroke})g.DrawBezier(line,Pt(a.P),Pt(a.P+a.Right),Pt(b.P+b.Left),Pt(b.P));
                }
                int step=Math.Max(1,(b.F-a.F)/65);
                for(int t=a.F+step;t<b.F;t+=step)Dot(g,Pt(Model.At(t)),2.3f*dpi,ink,false);
            }
            foreach(Key k in Handles()){
                foreach(V arm in new[]{k.Left,k.Right}){
                    if(!VisibleArm(arm))continue;
                    var p=Pt(k.P+arm);
                    using(var outline=new Pen(Color.FromArgb(145,Color.Black),3*dpi))g.DrawLine(outline,Pt(k.P),p);
                    using(var line=new Pen(gold,1.4f*dpi))g.DrawLine(line,Pt(k.P),p);
                    Dot(g,p,5*dpi,gold,false);
                }
            }
            foreach(Key k in Model.Keys)Dot(g,Pt(k.P),5*dpi,selection.Contains(k)?gold:accent,true);
            PointF cp=Pt(current);
            using(var ring=new Pen(gold,1.8f*dpi))g.DrawEllipse(ring,cp.X-U(10),cp.Y-U(10),U(20),U(20));
            Dot(g,cp,5*dpi,gold,Model.Find(f)!=null);
        }
    }
}
