using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ScriptPortal.Vegas;

namespace OtmTimeline {
    public sealed class Extension : ICustomCommandModule {
        Vegas host;
        HelperWindow panel;
        TimelineDrop drop;
        readonly Timer init = new Timer { Interval = 650 };
        readonly CustomCommand command = new CustomCommand(CommandCategory.Tools,"OtmHelperTimeline");
        readonly CustomCommand desk=new CustomCommand(CommandCategory.Tools,"EikiSend");
        readonly CustomCommand paste = new CustomCommand(CommandCategory.Tools,"OtmReaperPaste");
        Shortcut shortcut;
        string issue;
        int attempts;

        public void InitializeModule(Vegas vegas) {
            host = vegas;
            command.DisplayName = "音 MAD · 快速对轨";
            desk.DisplayName="发送至动效编辑器";
            desk.CanAddToKeybindings=desk.CanAddToMenu=desk.CanAddToToolbar=true;
            desk.Invoked+=delegate{SendDesk();};
            command.CanAddToKeybindings = command.CanAddToMenu = command.CanAddToToolbar = true;
            command.Invoked += delegate { Open(null); };
            paste.DisplayName="音 MAD · 粘贴 REAPER 物件";
            paste.CanAddToKeybindings=paste.CanAddToMenu=paste.CanAddToToolbar=true;
            paste.Invoked+=delegate { Paste(true); };
            init.Tick += Start;
            init.Start();
        }
        public ICollection GetCustomCommands() { return new[] { command,paste,desk }; }
        bool audioReady;
        void Audio(){
            if(audioReady)return;
            string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            foreach(var path in new[]{Path.Combine(docs,"OtmHelper","NAudio-2.4.0"),Environment.GetEnvironmentVariable("MAD_NAUDIO"),Path.Combine(host.InstallationDirectory,"Script Menu","DLL"),
              Path.Combine(docs,"Vegas Script Menu","DLL"),Path.Combine(docs,"OtmHelper","DLL"),
              Path.GetDirectoryName(typeof(Extension).Assembly.Location)}){
                if(String.IsNullOrEmpty(path))continue;
                var core=Path.Combine(path,"NAudio.Core.dll");var midi=Path.Combine(path,"NAudio.Midi.dll");
                if(!File.Exists(core) || !File.Exists(midi))continue;
                Assembly.LoadFrom(core);Assembly.LoadFrom(midi);audioReady=true;return;
            }
            throw new FileNotFoundException("未找到 NAudio.Core.dll 和 NAudio.Midi.dll。可将两者放到文档下的 OtmHelper\\DLL，或设置 MAD_NAUDIO 目录。");
        }
        void SendDesk(){if(!DeskArchive.Available)return;Open(null);if(panel!=null&&!panel.IsDisposed)panel.ConnectDesk();}
        void Paste(bool options){
            try {
                if(!audioReady)Audio();
                using(var dialog=new PasteWindow(host)){
                    if(options)dialog.ShowDialog(host.MainWindow);else dialog.PasteClipboard();
                }
            }catch(Exception ex){MessageBox.Show(host.MainWindow,ex.Message,"粘贴 REAPER 物件");}
        }

        void Start(object sender,EventArgs args) {
            try {
                if (host.MainWindow.Handle == IntPtr.Zero || host.TimelineWindow.Handle == IntPtr.Zero) return;
                if (shortcut == null) shortcut = new Shortcut(host.MainWindow.Handle,delegate { Open(null); },delegate{Paste(false);},SendDesk);
                Audio();
                if (drop == null) drop = new TimelineDrop(host,Open);
                issue = null;
                init.Stop();
            } catch (Exception ex) {
                issue = "直接拖放不可用，可拖入面板。 " + ex.Message;
                if (++attempts >= 10) init.Stop();
            }
        }

        void Open(string message) {
            try {
                if(!audioReady){try{Audio();}catch(Exception ex){MessageBox.Show(host.MainWindow,ex.Message,"MIDI 时间轴");}}
                if (panel == null || panel.IsDisposed) panel = new HelperWindow(host);
                if (!panel.Visible) panel.Show(host.MainWindow);
                panel.Activate();
                panel.CaptureSelection();
                if (message != null || issue != null) panel.Status(message ?? issue);
            } catch (Exception ex) { MessageBox.Show(host.MainWindow,ex.Message,"Otomad Helper"); }
        }
    }

    // The shortcut exists only while the VEGAS frame has focus.
    internal sealed class Shortcut : NativeWindow {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint mods,uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        readonly IntPtr frame;
        readonly Action open,paste,send;
        readonly Timer focus = new Timer { Interval = 180 };
        bool bound,pasteBound,deskBound;
        public Shortcut(IntPtr owner,Action action,Action pasteAction,Action sendAction) {
            send=DeskArchive.Available?sendAction:null;
            frame = owner; open = action; paste=pasteAction;
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
            focus.Tick += delegate {
                bool active = GetForegroundWindow() == frame;
                if(active&&send!=null&&!deskBound)deskBound=RegisterHotKey(Handle,3,0x4007,(uint)Keys.M);
                if(!active&&deskBound){UnregisterHotKey(Handle,3);deskBound=false;}
                if (active && !bound) bound = RegisterHotKey(Handle,1,0x4003,(uint)Keys.M);
                if (!active && bound) { UnregisterHotKey(Handle,1); bound = false; }
                if (active && !pasteBound) pasteBound=RegisterHotKey(Handle,2,0x4007,(uint)Keys.V);
                if (!active && pasteBound) { UnregisterHotKey(Handle,2);pasteBound=false; }
            };
            focus.Start();
        }
        protected override void WndProc(ref Message message) {
            if (message.Msg == 0x0312 && GetForegroundWindow() == frame) {
                if(message.WParam.ToInt32()==3)send();else if(message.WParam.ToInt32()==2)paste();else open();
            }
            else base.WndProc(ref message);
        }
    }
}
