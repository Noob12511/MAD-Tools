using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Text;
using System.Net;
using System.Reflection;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Collections.Generic;
using OtmTimeline;

namespace MadSetup {
 internal class Resources {
    internal string ff,ae,msst;
    internal bool desk,video,reaper,models;
    internal string home,root;
    internal static string Read(string path){try{return File.ReadAllText(path).Trim().Trim('"');}catch{return "";}}
    internal static bool AeOK(string path){
        return File.Exists(path)&&String.Equals(Path.GetFileName(path),"AfterFX.exe",StringComparison.OrdinalIgnoreCase)&&File.Exists(Path.ChangeExtension(path,".com"));
    }
    static string Adobe(string home){
        var paths=new List<string>{Read(Path.Combine(home,"QuickRoto","AfterFX.exe.txt")),Environment.GetEnvironmentVariable("MAD_AFTERFX")};
        try{paths.Add(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\AfterFX.exe","",null) as string);}catch{}
        try{
            var baseDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Adobe");
            foreach(var dir in Directory.GetDirectories(baseDir,"Adobe After Effects *").OrderByDescending(x=>x))
                paths.Add(Path.Combine(dir,"Support Files","AfterFX.exe"));
        }catch{}
        return paths.FirstOrDefault(AeOK);
    }
    internal static bool MsstOK(string dir){
        if(String.IsNullOrEmpty(dir)||!Directory.Exists(dir))return false;
        if(!new[]{"webUI.py","webui.exe","inference/msst_infer.py"}.Any(n=>File.Exists(Path.Combine(dir,n))))return false;
        return new[]{"workenv/python.exe","venv/Scripts/python.exe",".venv/Scripts/python.exe","python/python.exe","runtime/python.exe","python.exe"}.Any(n=>File.Exists(Path.Combine(dir,n)));
    }
    internal static bool HasModels(Install kit,string dir,string root){
        if(String.IsNullOrEmpty(dir))return false;
        foreach(string line in kit.Read("REAPER/Scripts/MAD/MSST_Local/models.tsv").Split('\n')){
            var cols=line.Trim().Split('\t');
            if(cols.Length>=5&&cols[1]!="local"&&File.Exists(Path.Combine(dir,"pretrain",cols[1],cols[0]))&&File.Exists(Path.Combine(dir,cols[2]))&&File.Exists(Path.Combine(dir,"inference/msst_infer.py")))return true;
        }
        foreach(string s in new[]{Path.Combine(root,"Scripts/MAD/MSST_Local/speech_models"),Path.Combine(root,"Scripts/MSST_Local/speech_models"),Path.Combine(dir,"speech_models"),Path.Combine(dir,"pretrain")}){
            if(File.Exists(Path.Combine(s,"bandit-split.ckpt"))&&File.Exists(Path.Combine(dir,"modules/bandit_v2/bandit.py")))return true;
            if(new[]{"moss16.pt","MossFormer2_SS_16K.yaml","mossformer2_ss/mossformer2.py"}.All(n=>File.Exists(Path.Combine(s,n))))return true;
        }
        return false;
    }
    static IEnumerable<string> Roots(string home,string root){
        yield return Read(Path.Combine(home,"msst-root.txt"));
        yield return Environment.GetEnvironmentVariable("MAD_MSST_ROOT");
        var ini=Read(Path.Combine(root,"reaper-extstate.ini"));
        bool section=false;
        foreach(var raw in ini.Split('\n')){
            var line=raw.Trim();
            if(line.StartsWith("["))section=line.Equals("[MAD_Resources]",StringComparison.OrdinalIgnoreCase);
            if(section&&line.StartsWith("MSST=",StringComparison.OrdinalIgnoreCase))yield return line.Substring(5);
        }
        yield return Path.Combine(root,"Scripts/MAD/MSST_Local/msst");
        yield return Path.Combine(root,"Scripts/MAD/msst");
        var dirs=new List<string>{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),Path.GetDirectoryName(home)};
        try{dirs.AddRange(DriveInfo.GetDrives().Where(x=>x.DriveType==DriveType.Fixed).Select(x=>x.Name));}catch{}
        foreach(string drive in dirs)foreach(string n in new[]{"MSST/msst","MSST","MSST-WebUI","Music-Source-Separation-Training"})yield return Path.Combine(drive,n);
    }
    internal static string FindPair(string dir){
        if(String.IsNullOrEmpty(dir))return null;
        return new[]{"ffmpeg/bin","ffmpeg","bin","workenv",""}.Select(n=>Path.Combine(dir,n,"ffmpeg.exe")).FirstOrDefault(x=>MediaTools.Valid(x,true));
    }
    internal static Resources Detect(Install kit,string home,string root,bool reaper,bool video){
        var d=new Resources{home=home,root=root,reaper=reaper,video=video};
        if(video){d.desk=DeskArchive.Available;try{d.ae=Adobe(home);}catch{}}
        if(reaper)try{
            foreach(string path in Roots(home,root)){
                try{
                    if(!MsstOK(path))continue;
                    if(d.msst==null)d.msst=Path.GetFullPath(path);
                    if(HasModels(kit,path,root)){d.msst=Path.GetFullPath(path);d.models=true;break;}
                }catch{}
            }
        }catch{}
        try{d.ff=MediaTools.Find(reaper)??FindPair(d.msst);if(d.ff!=null)d.ff=Path.GetFullPath(d.ff);}catch{}
        return d;
    }
 }
 internal class Choices:Form {
    internal Resources data;
    internal Install kit;
    internal CheckBox getDesk,getFF;
    internal string zip,ff,ae,msst;
    internal Button confirm,skip;
    internal Label state;
    Label deskInfo,ffInfo,aeInfo,msInfo,aeTitle,msTitle;
    readonly Color ink=Color.FromArgb(27,42,59), muted=Color.FromArgb(74,94,113),accent=Color.FromArgb(0,104,108);
    int y;
    T Add<T>(T c,string text,int x,int top,int w,int h)where T:Control{
        c.SetBounds(x,top,w,h);c.Text=text;Controls.Add(c);return c;
    }
    Label TextAt(string text,int x,int top,int w,int h,bool bold=false){
        var a=Add(new Label{TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true,ForeColor=bold?ink:muted},text,x,top,w,h);
        if(bold)a.Font=new Font(Font,FontStyle.Bold);return a;
    }
    Button Btn(string text,int x,int yy,int w,Action action,bool primary=false){
        var b=Add(new Button{FlatStyle=FlatStyle.Flat,BackColor=primary?accent:Color.White,ForeColor=primary?Color.White:ink,Cursor=Cursors.Hand},text,x,yy,w,34);
        b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=Color.FromArgb(199,211,219);
        b.Click+=delegate{action();};return b;
    }
    void Line(){Add(new Panel{BackColor=Color.FromArgb(222,230,235)},"",24,y,602,1);}
    CheckBox Pick(string text){
        var c=Add(new CheckBox{Font=new Font(Font,FontStyle.Bold),ForeColor=ink},text,26,y+10,460,26);
        c.CheckedChanged+=delegate{RefreshAction();};return c;
    }
    void RefreshAction(){
        if(confirm!=null)confirm.Text=((getDesk!=null&&getDesk.Checked)||(getFF!=null&&getFF.Checked))?"下载并安装":"确认安装";
    }
    string Browse(string filter,string title){
        using(var picker=new OpenFileDialog{Filter=filter,Title=title,CheckFileExists=true})return picker.ShowDialog(this)==DialogResult.OK?picker.FileName:null;
    }
    void DeskLocal(){
        string f=Browse("四季动效台 v1.0.0 |*.zip","选择官方发行包 "+DeskArchive.Name);
        if(f==null)return;
        bool valid=false;try{valid=DeskArchive.Read(f)!=null;}catch{}
        if(!valid){MessageBox.Show(this,"请选择官方发布的 "+DeskArchive.Name+"。","选择压缩包");return;}
        zip=f;getDesk.Checked=false;deskInfo.Text="已选择 "+Path.GetFileName(f);
    }
    void FFLocal(){
        var f=Browse("FFmpeg|ffmpeg.exe","选择 ffmpeg.exe");if(f==null)return;
        if(!MediaTools.Valid(f,data.reaper)){MessageBox.Show(this,data.reaper?"请选用包含 ffmpeg.exe 和 ffprobe.exe 的文件夹。":"请选择 ffmpeg.exe。");return;}
        ff=f;if(getFF!=null)getFF.Checked=false;ffInfo.Text=f;
    }
    void AELocal(){
        var f=Browse("After Effects|AfterFX.exe","选择 Support Files 中的 AfterFX.exe");if(f==null)return;
        if(!Resources.AeOK(f)){MessageBox.Show(this,"请确认同一目录中有 AfterFX.exe 和 AfterFX.com。");return;}
        ae=f;aeInfo.Text=f;aeTitle.Text="Quick Roto    ·    已选择 After Effects";
    }
    void MSLocal(){
        using(var p=new FolderBrowserDialog{Description="选择包含 webUI.py 或 webui.exe 和配套 Python 的 MSST 目录",ShowNewFolderButton=false}){
            if(p.ShowDialog(this)!=DialogResult.OK)return;
            var f=p.SelectedPath;
            if(!Resources.MsstOK(f)&&Resources.MsstOK(Path.Combine(f,"msst")))f=Path.Combine(f,"msst");
            if(!Resources.MsstOK(f)){MessageBox.Show(this,"这个目录里没有找到 MSST 和配套 Python。请选择 MSST WebUI 根目录。");return;}
            msst=f;bool ready=Resources.HasModels(kit,f,data.root);
            msTitle.Text="快速 MSST    ·    "+(ready?"已选择目录":"待添加模型");
            msInfo.Text=ready?f:"已选中 MSST，尚未找到支持的模型。可稍后添加。";
            var pair=Resources.FindPair(f);
            if(pair!=null&&ff==null&&data.ff==null){ff=pair;getFF.Checked=false;ffInfo.Text="已找到 MSST 自带的 FFmpeg 和 FFprobe";}
        }
    }
    internal Choices(Install setup,Resources detected){
        kit=setup;data=detected;
        Text="MAD Tools  ·  安装选项";BackColor=Color.White;ForeColor=ink;
        Font=new Font("Microsoft YaHei UI",9.5f);AutoScaleMode=AutoScaleMode.None;
        StartPosition=FormStartPosition.CenterParent;MaximizeBox=MinimizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;
        var title=TextAt("选择需要的组件",24,14,600,36,true);title.Font=new Font(Font.FontFamily,15,FontStyle.Bold);
        TextAt("只下载勾选的项目。跳过的组件可随时重新运行安装器补装。",25,52,600,25);
        y=90;
        if(data.video){
            Line();
            if(!data.desk){
                getDesk=Pick("下载四季动效台    ·    680 KiB");
                deskInfo=TextAt("用于编辑 MIDI 动效。跳过后仍可使用快速对轨和铺满。",46,y+36,566,23);
                var a=Add(new LinkLabel{LinkColor=accent,ActiveLinkColor=accent,VisitedLinkColor=accent,LinkBehavior=LinkBehavior.HoverUnderline},"来源  Shikieiki78 / Eiki-YTPMV-Maker  ·  v1.0.0  ↗",46,y+61,536,23);
                a.LinkClicked+=delegate{try{Process.Start("https://github.com/Shikieiki78/Eiki-YTPMV-Maker/releases/tag/v1.0.0");}catch{}};
                Btn("选择本地 ZIP",496,y+10,129,DeskLocal);
                var hint=deskInfo.Text;
                getDesk.CheckedChanged+=delegate{deskInfo.Text=getDesk.Checked?"从原作者的 GitHub 发布页下载，安装后可在快速对轨中打开。":zip==null?hint:"已选择 "+Path.GetFileName(zip);};
                y+=93;
            }else{TextAt("四季动效台    ·    已安装",26,y+7,580,32,true);y+=47;}
        }
        Line();
        if(data.ff==null){
            getFF=Pick("下载 FFmpeg 和 FFprobe    ·    114 MiB");
            ffInfo=TextAt("未找到所需媒体工具。用于视频预览、音频转换和分离。",46,y+37,567,25);
            Btn("选择本地文件",496,y+11,129,FFLocal);
            var hint=ffInfo.Text;
            getFF.CheckedChanged+=delegate{ffInfo.Text=getFF.Checked?"从 Gyan 的 GitHub 发布页下载 FFmpeg 9.1。":ff??hint;};
        }else{
            TextAt("媒体工具    ·    已找到",26,y+8,450,26,true);
            ffInfo=TextAt(data.ff,26,y+36,590,24);
            Btn("更改路径",496,y+10,129,FFLocal);
        }
        y+=72;
        if(data.reaper){
            Line();msTitle=TextAt("快速 MSST    ·    "+(data.msst==null?"未识别到安装路径":data.models?"已找到":"待添加模型"),26,y+9,460,26,true);
            msInfo=TextAt(data.msst==null?"选择 MSST WebUI 目录。跳过后暂时无法分离人声。":data.models?data.msst:"已找到 MSST 和 Python，尚未找到支持的模型。",26,y+36,595,26);
            Btn("选择目录",496,y+10,129,MSLocal);y+=72;
        }
        if(data.video){
            Line();aeTitle=TextAt("Quick Roto    ·    "+(data.ae==null?"未识别到 After Effects 路径":"已找到 After Effects"),26,y+9,460,26,true);
            aeInfo=TextAt(data.ae??"选择 AfterFX.exe。跳过后暂时无法使用快速抠图。",26,y+36,595,26);
            Btn("选择程序",496,y+10,129,AELocal);y+=72;
        }
        Line();
        state=TextAt(data.video?(data.reaper?"NAudio 已随安装包提供。MSST 和 After Effects 仅连接本地程序。":"NAudio 已随安装包提供。After Effects 仅连接本地程序。"):"MSST 仅连接本地程序，其他脚本可独立使用。",25,y+9,605,27);
        skip=Btn("跳过并安装",331,y+48,137,()=>{DialogResult=DialogResult.Ignore;});
        confirm=Btn("确认安装",480,y+48,145,()=>{DialogResult=DialogResult.OK;},true);
        Btn("返回",25,y+48,86,()=>{DialogResult=DialogResult.Cancel;});
        ClientSize=new Size(650,y+101);
    }
 }
}

