using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ScriptPortal.Vegas;

namespace QuickReplace {
    public sealed class Command:ICustomCommandModule {
        readonly CustomCommand action=new CustomCommand(CommandCategory.Tools,"QuickReplaceEvents");
        readonly Timer timer=new Timer{Interval=300};
        Shortcut shortcut;
        Vegas host;
        PanelWindow panel;
        public void InitializeModule(Vegas v){
            host=v;
            action.DisplayName="Quick Replace · 批量替换素材";
            action.CanAddToMenu=action.CanAddToToolbar=action.CanAddToKeybindings=true;
            action.Invoked+=delegate{Run();};
            timer.Tick+=delegate{
                if(shortcut!=null||host.MainWindow.Handle==IntPtr.Zero)return;
                timer.Stop();shortcut=new Shortcut(host.MainWindow.Handle,Run);
            };
            timer.Start();
        }
        public ICollection GetCustomCommands(){return new[]{action};}
        void Run(){
            try{
                if(panel!=null&&!panel.IsDisposed&&panel.Visible){
                    panel.TryTimeline();return;
                }
                panel=new PanelWindow(host,new Selection(host.Project));
                panel.Show(host.MainWindow);
            }catch(Exception e){MessageBox.Show(host.MainWindow,e.Message,"Quick Replace");}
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
                if (active && !bound) bound = RegisterHotKey(Handle,1,0x4003,(uint)Keys.B);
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


