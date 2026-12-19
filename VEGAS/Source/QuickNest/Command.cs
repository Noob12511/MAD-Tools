using System;
using System.Windows.Forms;
using System.Drawing;
using System.Collections;
using System.Runtime.InteropServices;
using ScriptPortal.Vegas;

namespace QuickNest {
    public sealed class Command:ICustomCommandModule {
        readonly CustomCommand action=new CustomCommand(CommandCategory.Tools,"QuickNestSelected");
        readonly Timer ready=new Timer{Interval=300};
        Vegas host;
        Shortcut shortcut;
        bool busy;
        public void InitializeModule(Vegas v){
            host=v;
            action.DisplayName="Quick Nest · 快速嵌套";
            action.CanAddToMenu=action.CanAddToToolbar=action.CanAddToKeybindings=true;
            action.Invoked+=delegate{Run();};
            ready.Tick+=delegate{
                if(shortcut!=null||host.MainWindow.Handle==IntPtr.Zero)return;
                ready.Stop();shortcut=new Shortcut(host.MainWindow.Handle,Run);
            };
            ready.Start();
        }
        public ICollection GetCustomCommands(){return new[]{action};}
        void Run(){
            if(busy)return;
            busy=true;
            try{
                if(host.Transport.IsRecording)throw new Exception("请在录制结束后再嵌套。");
                var plan=Plan.Capture(host.Project);
                using(var dialog=new NameDialog(plan)){
                    if(dialog.ShowDialog(host.MainWindow)!=DialogResult.OK)return;
                    if(host.Transport.IsPlaying)host.Transport.Stop();
                    Cursor saved=Cursor.Current;
                    try{Cursor.Current=Cursors.WaitCursor;Nesting.Create(host,plan,dialog.SequenceName);}
                    finally{Cursor.Current=saved;}
                }
                host.UpdateUI();
            }catch(Exception ex){MessageBox.Show(host.MainWindow,ex.Message,"Quick Nest · 快速嵌套",MessageBoxButtons.OK,MessageBoxIcon.Information);}
            finally{busy=false;}
        }
    }
    internal sealed class NameDialog:Form {
        readonly TextBox input;
        public string SequenceName {get{return input.Text;}}
        public NameDialog(Plan plan){
            Text="Quick Nest   /   快速嵌套";
            FormBorderStyle=FormBorderStyle.FixedDialog;ShowInTaskbar=false;ShowIcon=false;
            StartPosition=FormStartPosition.CenterParent;MaximizeBox=MinimizeBox=false;
            Font=new Font("Microsoft YaHei UI",10);
            AutoScaleMode=AutoScaleMode.None;
            BackColor=Color.FromArgb(32,37,45);ForeColor=Color.WhiteSmoke;ClientSize=new Size(410,154);
            var title=new Label{Text="序列名称",Left=20,Top=14,Width=300,Height=23};
            input=new TextBox{Text=plan.Suggest(),Left=21,Top=42,Width=368,BorderStyle=BorderStyle.FixedSingle,
                Font=new Font(Font.FontFamily,12),BackColor=Color.FromArgb(21,25,31),ForeColor=ForeColor,TabIndex=0};
            var warning=new Label{Text="",Left=18,Top=74,Width=380,Height=22,ForeColor=Color.FromArgb(255,190,115),Font=new Font(Font.FontFamily,9)};
            var ok=new Button{Text="创建",Left=301,Top=102,Width=88,Height=34,BackColor=Color.FromArgb(92,222,205),
                ForeColor=BackColor,FlatStyle=FlatStyle.Flat,TabIndex=1};
            var cancel=new Button{Text="取消",Left=204,Top=102,Width=88,Height=34,BackColor=Color.FromArgb(59,66,78),
                FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Cancel,TabIndex=2,CausesValidation=false};
            ok.FlatAppearance.BorderSize=cancel.FlatAppearance.BorderSize=0;
            Controls.AddRange(new Control[]{title,input,warning,cancel,ok});
            AcceptButton=ok;CancelButton=cancel;
            using(var g=CreateGraphics()){
                float scale=Math.Max(1f,g.DpiX/96f);
                if(scale>1.01f)Scale(new SizeF(scale,scale));
            }
            ActiveControl=input;
            input.KeyDown+=(o,e)=>{
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;ok.PerformClick();}
            };
            Shown+=delegate{input.Focus();input.SelectAll();};
            input.TextChanged+=delegate{warning.Text="";};
            ok.Click+=delegate{
                try{plan.Target(input.Text);DialogResult=DialogResult.OK;}
                catch(Exception e){warning.Text=e.Message;input.Focus();input.SelectAll();}
            };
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
                if (active && !bound) bound = RegisterHotKey(Handle,1,0x4003,(uint)Keys.N);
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
