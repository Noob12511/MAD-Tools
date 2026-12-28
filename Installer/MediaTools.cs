using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Shared resolver invoked only for operations that need media tools.
internal static class MediaTools {
    internal const string Url="https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip";
    const string Digest="b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd";
    static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools");
    static readonly string Record=Path.Combine(Home,"ffmpeg-path.txt");
    static string Read(string path){
        try{return File.ReadAllText(path).Trim();}catch{return null;}
    }
    internal static bool Valid(string path,bool pair){
        try{
            return !String.IsNullOrEmpty(path) && path.Length>3 && path[1]==':' &&
                (path[2]=='/' || path[2]=='\\') && File.Exists(path) &&
                String.Equals(Path.GetFileName(path),"ffmpeg.exe",StringComparison.OrdinalIgnoreCase) &&
                (!pair || File.Exists(Path.Combine(Path.GetDirectoryName(path),"ffprobe.exe")));
        }catch{return false;}
    }
    internal static string Find(bool pair){
        string pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        foreach(var f in new[]{Environment.GetEnvironmentVariable("MAD_FFMPEG"),Read(Record),
            Read(Path.Combine(Home,"QuickRoto","ffmpeg.exe.txt")),Path.Combine(Home,"ffmpeg-9.1","ffmpeg.exe"),
            Path.Combine(pf,"FFmpeg","ffmpeg.exe"),Path.Combine(pf,"FFmpeg","bin","ffmpeg.exe")})
            if(Valid(f,pair))return f;
        foreach(var dir in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
            string f=dir.Trim().Trim('"')+"\\ffmpeg.exe";
            if(Valid(f,pair))return f;
        }
        foreach(var root in new[]{Environment.GetEnvironmentVariable("MAD_MSST_ROOT"),Read(Path.Combine(Home,"msst-root.txt"))}){
            if(String.IsNullOrEmpty(root))continue;
            foreach(var sub in new[]{"ffmpeg\\bin","ffmpeg","bin","workenv",""}){
                string f=root+"\\"+sub+"\\ffmpeg.exe";
                if(Valid(f,pair))return f;
            }
        }
        return null;
    }
    static void Save(string path){
        Directory.CreateDirectory(Home);
        string tmp=Record+"."+Guid.NewGuid().ToString("N");
        File.WriteAllText(tmp,path);
        try{if(File.Exists(Record))File.Replace(tmp,Record,null);else File.Move(tmp,Record);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static string Extract(string zip,string home){
        using(var s=File.OpenRead(zip))
        using(var sha=SHA256.Create()){
            if(BitConverter.ToString(sha.ComputeHash(s)).Replace("-","").ToLowerInvariant()!=Digest)
                throw new IOException("下载不完整或 SHA-256 不匹配，未安装。");
            s.Position=0;
            string stage=Directory.CreateDirectory(Path.Combine(home,"stage-"+Guid.NewGuid().ToString("N"))).FullName;
            string dest=Path.Combine(home,"ffmpeg-9.1");
            try{
                using(var z=new ZipArchive(s,ZipArchiveMode.Read)){
                    foreach(string name in new[]{"ffmpeg.exe","ffprobe.exe"}){
                        var item=z.GetEntry("ffmpeg-9.1-essentials_build/bin/"+name);
                        if(item==null)throw new IOException("压缩包缺少 "+name);
                        using(var input=item.Open())using(var output=File.Create(Path.Combine(stage,name)))input.CopyTo(output);
                    }
                }
                if(Directory.Exists(dest))dest+="-"+Guid.NewGuid().ToString("N");
                Directory.Move(stage,dest);
                return Path.Combine(dest,"ffmpeg.exe");
            }finally{
                foreach(string name in new[]{"ffmpeg.exe","ffprobe.exe"}){
                    string file=Path.Combine(stage,name);if(File.Exists(file))File.Delete(file);
                }
                if(Directory.Exists(stage))Directory.Delete(stage);
            }
        }
    }
    static void Download(){
        using(var gate=new Mutex(false,@"Local\MADTools.FFmpeg.9.1")){
            try{if(!gate.WaitOne(0)){MessageBox.Show("已有下载任务，请等待完成。");return;}}catch(AbandonedMutexException){}
            Directory.CreateDirectory(Home);
            string zip=Path.Combine(Home,Guid.NewGuid().ToString("N")+".zip");
            using(var ui=new Form{Text="MAD Tools · FFmpeg",Width=480,Height=165,StartPosition=FormStartPosition.CenterScreen,MaximizeBox=false})
            using(var web=new WebClient()){
                var text=new Label{Left=18,Top=16,Width=430,Height=28,Text="正在连接 GitHub…"};
                var bar=new ProgressBar{Top=50,Left=18,Width=420};
                var cancel=new Button{Top=81,Left=340,Width=98,Text="取消"};
                ui.Controls.AddRange(new Control[]{text,bar,cancel});
                bool busy=true,canCancel=true,stopped=false;
                cancel.Click+=delegate{ui.Close();};
                ui.FormClosing+=delegate(object sender,FormClosingEventArgs e){
                    if(busy){e.Cancel=true;if(canCancel){stopped=true;web.CancelAsync();}}
                };
                web.DownloadProgressChanged+=delegate(object sender,DownloadProgressChangedEventArgs e){
                    bar.Value=Math.Min(100,Math.Max(0,e.ProgressPercentage));
                    text.Text="正在下载 FFmpeg 9.1   "+(e.BytesReceived/1048576)+" / 114 MiB";
                };
                ui.Shown+=async delegate{
                    try{
                        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                        web.Headers[HttpRequestHeader.UserAgent]="MAD-Tools";
                        await web.DownloadFileTaskAsync(new Uri(Url),zip);
                        if(stopped)return;
                        canCancel=false;cancel.Enabled=false;text.Text="正在核对 SHA-256 并解压…";
                        string f=await Task.Run(()=>Extract(zip,Home));
                        Save(f);
                        MessageBox.Show(ui,"FFmpeg 和 FFprobe 已就绪。请重新执行刚才的操作。","MAD Tools");
                    }catch(Exception ex){
                        if(!stopped)MessageBox.Show(ui,"下载或安装失败。可以重新调用功能并选择本地 ffmpeg.exe。\n"+ex.Message,"MAD Tools");
                    }finally{
                        try{File.Delete(zip);}catch{}
                        busy=false;ui.Close();
                    }
                };
                Application.Run(ui);
            }
        }
    }
    [STAThread] static int Main(string[] args){
        try{
            Application.EnableVisualStyles();
            string mode=args.Length==1?args[0]:"";
            if(mode=="--download"){Download();return 0;}
            bool pair=mode=="--pair";
            string path=Find(pair);
            if(path==null){
                DialogResult answer;
                using(var ui=new Form{Text="MAD Tools · 缺少 FFmpeg",ClientSize=new System.Drawing.Size(480,156),
                    StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,
                    MinimizeBox=false,MaximizeBox=false,AutoScaleMode=AutoScaleMode.Font}){
                    var label=new Label{Left=18,Top=17,Width=450,Height=75,Text=
                        (pair?"MSST 需要同一目录中的 ffmpeg.exe 和 ffprobe.exe。":"本次操作需要 ffmpeg.exe。")+
                        "\n\n可从 GitHub 下载 Gyan FFmpeg 9.1（约 114 MiB）。\n下载完成后，请重新执行刚才的操作。"};
                    var manual=new Button{Left=18,Top=105,Width=149,Height=32,Text="选择本地文件…",DialogResult=DialogResult.Yes};
                    var download=new Button{Left=178,Top=105,Width=150,Height=32,Text="下载 FFmpeg",DialogResult=DialogResult.No};
                    var cancel=new Button{Left=343,Top=105,Width=115,Height=32,Text="暂不配置",DialogResult=DialogResult.Cancel};
                    ui.Controls.AddRange(new Control[]{label,manual,download,cancel});
                    ui.CancelButton=cancel;
                    ui.Shown+=delegate{ui.Activate();};
                    answer=ui.ShowDialog();
                }
                if(answer==DialogResult.No){
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--download"){UseShellExecute=false});
                    return 2;
                }
                if(answer!=DialogResult.Yes)return 1;
                using(var dlg=new OpenFileDialog{Filter="FFmpeg|ffmpeg.exe",Title="选择 ffmpeg.exe"}){
                    if(dlg.ShowDialog()!=DialogResult.OK)return 1;
                    path=dlg.FileName;
                    if(!Valid(path,pair))throw new IOException(pair?"请确认 ffmpeg.exe 和 ffprobe.exe 在同一文件夹。":"请选择 ffmpeg.exe。");
                }
            }
            if(Read(Record)!=path)Save(path);
            return 0;
        }catch(Exception ex){MessageBox.Show(ex.Message,"MAD Tools · FFmpeg");return 1;}
    }
}
