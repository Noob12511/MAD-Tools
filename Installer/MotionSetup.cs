using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;

namespace MadSetup {
 internal sealed class MotionWindow : Form {
    readonly ComboBox host=new ComboBox();
    readonly Button install=new Button();
    readonly TextBox log=new TextBox();
    static bool HasApi(string folder){
        return Path.IsPathRooted(folder) && File.Exists(Path.Combine(folder,"ScriptPortal.Vegas.dll"));
    }
    internal MotionWindow(){
        Text="MAD Tools  ·  Motion Path  ·  beta.4";
        Font=new Font("Microsoft YaHei UI",9F);
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(604,382);MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;
        StartPosition=FormStartPosition.CenterScreen;BackColor=Color.White;
        var title=new Label{Text="Motion Path · 贝塞尔运动轨迹",Font=new Font(Font.FontFamily,15,FontStyle.Bold)};
        title.SetBounds(20,16,570,36);
        var hint=new Label{Text="先保存工程并退出 VEGAS。请选择要使用的 VEGAS 程序目录。"};
        hint.SetBounds(22,60,567,30);host.SetBounds(22,95,462,30);
        string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"VEGAS");
        if(Directory.Exists(root))foreach(string dir in Directory.GetDirectories(root).Where(HasApi))host.Items.Add(dir);
        if(host.Items.Count==1)host.SelectedIndex=0;
        var browse=new Button{Text="浏览…"};browse.SetBounds(493,92,88,32);
        browse.Click+=delegate{
            using(var d=new FolderBrowserDialog{Description="选择含 ScriptPortal.Vegas.dll 的程序目录",ShowNewFolderButton=false}){
                if(Directory.Exists(host.Text))d.SelectedPath=host.Text;
                if(d.ShowDialog(this)==DialogResult.OK)host.Text=d.SelectedPath;
            }
        };
        log.Multiline=true;log.ReadOnly=true;log.ScrollBars=ScrollBars.Vertical;log.SetBounds(22,140,559,164);
        log.Text="只安装 Motion Path 扩展和素材预览助手，不修改 REAPER。"+Environment.NewLine+
            "安装时按本机 VEGAS 接口编译，不联网。预览视频时如缺 FFmpeg，会另行提示。"+Environment.NewLine+
            "同名文件会先备份。多版本 VEGAS 共用当前用户的扩展目录。";
        install.Text="安装 Motion Path";install.SetBounds(417,322,164,38);
        install.Click+=delegate{RunInstall();};
        Controls.AddRange(new Control[]{title,hint,host,browse,log,install});
    }
    void RunInstall(){
        try{
            string dir=host.Text.Trim().Trim('"');
            if(!HasApi(dir))throw new Exception("请选择含 ScriptPortal.Vegas.dll 的 VEGAS 程序目录。");
            if(Process.GetProcesses().Any(p=>Regex.IsMatch(p.ProcessName,@"^vegas(?:\d+)?(?:\.\d+)?$",RegexOptions.IgnoreCase)))
                throw new Exception("请保存工程并退出 VEGAS 后重试。");
            install.Enabled=false;UseWaitCursor=true;log.Text="正在按本机 VEGAS 接口编译…";Refresh();
            var kit=new Install();
            kit.MotionOnly(dir,Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            kit.Commit(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools","Backups"));
            log.Text="安装完成。启动 VEGAS，选一个视频事件，按 Ctrl + Alt + J。也可从「工具 → 扩展」打开 Motion Path。\r\n"+String.Join("\r\n",kit.report);
        }catch(Exception ex){log.Text="安装未完成。请复制下方信息反馈。\r\n"+ex.Message.Replace("\r\n","\n").Replace("\n","\r\n");}
        finally{UseWaitCursor=false;install.Enabled=true;}
    }
    [STAThread] public static void Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MotionWindow());
    }
 }
}
