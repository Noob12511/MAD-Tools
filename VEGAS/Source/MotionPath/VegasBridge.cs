using System;
using System.Windows.Forms;
using System.Collections;
using System.Linq;
using System.Runtime.InteropServices;
using System.Globalization;
using ScriptPortal.Vegas;
namespace MotionPath {
    public sealed class Command : ICustomCommandModule {
        readonly CustomCommand cmd=new CustomCommand(CommandCategory.Tools,"BezierMotionPath");
        Vegas host;
        Timer ready=new Timer{Interval=350};
        Shortcut shortcut;
        bool busy;
        public void InitializeModule(Vegas vegas){
            host=vegas;
            cmd.DisplayName="Motion Path · 贝塞尔运动轨迹";
            cmd.CanAddToMenu=cmd.CanAddToToolbar=cmd.CanAddToKeybindings=true;
            cmd.Invoked+=delegate{Run();};
            ready.Tick+=delegate{
                if(host.MainWindow.Handle==IntPtr.Zero||shortcut!=null)return;
                ready.Stop();shortcut=new Shortcut(host.MainWindow.Handle,Run);
            };
            ready.Start();
        }
        public ICollection GetCustomCommands(){return new[]{cmd};}
        void Run(){
            if(busy)return;
            busy=true;
            try{
                var p=host.Project;
                var list=p.Tracks.Cast<Track>().SelectMany(tr=>tr.Events.Cast<TrackEvent>()).OfType<VideoEvent>().Where(e=>e.Selected).ToArray();
                if(list.Length!=1)throw new Exception("请先在时间轴上选中一个视频或图片事件。");
                var ev=list[0];
                if(ev.Locked)throw new Exception("请先解除视频事件的锁定。");
                if(ev.ActiveTake==null)throw new Exception("事件没有可用的素材。");
                var m=Bridge.Load(ev);
                int at=(int)(host.Transport.CursorPosition-ev.Start).FrameCount;
                var t=ev.ActiveTake;
                string path=null;double dur=0;
                try{path=t.MediaPath;dur=t.Media.Length.ToMilliseconds()/1000;}catch{}
                using(var ui=new Editor(m,p.Video.Width,p.Video.Height,p.Video.FrameRate,at,
                      path,t.Offset.ToMilliseconds()/1000,ev.PlaybackRate,ev.Loop?dur:0)){
                    if(ui.ShowDialog(host.MainWindow)!=DialogResult.OK)return;
                    using(var u=new UndoBlock(p,"贝塞尔运动轨迹")){
                        try{Bridge.Apply(host,ev,ui.Model,ui.Remove);}
                        catch{u.Cancel=true;throw;}
                    }
                }
                host.UpdateUI();
            }catch(Exception ex){MessageBox.Show(host.MainWindow,ex.Message,"Motion Path",MessageBoxButtons.OK,MessageBoxIcon.Information);}
            finally{busy=false;}
        }
    }
    public static class Bridge {
        static readonly Guid id=new Guid("bf63d63a-4dce-4165-b569-4d33fb022b70");
        const string pip="{Svfx:com.vegascreativesoftware:pictureinpicture}";
        public static Curve Load(VideoEvent ev){
            var p=ev.Project;
            double aspect=p.Video.Width*p.Video.PixelAspectRatio/p.Video.Height;
            int end=Math.Max(0,checked((int)ev.Length.FrameCount)-1);
            var data=ev.CustomData.GetBytes(id);
            if(data==null||data.Length==0){
                var c=new Curve(end,aspect);
                c.Add(0,new V(.5,.5));return c;
            }
            Curve m=Curve.Decode(data,aspect);
            if(end!=m.End){
                // Preserve relative timing after changing the event length.
                foreach(Key k in m.Keys)k.F=(int)Math.Round(k.F*(double)end/Math.Max(1,m.End));
                m.Keys=m.Keys.GroupBy(k=>k.F).Select(g=>g.Last()).ToList();
                m.End=end;m.Rebuild();
            }
            return m;
        }
        static string Signature(Effect fx){
            var ofx=fx.OFXEffect;
            var loc=(OFXDouble2DParameter)ofx["Location"];
            if(!loc.IsAnimated)return "";
            var k=loc.Keyframes;
            int n=k.Count;
            if(n==0)return "";
            string s=n+"|"+Math.Round(((OFXDoubleParameter)ofx["Scale"]).Value,5).ToString(CultureInfo.InvariantCulture);
            foreach(int i in new[]{0,n/4,n/2,n*3/4,n-1}){
                var pt=k[i].Value;
                s+="|"+Math.Round(pt.X*100000)+","+Math.Round(pt.Y*100000);
            }
            return s;
        }
        static Effect Existing(VideoEvent ev,Curve m){
            if(m.EffectIndex<0)return null;
            var candidates=ev.Effects.Cast<Effect>().Where(f=>f.PlugIn.UniqueID==pip).ToList();
            if(candidates.Count==0)return null;
            var matches=candidates.Where(f=>Signature(f)==m.Signature).ToList();
            if(matches.Count==1)return matches[0];
            throw new Exception("画中画关键帧已被修改，或有多组相同的画中画。为保护现有特效，未写入。请先移除原轨迹对应的画中画，再重新应用。");
        }
        public static void Apply(Vegas host,VideoEvent ev,Curve m,bool remove){
            var p=ev.Project;
            var fx=Existing(ev,m);
            if(remove){
                if(fx!=null)ev.Effects.Remove(fx);
                ev.CustomData.DeleteData(id);return;
            }
            if(fx==null){
                var node=host.VideoFX.GetChildByUniqueID(pip);
                if(node==null)throw new Exception("找不到 VEGAS 画中画特效。");
                fx=new Effect(node);ev.Effects.Add(fx);
                fx.ApplyBeforePanCrop=false;
            }
            var o=fx.OFXEffect;
            var loc=(OFXDouble2DParameter)o["Location"];
            ((OFXDoubleParameter)o["Scale"]).Value=m.Scale;
            ((OFXDoubleParameter)o["DistortionScaleY"]).Value=m.Scale;
            loc.IsAnimated=true; loc.Keyframes.Clear();
            int first=m.Keys.First().F,last=m.Keys.Last().F;
            for(int i=0;i<=last;i++){
                if(i==1&&first>1)i=first;
                V v=m.At(i);
                // VP19 exposes only the time/value overload. Sample the speed curve before writing.
                loc.SetValueAtTime(ProjectTimecode.FromFrames(p,i),new OFXDouble2D{X=v.X,Y=1-v.Y});
            }
            // A write may rebuild the key collection. Set interpolation after the last write.
            var written=loc.Keyframes;
            if(written.Count==0)throw new Exception("画中画没有生成位置关键帧，已取消本次写入。");
            for(int i=0;i<written.Count;i++){
                var key=written[i];
                if(key.Interpolation!=OFXInterpolationType.Linear)key.Interpolation=OFXInterpolationType.Linear;
            }
            o.AllParametersChanged();
            m.EffectIndex=fx.Index;m.Signature=Signature(fx);
            ev.CustomData.SetBytes(id,m.Encode());
        }
    }
    internal sealed class Shortcut : NativeWindow {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint mods,uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        readonly IntPtr frame;
        readonly Action open;
        readonly Timer focus = new Timer { Interval = 180 };
        bool bound;
        public Shortcut(IntPtr owner,Action action) {
            frame = owner; open = action;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
            focus.Tick += delegate {
                bool active = GetForegroundWindow() == frame;
                if (active && !bound) bound = RegisterHotKey(Handle,1,0x4003,(uint)Keys.J);
                if (!active && bound) { UnregisterHotKey(Handle,1); bound = false; }
            };
            focus.Start();
        }
        protected override void WndProc(ref Message message) {
            if (message.Msg == 0x0312 && GetForegroundWindow() == frame) open();
            else base.WndProc(ref message);
        }
    }
}




