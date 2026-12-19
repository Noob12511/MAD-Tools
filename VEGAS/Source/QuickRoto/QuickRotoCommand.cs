using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ScriptPortal.Vegas;

namespace QuickRoto {
    public sealed class Command : ICustomCommandModule {
        readonly CustomCommand action = new CustomCommand(CommandCategory.Tools,"QuickRotoAE");
        readonly Timer focus = new Timer { Interval=180 };
        Vegas host;
        bool busy;
        Shortcut shortcut;
        public void InitializeModule(Vegas vegas) {
            host=vegas;
            action.DisplayName="Quick Roto · 快速抠图";
            action.CanAddToToolbar=action.CanAddToMenu=action.CanAddToKeybindings=true;
            action.Invoked+=delegate { Run(); };
            focus.Tick+=delegate {
                if (host.MainWindow.Handle == IntPtr.Zero) return;
                if (shortcut != null) return;
                focus.Stop();
                shortcut = new Shortcut(host.MainWindow.Handle,Run);
            };
            focus.Start();
        }
        public ICollection GetCustomCommands() { return new[]{action}; }
        void Run() {
            if (busy) return;
            busy=true;
            try {
                string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                var file=Path.Combine(docs,"Vegas Script Menu","Quick Roto.cs");
                if(!File.Exists(file))throw new FileNotFoundException("缺少 Quick Roto 脚本，请将 Quick Roto.cs 复制到以下位置再试：\n"+file);
                host.RunScriptFile(file);
            } catch(Exception e) { MessageBox.Show(host.MainWindow,e.Message,"Quick Roto"); }
            finally { busy=false; }
        }
    }
    // The shortcut exists only while the VEGAS frame has focus.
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
                if (active && !bound) bound = RegisterHotKey(Handle,1,0x4007,(uint)Keys.R);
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
