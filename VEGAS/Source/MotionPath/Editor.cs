using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;
namespace MotionPath {
    sealed class Surface:Panel{
        public Surface(){SetStyle(ControlStyles.Selectable,true);DoubleBuffered=true;ResizeRedraw=true;TabStop=false;}
    }
    public partial class Editor:Form {
        public Curve Model;
        public bool Remove;
        int f,w,h;
        readonly double fps;
        readonly Preview preview;
        static Color C(int n){return Color.FromArgb(255,(n>>16)&255,(n>>8)&255,n&255);}
        static readonly Color bg=C(0x1b1e24),slate=C(0x262b33),btn=C(0x383f4b),accent=C(0x5cdecd),muted=C(0xaab5c4),ink=C(0xf0f5fa),gold=C(0xffbf68);
        readonly float dpi;
        int U(double v){return (int)Math.Round(dpi*v);}
        readonly Surface view=new Surface(),ruler=new Surface(),side=new Surface();
        readonly Timer timer=new Timer{Interval=15};
        readonly Stopwatch watch=new Stopwatch();
        int playStart;
        readonly Stack<State> undo=new Stack<State>(),redo=new Stack<State>();
        NumericUpDown px,py,scale,frame;
        Label info,stat,hint;
        Button select,pen,play,grid,fit,add,back,next,apply,cancel,clear;
        Button[] tangents=new Button[4],eases=new Button[4];
        bool syncing,drawing,showGrid=true;
        double zoom=1;
        public Editor(Curve model,int width,int height,double rate,int at,string path,double start,double speed,double cycle){
            Model=model;w=width;h=height;fps=rate;
            f=at<0||at>Model.End?0:at;
            using(var g=CreateGraphics())dpi=g.DpiX/96f;
            Text="Motion Path   /   贝塞尔运动轨迹";
            StartPosition=FormStartPosition.CenterParent;ShowIcon=false;ShowInTaskbar=false;KeyPreview=true;
            AutoScaleMode=AutoScaleMode.None;
            Font=new Font("Microsoft YaHei UI",9.25f);
            BackColor=bg;ForeColor=ink;
            var screen=Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize=new Size(U(855),U(675));
            Size=new Size(Math.Min(screen.Width-20,U(1240)),Math.Min(screen.Height-22,U(900)));
            Controls.Add(view);Controls.Add(side);Controls.Add(ruler);
            side.BackColor=ruler.BackColor=slate;view.BackColor=C(0x111419);
            select=B(this,"V   选择",12,10,78,()=>{drawing=false;Sync();});
            pen=B(this,"G   钢笔",94,10,78,()=>{drawing=true;Sync();});
            back=B(this,"撤销",184,10,57,()=>History(undo,redo));
            next=B(this,"重做",245,10,57,()=>History(redo,undo));
            grid=B(this,"网格",314,10,56,()=>{showGrid=!showGrid;Sync();});
            fit=B(this,"适配",374,10,90,()=>{zoom=1;pan=PointF.Empty;Sync();});
            info=L(this,"",477,10,325,31,muted);
            L(side,"位置   /   POSITION",16,10,193,25,accent);
            frame=N(side,16,42,99,0,Model.End,0);
            frame.ValueChanged+=delegate{if(!syncing)Goto((int)frame.Value);};
            add=B(side,"加关键帧",123,41,95,()=>Edit(k=>{}));
            L(side,"X",16,82,20,25,muted);L(side,"Y",120,82,20,25,muted);
            px=N(side,34,82,80,-999999,999999,1);py=N(side,138,82,80,-999999,999999,1);
            px.ValueChanged+=delegate{if(!syncing)ShiftPosition(true,(double)px.Value/w);};
            py.ValueChanged+=delegate{if(!syncing)ShiftPosition(false,(double)py.Value/h);};
            L(side,"整体缩放  %",16,120,106,26,muted);
            scale=N(side,130,120,88,1,1000,1);
            scale.ValueChanged+=delegate{if(!syncing){Mark();Model.Scale=(double)scale.Value/100;Sync();}};
            L(side,"空间插值   /   轨迹",16,160,205,25,accent);
            L(side,"时间插值   /   速度",16,265,205,25,accent);
            string[] modes={"自动贝塞尔","连续手柄","独立手柄","折角"},times={"匀速","缓入","缓出","缓入缓出"};
            for(int i=0;i<4;i++){
                int n=i;
                tangents[i]=B(side,modes[i],16+i%2*104,191+i/2*35,98,()=>Mode(n));
                eases[i]=B(side,times[i],16+i%2*104,296+i/2*35,98,()=>Ease(n));
            }
            SetupSpeed();
            B(side,"删除所选点",16,481,98,Delete);
            clear=B(side,"移除轨迹",120,481,98,delegate{
                if(MessageBox.Show(this,"移除此事件上的运动轨迹和对应的画中画？","Motion Path",MessageBoxButtons.OKCancel)==DialogResult.OK){
                    Remove=true;DialogResult=DialogResult.OK;
                }
            });
            clear.Enabled=Model.EffectIndex>=0;
            hint=L(side,"拖动时间尺上方定位，下方框选。\n横拖圆柄调影响，竖拖调速度。\nAlt 拖动拆分，F9 缓入缓出。\n滚轮缩放时间，按中键平移。",16,522,209,88,muted);
            hint.Font=new Font(Font.FontFamily,8.5f);
            play=B(this,"播放",12,0,80,Toggle);
            stat=L(this,"",106,0,490,32,muted);
            cancel=B(this,"取消",0,0,76,()=>DialogResult=DialogResult.Cancel);
            apply=B(this,"应用到事件",0,0,115,delegate{
                if(Model.Keys.Last().F-Model.Keys[0].F>5000&&MessageBox.Show(this,"这段运动超过 5000 帧，逐帧写入可能需要较长时间。继续？","Motion Path",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                DialogResult=DialogResult.OK;
            });
            Lit(apply,true);
            preview=new Preview(path,start,speed,cycle,rate,delegate{view.Invalidate();Status();});
            timer.Tick+=delegate{
                int frameNow=playStart+(int)(watch.Elapsed.TotalSeconds*fps);
                if(frameNow>=Model.End){Stop();frameNow=Model.End;}
                f=frameNow;Sync();
            };
            Shown+=delegate{Sync();view.Focus();};
            Resize+=delegate{Arrange();};
            FocusKey(Model.Find(f));Wire();Arrange();Sync();
        }
        protected override void Dispose(bool disposing){
            if(disposing){timer.Dispose();if(preview!=null)preview.Dispose();}
            base.Dispose(disposing);
        }
        void Arrange(){
            int a=ClientSize.Width,b=ClientSize.Height;
            if(a<U(550)||b<U(250))return;
            int rh=Math.Max(U(180),Math.Min(U(320),(int)(b*.304)));
            view.SetBounds(U(12),U(50),a-U(266),b-U(114)-rh);
            side.SetBounds(a-U(246),U(50),U(234),b-U(109));
            hint.Visible=side.Height>=U(606);
            ruler.SetBounds(U(12),b-U(59)-rh,view.Width,rh);
            play.Top=stat.Top=cancel.Top=apply.Top=b-U(46);
            cancel.Left=a-U(211);apply.Left=a-U(127);
            resetZoom.Left=cancel.Left-U(95);resetZoom.Top=cancel.Top;
            stat.Width=resetZoom.Left-stat.Left-U(8);
            info.Width=a-info.Left-U(12);
        }
        Label L(Control parent,string s,int x,int y,int width,int height,Color color){
            var c=new Label{Text=s,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
            c.SetBounds(U(x),U(y),U(width),U(height));parent.Controls.Add(c);return c;
        }
        Button B(Control parent,string s,int x,int y,int width,Action action){
            var b=new Button{Text=s,FlatStyle=FlatStyle.Flat,BackColor=btn,ForeColor=ink,TabStop=false,UseVisualStyleBackColor=false};
            b.FlatAppearance.BorderSize=0;
            b.SetBounds(U(x),U(y),U(width),U(31));
            b.Click+=delegate{view.Focus();action();};parent.Controls.Add(b);return b;
        }
        NumericUpDown N(Control parent,int x,int y,int width,int min,int max,int decimals){
            var c=new NumericUpDown{Minimum=min,Maximum=max,DecimalPlaces=decimals,BackColor=bg,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle};
            c.SetBounds(U(x),U(y),U(width),U(27));parent.Controls.Add(c);return c;
        }
        void Lit(Button b,bool active){
            b.BackColor=active?accent:btn;b.ForeColor=active?bg:ink;
        }
        void Set(NumericUpDown c,double n){c.Value=Math.Max(c.Minimum,Math.Min(c.Maximum,(decimal)n));}
        void Status(){
            stat.Text=String.Format("{0} / {1} 帧    ·    {2:0.000} s    ·    {3} 个位置点    ·    {4}",f,Model.End,f/fps,Model.Keys.Count,
                preview.Fallback?"素材占位":preview.Image==null?"读取素材中":"源画面预览");
        }
        void Sync(){
            syncing=true;
            var k=Model.Find(f);V v=Model.At(f);
            Set(frame,f);Set(px,v.X*w);Set(py,v.Y*h);Set(scale,Model.Scale*100);
            add.Text=k!=null?"◆  关键帧":"＋ 关键帧";
            add.Enabled=k==null;
            Lit(pen,drawing);Lit(select,!drawing);Lit(grid,showGrid);
            fit.Text=String.Format("适配 {0:0}%",100*zoom);
            for(int i=0;i<4;i++){
                Lit(tangents[i],selection.Count>0&&selection.All(point=>(int)point.Mode==i));
                Lit(eases[i],selection.Count>0&&selection.All(point=>point.Preset==i));
            }
            back.Enabled=undo.Count>0;next.Enabled=redo.Count>0;
            info.Text=String.Format("{0} × {1}    /    {2:0.###} fps    ·    {3}",w,h,fps,
                drawing?"按帧落点，按住拖出切线":"移动时间指针后拖动素材");
            SyncSpeed();Status();view.Invalidate();ruler.Invalidate();
            syncing=false;
            if(Visible)preview.Seek(f);
        }
        void Stop(){timer.Stop();watch.Stop();play.Text="播放";}
        void Toggle(){
            if(timer.Enabled){Stop();return;}
            if(f==Model.End)f=0;
            playStart=f;play.Text="暂停";watch.Restart();timer.Start();Sync();
        }
        void Goto(int n){Stop();f=Math.Max(0,Math.Min(Model.End,n));FocusKey(Model.Find(f));Reveal(f);Sync();}
        void Mark(){Stop();undo.Push(Snapshot());redo.Clear();}
        void History(Stack<State> from,Stack<State> to){
            if(from.Count==0)return;
            Stop();to.Push(Snapshot());Restore(from.Pop());
        }
        void Edit(Action<Key> act){
            Mark();var k=Model.Find(f)??Model.Add(f,Model.At(f));FocusKey(k);act(k);Model.Rebuild();Sync();
        }
        void ShiftPosition(bool horizontal,double val){
            V startPoint=Model.At(f);
            var d=horizontal?new V(val-startPoint.X,0):new V(0,val-startPoint.Y);
            if(selection.Count>1&&selection.Contains(Model.Find(f)))Batch(k=>k.P=k.P+d);
            else Edit(k=>k.P=k.P+d);
        }
        void Mode(int mode){
            Batch(k=>{
                if(mode==1||mode==2){
                    if(k.Mode==Tangent.Corner){k.Mode=Tangent.Auto;Model.Rebuild();}
                    if(mode==1){
                        double a=k.Left.Length(Model.Aspect),b=k.Right.Length(Model.Aspect);
                        if(b>0&&a>0)k.Left=k.Right*(-a/b);
                    }
                }
                k.Mode=(Tangent)mode;
            });
        }
        void Ease(int n){Batch(k=>{k.EaseIn=(n&1)>0;k.EaseOut=(n&2)>0;k.Joined=n==3;});}
        void Delete(){
            if(selection.Count==0||Model.Keys.Count==1)return;
            Mark();
            if(selection.Count==Model.Keys.Count)selection.Remove(Model.Keys[0]);
            Model.Keys.RemoveAll(selection.Contains);Model.Rebuild();
            Goto(Model.Keys.OrderBy(a=>Math.Abs(a.F-f)).First().F);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            if(key==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
            if(key==(Keys.Control|Keys.Z)){History(undo,redo);return true;}
            if(key==(Keys.Control|Keys.Y)||key==(Keys.Control|Keys.Shift|Keys.Z)){History(redo,undo);return true;}
            if(key==(Keys.Alt|Keys.Shift|Keys.P)){if(Model.Find(f)==null)Edit(k=>{});return true;}
            if(key==Keys.Space){Toggle();return true;}
            if(key==Keys.Enter){view.Focus();return true;}
            if(ActiveControl is TextBox)return base.ProcessCmdKey(ref msg,key);
            if(key==Keys.F9||key==(Keys.Shift|Keys.F9)||key==(Keys.Control|Keys.Shift|Keys.F9)){
                if(key==Keys.F9)Ease(3);
                else Batch(k=>{k.Joined=false;if(key==(Keys.Shift|Keys.F9))k.EaseIn=true;else k.EaseOut=true;});
                return true;
            }
            if(key==Keys.G||key==Keys.V){drawing=key==Keys.G;Sync();return true;}
            if(key==Keys.J){Goto(Model.Keys.Where(k=>k.F<f).Select(k=>k.F).DefaultIfEmpty(0).Last());return true;}
            if(key==Keys.K){Goto(Model.Keys.Where(k=>k.F>f).Select(k=>k.F).DefaultIfEmpty(Model.End).First());return true;}
            if(!(ActiveControl is NumericUpDown)&&!(ActiveControl is TextBox)){
                if(key==(Keys.Control|Keys.A)){SelectAllPoints();return true;}
                if(key==Keys.Home){Goto(0);return true;}
                if(key==Keys.End){Goto(Model.End);return true;}
                if(key==Keys.Delete||key==Keys.Back){Delete();return true;}
                if(key==Keys.PageUp){Goto(f-1);return true;}
                if(key==Keys.PageDown){Goto(f+1);return true;}
                var arrow=key&Keys.KeyCode;
                if(arrow>=Keys.Left&&arrow<=Keys.Down){
                    double amount=(key&Keys.Shift)==0?1:10;
                    var d=new V(arrow==Keys.Left?-amount/w:arrow==Keys.Right?amount/w:0,arrow==Keys.Up?-amount/h:arrow==Keys.Down?amount/h:0);
                    Batch(k=>k.P=k.P+d);return true;
                }
            }
            return base.ProcessCmdKey(ref msg,key);
        }
    }
}
