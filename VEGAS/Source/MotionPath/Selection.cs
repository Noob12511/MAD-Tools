using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Globalization;
namespace MotionPath {
    public partial class Editor {
        sealed class State {
            public byte[] Data;
            public int Frame;
            public int[] Selected;
        }
        State Snapshot(){return new State{Data=Model.Encode(),Frame=f,Selected=selection.Select(k=>k.F).ToArray()};}
        void Restore(State state){
            Model=Curve.Decode(state.Data,Model.Aspect);
            selection.Clear();f=state.Frame;
            foreach(int n in state.Selected){var k=Model.Find(n);if(k!=null)selection.Add(k);}
            Reveal(f);Sync();
        }
        readonly HashSet<Key> selection=new HashSet<Key>();
        void FocusKey(Key k){selection.Clear();if(k!=null)selection.Add(k);}
        void Batch(Action<Key> change){
            if(selection.Count==0){Edit(change);return;}
            Mark();foreach(var k in selection)change(k);Model.Rebuild();Sync();
        }
        void SelectAllPoints(){
            Stop();selection.UnionWith(Model.Keys);Sync();
        }
        readonly TextBox[] values=new TextBox[4];
        Button link,all,resetZoom;
        Label summary;
        double units{get{return h*fps;}}
        void SetupSpeed(){
            L(side,"速度  px/s",45,365,85,22,muted);
            L(side,"影响  %",146,365,73,22,muted);
            L(side,"入",16,389,24,25,ink);L(side,"出",16,418,24,25,ink);
            for(int i=0;i<4;i++){
                int index=i;
                var box=new TextBox{BackColor=bg,ForeColor=ink,BorderStyle=BorderStyle.FixedSingle,TextAlign=HorizontalAlignment.Right};
                box.SetBounds(U(i%2==0?44:145),U(389+i/2*29),U(i%2==0?93:73),U(25));
                box.Enter+=delegate{box.BeginInvoke(new Action(box.SelectAll));};
                box.Validated+=delegate{CommitField(index);};
                box.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){
                    double now;
                    if(double.TryParse(box.Text,out now)){
                        box.Text=(now+(e.KeyCode==Keys.Up?1:-1)*(e.Shift?10:1)).ToString();
                        box.Modified=true;CommitField(index);
                    }
                    e.SuppressKeyPress=true;
                }};
                values[i]=box;side.Controls.Add(box);
            }
            link=B(side,"联动速度",16,446,98,ToggleLink);
            all=B(side,"全选",120,446,98,SelectAllPoints);
            summary=L(side,"",16,617,205,58,muted);
            resetZoom=B(this,"时间适配",0,0,85,()=>{span=0;leftFrame=0;ruler.Invalidate();});
        }
        void SyncSpeed(){
            var keys=selection.ToList();
            for(int i=0;i<4;i++){
                var box=values[i]; bool input=i<2;
                var valid=keys.Where(k=>Model.Adjacent(k,input)!=null).ToList();
                box.Enabled=valid.Count!=0;
                if(box.Focused&&box.Modified)continue;
                var numbers=valid.Select(k=>i%2==0?SpeedOf(k,input)*units:Side(k,input).Influence*100).Select(n=>n.ToString("0.##")).Distinct().Take(2).ToList();
                box.Text=numbers.Count==1?numbers[0]:"—";box.Modified=false;
            }
            link.Enabled=keys.Count>0;
            Lit(link,keys.Count>0&&keys.All(k=>k.Joined));
            link.Text=keys.Count>0&&keys.All(k=>k.Joined)?"速度已联动":"联动速度";
            all.Text="全选  Ctrl+A";
            summary.Visible=side.Height>=U(674);
            summary.Text="多选时可统一输入数值，横线表示各点不同或没有相邻段。按 Enter 确认。";
        }
        static Velocity Side(Key k,bool input){return input?k.In:k.Out;}
        double SpeedOf(Key k,bool input){
            var s=Model.Adjacent(k,input);
            return s==null?0:Segment.Speed(Side(k,input),s.Mean);
        }
        static double Clamp(double n,double lo,double hi){return Math.Max(lo,Math.Min(hi,n));}
        void SetVelocity(Key k,bool input,double speed){
            var a=Model.Adjacent(k,input);
            if(a==null)return;
            var v=Side(k,input);var b=k.Joined?Model.Adjacent(k,!input):null;
            double cap=a.Mean/v.Influence;
            if(b!=null)cap=Math.Min(cap,b.Mean/Side(k,!input).Influence);
            v.Speed=Clamp(speed,0,cap);
            if(b!=null)Side(k,!input).Speed=v.Speed;
        }
        void SetInfluence(Key k,bool input,double value){
            var a=Model.Adjacent(k,input);
            if(a==null)return;
            var v=Side(k,input);double speed=SpeedOf(k,input);
            v.Influence=Clamp(value,.001,speed>0?Math.Min(.995,a.Mean/speed):.995);
        }
        void ToggleLink(){
            if(selection.Count==0)return;
            bool join=!selection.All(k=>k.Joined);
            Batch(k=>{
                k.Joined=join;
                if(join&&Model.Adjacent(k,true)!=null&&Model.Adjacent(k,false)!=null)
                    SetVelocity(k,true,(SpeedOf(k,true)+SpeedOf(k,false))*.5);
            });
        }
        void CommitField(int index){
            var box=values[index];if(syncing||!box.Modified)return;
            box.Modified=false;
            bool input=index<2;
            double val;
            if(double.TryParse(box.Text,NumberStyles.Float,CultureInfo.CurrentCulture,out val)&&!double.IsNaN(val)&&!double.IsInfinity(val)&&selection.Count>0){
                Batch(k=>{if(index%2==0)SetVelocity(k,input,val/units);else SetInfluence(k,input,val/100);});
            }else Sync();
        }
    }
}
