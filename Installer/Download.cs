using System;
using System.Net;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Threading.Tasks;
using OtmTimeline;
namespace MadSetup {
 internal class Fetch:Form {
    WebClient web;
    bool stopped,done;
    internal string error;
    internal readonly ProgressBar bar=new ProgressBar{Left=22,Top=62,Width=417,Height=12};
    internal readonly Label note=new Label{Left=22,Top=20,Width=420,Height=31};
    internal Fetch(string title,string url,string file){
        Text="MAD Tools  ·  下载组件";Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;MaximizeBox=MinimizeBox=false;
        FormBorderStyle=FormBorderStyle.FixedDialog;StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(462,148);
        var cancel=new Button{Text="跳过此项",Left=330,Top=93,Width=110,Height=34};
        note.Text="正在连接 GitHub…";Controls.AddRange(new Control[]{bar,note,cancel});
        cancel.Click+=delegate{Close();};
        FormClosing+=delegate(object s,FormClosingEventArgs e){if(!done){e.Cancel=true;stopped=true;cancel.Enabled=false;if(web!=null)web.CancelAsync();}};
        Shown+=async delegate{
            try{
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                using(web=new WebClient()){
                    web.Headers[HttpRequestHeader.UserAgent]="MAD-Tools";
                    web.DownloadProgressChanged+=delegate(object s,DownloadProgressChangedEventArgs e){
                        bar.Value=Math.Max(0,Math.Min(100,e.ProgressPercentage));note.Text="正在下载 "+title+"    "+bar.Value+"%";
                    };
                    var operation=web.DownloadFileTaskAsync(new Uri(url),file);
                    if(await Task.WhenAny(operation,Task.Delay(300000))!=operation){web.CancelAsync();error="连接超时";}
                    await operation;
                }
            }catch(Exception ex){if(error==null)error=ex.Message;}
            finally{if(stopped)error="已跳过";done=true;Close();}
        };
    }
    static void Download(IWin32Window owner,string title,string url,string file){
        using(var f=new Fetch(title,url,file)){f.ShowDialog(owner);if(f.error!=null)throw new IOException(f.error);}
    }
    static string Stage(){return Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"MAD-"+Guid.NewGuid().ToString("N"))).FullName;}
    static void Clean(string dir){try{File.Delete(Path.Combine(dir,"download.zip"));Directory.Delete(dir,false);}catch{}}
    static void Attempt(Install kit,string name,Action fn){
        try{fn();kit.report.Add(name+" 已配置。");}
        catch(Exception ex){kit.report.Add(name+" 暂未配置（"+ex.Message+"）。可重新运行安装器补装。");}
    }
    internal static void Apply(IWin32Window owner,Choices page){
        var kit=page.kit;var d=page.data;
        if(page.getDesk!=null&&(page.getDesk.Checked||page.zip!=null)){
            Attempt(kit,"四季动效台",delegate{
                var stage=Stage();
                try{
                    var path=page.zip;
                    if(page.getDesk.Checked){path=Path.Combine(stage,"download.zip");Download(owner,"四季动效台",DeskArchive.Url,path);}
                    var bytes=DeskArchive.Read(path);
                    if(bytes==null)throw new IOException("请使用官方 v1.0.0 压缩包");
                    Install.Write(Path.Combine(d.home,"Desk",DeskArchive.Name),bytes);
                }finally{Clean(stage);}
            });
        }
        if(page.getFF!=null&&page.getFF.Checked){
            Attempt(kit,"FFmpeg 和 FFprobe",delegate{
                string stage=Stage();
                try{
                    var path=Path.Combine(stage,"download.zip");
                    Download(owner,"FFmpeg 和 FFprobe",MediaTools.Url,path);
                    Directory.CreateDirectory(d.home);
                    var target=MediaTools.Extract(path,d.home);
                    Install.Write(Path.Combine(d.home,"ffmpeg-path.txt"),System.Text.Encoding.UTF8.GetBytes(target));
                }finally{Clean(stage);}
            });
        }else if(page.ff!=null||d.ff!=null){
            Attempt(kit,"媒体工具",()=>Install.Write(Path.Combine(d.home,"ffmpeg-path.txt"),System.Text.Encoding.UTF8.GetBytes(page.ff??d.ff)));
        }
        if(page.msst!=null||d.msst!=null)Attempt(kit,"MSST 路径",()=>Install.Write(Path.Combine(d.home,"msst-root.txt"),System.Text.Encoding.UTF8.GetBytes(page.msst??d.msst)));
        if(page.ae!=null||d.ae!=null)Attempt(kit,"After Effects 路径",()=>Install.Write(Path.Combine(d.home,"QuickRoto","AfterFX.exe.txt"),System.Text.Encoding.UTF8.GetBytes(page.ae??d.ae)));
    }
 }
}
