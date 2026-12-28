using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using ScriptPortal.Vegas;

namespace QuickRoto {
    public class EntryPoint {
        public void FromVegas(Vegas vegas) {
            try {
                VideoEvent selected = null;
                foreach (Track track in vegas.Project.Tracks) {
                    if (!track.IsVideo()) continue;
                    foreach (TrackEvent ev in track.Events) {
                        if (!ev.Selected) continue;
                        if (selected != null) throw new Exception("一次请选择一个视频事件。");
                        selected = ev as VideoEvent;
                    }
                }
                if (selected == null || selected.ActiveTake == null)
                    throw new Exception("请选中时间轴上的一个视频事件，可同时选中关联音频。");
                if (selected.Locked) throw new Exception("请先解锁该事件。");
                if (vegas.Transport.IsPlaying) vegas.Transport.Stop();
                var job = new RotoJob(vegas.Project, selected, vegas.Transport.CursorPosition);
                using (var dialog = new WaitingRoom(job)) {
                    if (dialog.ShowDialog(vegas.MainWindow) != DialogResult.OK) return;
                }
                job.Apply();
                vegas.UpdateUI();
            } catch (OperationCanceledException) { return; } catch (Exception ex) {
                MessageBox.Show(vegas.MainWindow, ex.Message, "Quick Roto", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    internal sealed class RotoJob {
        internal static class Resources {
            static readonly string saves=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools","QuickRoto");
            static string Saved(string key){
                try{return File.ReadAllText(Path.Combine(saves,key+".txt")).Trim();}catch{return "";}
            }
            static bool Valid(string file,string name){
                if(String.IsNullOrEmpty(file) || !File.Exists(file) || !String.Equals(Path.GetFileName(file),name,StringComparison.OrdinalIgnoreCase))return false;
                return name!="AfterFX.exe" || File.Exists(Path.ChangeExtension(file,".com"));
            }
            internal static string Choose(string name,string[] options,bool prompt){
                foreach(string f in options)if(Valid(f,name))return f;
                if(!prompt)return "";
                string missing=name=="AfterFX.exe"?"未找到同目录下的 AfterFX.exe 和 AfterFX.com。":("未找到 "+name+"。");
                if(MessageBox.Show(missing+"\n要手动定位 "+name+" 吗？","Quick Roto · 缺少组件",
                    MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)throw new OperationCanceledException();
                using(var dlg=new OpenFileDialog()){
                    dlg.Filter=name+"|"+name;dlg.Title="Quick Roto · 定位 "+name;
                    if(dlg.ShowDialog()!=DialogResult.OK)throw new OperationCanceledException();
                    if(!Valid(dlg.FileName,name))throw new Exception(missing);
                    Directory.CreateDirectory(saves);File.WriteAllText(Path.Combine(saves,name+".txt"),dlg.FileName);
                    return dlg.FileName;
                }
            }
            internal static string AfterFX(bool prompt){
                var c=new System.Collections.Generic.List<string>();
                foreach(var proc in Process.GetProcessesByName("AfterFX")){
                    using(proc){try{if(proc.MainWindowHandle!=IntPtr.Zero)c.Add(proc.MainModule.FileName);}catch{}}
                }
                c.Add(Saved("AfterFX.exe")); c.Add(Environment.GetEnvironmentVariable("MAD_AFTERFX"));
                try{c.Add(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\AfterFX.exe","",null) as string);}catch{}
                var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Adobe");
                if(Directory.Exists(dir)){
                    var dirs=Directory.GetDirectories(dir,"Adobe After Effects *");Array.Sort(dirs);
                    for(int i=dirs.Length-1;i>=0;i--)c.Add(Path.Combine(dirs[i],"Support Files","AfterFX.exe"));
                }
                return Choose("AfterFX.exe",c.ToArray(),prompt);
            }
            internal static string GetFFmpeg(){
                string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools");
                string record=Path.Combine(dir,"ffmpeg-path.txt");
                string tool=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"OtmHelper","Tools","MAD-Media.exe");
                try{
                    string choice=Environment.GetEnvironmentVariable("MAD_FFMPEG");
                    if(File.Exists(choice) && String.Equals(Path.GetFileName(choice),"ffmpeg.exe",StringComparison.OrdinalIgnoreCase))return choice;
                    if(File.Exists(record)){
                        string path=File.ReadAllText(record).Trim();
                        if(File.Exists(path) && String.Equals(Path.GetFileName(path),"ffmpeg.exe",StringComparison.OrdinalIgnoreCase))return path;
                    }
                    if(!File.Exists(tool))throw new FileNotFoundException("请重新安装 VEGAS 组件，缺少 "+tool);
                    using(var p=Process.Start(new ProcessStartInfo(tool,"--single"){UseShellExecute=false})){
                        p.WaitForExit();
                        if(p.ExitCode!=0)return null;
                    }
                    string found=File.ReadAllText(record).Trim();
                    return File.Exists(found) && String.Equals(Path.GetFileName(found),"ffmpeg.exe",StringComparison.OrdinalIgnoreCase)?found:null;
                }catch(Exception ex){System.Windows.Forms.MessageBox.Show(ex.Message,"MAD Tools · FFmpeg");return null;}
            }
            internal static string Brush(bool prompt){
                return Choose("Brush.jsx",new string[]{Path.Combine(Docs,"OtmHelper","QuickRoto","Brush.jsx"),Path.Combine(Docs,"Vegas Script Menu","Brush.jsx"),Saved("Brush.jsx")},prompt);
            }
        }
        static readonly string Docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        public static string Adobe;
        readonly string FFmpeg,Template;
        readonly Project project;
        readonly VideoEvent target;
        readonly Take take;
        readonly double rate, offset, first, last, cursor;
        readonly bool full;
        readonly string root, id;
        readonly long length;
        int attempt;
        string dir;
        public string FileAt(string name) { return Path.Combine(dir,name); }
        public bool Has(string name) { return File.Exists(FileAt(name + ".txt")); }
        static string Number(double x) { return x.ToString("R",CultureInfo.InvariantCulture); }
        static string Quoted(string text) {
            return "\"" + text.Replace('\\','/').Replace("\"","\\\"").Replace("\r","\\r").Replace("\n","\\n")
                .Replace("\u2028","\\u2028").Replace("\u2029","\\u2029") + "\"";
        }
        public RotoJob(Project p, VideoEvent source, Timecode position) {
            project = p; target = source; take = source.ActiveTake;
            Template=Resources.Brush(true);
            Adobe=Path.ChangeExtension(Resources.AfterFX(true),null);
            FFmpeg=Resources.GetFFmpeg();
            if(FFmpeg==null)throw new OperationCanceledException();
            if (take.Media.IsGenerated() || take.Media.IsSubclip() || take.Media.IsImageSequence() ||
                !File.Exists(take.MediaPath) || String.Equals(Path.GetExtension(take.MediaPath),".veg",StringComparison.OrdinalIgnoreCase))
                throw new Exception("请使用单个实体视频或图片文件。嵌套工程、子剪辑和序列请先渲染成视频。");
            rate = source.PlaybackRate;
            length = source.Length.Nanos;
            offset = take.Offset.ToMilliseconds() * rate / 1000;
            double duration = source.Length.ToMilliseconds()/1000;
            double local = (position - source.Start).ToMilliseconds()/1000;
            if (local < 0 || local >= duration) local = 0;
            first = offset;
            last = offset + duration * rate;
            cursor = offset + local * rate;
            var env = source.Envelopes.FindByType(EnvelopeType.Velocity);
            if (env != null) {
                // The original envelope stays on the event. Preserve the entire
                // source for non-linear / reverse playback and loop crossings.
                full = env.Points.Count > 1 || env.Points[0].Y <= 0;
                if (!full) last = first + duration * rate * env.Points[0].Y;
                cursor = first;
                if (local > 0) {
                    int steps = Math.Min(5000, Math.Max(1,(int)Math.Ceiling(local * p.Video.FrameRate)));
                    for (int i=0; i<steps; ++i) {
                        double t = local * (i+0.5)/steps;
                        cursor += env.ValueAt(ProjectTimecode.FromMilliseconds(p,t*1000))*local*rate/steps;
                    }
                }
            }
            if (offset < 0 || duration <= 0 || rate <= 0) throw new Exception("事件时间范围无效。");
            id = DateTime.Now.ToString("yyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0,6);
            string parent = p.IsUntitled || String.IsNullOrEmpty(p.FilePath)
                ? Path.Combine(Docs,"OtmHelper") : Path.GetDirectoryName(p.FilePath);
            root = Path.Combine(parent,"QuickRoto",id);
        }
        public string Prepare() {
            dir = Path.Combine(root,(++attempt).ToString("00"));
            Directory.CreateDirectory(dir);
            string settings = "var job = {id:" + Quoted(id) + ",dir:" + Quoted(dir) + ",path:" + Quoted(take.MediaPath)
                + ",begin:" + Number(first) + ",end:" + Number(last) + ",cursor:" + Number(cursor)
                + ",fps:" + Number(project.Video.FrameRate) + ",full:" + (full?"true":"false")
                + ",loop:" + (target.Loop?"true":"false") + ",reopen:" + (attempt>1?"true":"false") + "};\r\n";
            string script = FileAt("QuickRoto.jsx");
            File.WriteAllText(script,settings + File.ReadAllText(Template),new UTF8Encoding(true));
            return script;
        }
        public void Stop() {
            if (dir != null && Directory.Exists(dir)) File.WriteAllText(FileAt("stop.txt"),"cancel");
        }
        public string CheckAlpha() {
            // Scan every frame, keeping only a small coverage map in RAM.
            var info = new ProcessStartInfo(FFmpeg,
                "-v error -nostdin -i \"" + FileAt("Roto.avi") + "\" -an -vf alphaextract,scale=64:36:flags=area -pix_fmt gray -f rawvideo -");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            bool clear=false, solid=false;
            long bytes=0;
            using (var proc=Process.Start(info)) {
                var stream=proc.StandardOutput.BaseStream;
                byte[] buffer=new byte[32768];
                int count;
                while ((count=stream.Read(buffer,0,buffer.Length))>0) {
                    bytes+=count;
                    if (solid && clear) continue;
                    for(int i=0;i<count;i++){
                        clear |= buffer[i]<255;
                        solid |= buffer[i]>0;
                    }
                }
                proc.WaitForExit();
                if (proc.ExitCode!=0 || bytes==0) throw new Exception("无法解码透明视频。请检查 AE 输出模板。");
            }
            var lines = File.ReadAllLines(FileAt("done.txt"));
            var frames = Math.Round(Parse(lines[2])*Parse(lines[3]));
            if (Math.Abs(bytes / 2304.0 - frames)>0.5) throw new Exception("AE 渲染帧数不完整。");
            if (!solid) return "画面全透明，请加粗前景笔触并检查传播范围。";
            if (!clear) return "背景仍完全不透明，请检查笔刷选区。";
            return null;
        }
        static double Parse(string value) { return double.Parse(value,CultureInfo.InvariantCulture); }
        public void Apply() {
            if (!target.IsValid() || !take.IsValid() || !take.IsActive ||
                target.Length.Nanos != length || target.PlaybackRate != rate)
                throw new Exception("源事件已变化。已保留输出文件\n" + FileAt("Roto.avi"));
            var lines = File.ReadAllLines(FileAt("done.txt"));
            double shift = Math.Max(0,(offset-Parse(lines[0]))/rate);
            var media = Media.CreateInstance(project,FileAt("Roto.avi"));
            var video = media.GetVideoStreamByIndex(0);
            if (video==null) throw new Exception("VEGAS 无法识别 AE 输出的视频。");
            video.AlphaChannel = lines[1].StartsWith("Straight") ? VideoAlphaType.Straight : VideoAlphaType.Premultiplied;
            var result = target.AddTake(video,true,"Roto · " + take.Name);
            try {
                result.Offset = ProjectTimecode.FromMilliseconds(project,shift*1000);
                if (!result.IsActive || target.Length.Nanos!=length || target.PlaybackRate!=rate)
                    throw new Exception("回传校验失败。");
            } catch {
                target.ActiveTake = take;
                target.Takes.Remove(result);
                throw;
            }
        }
    }

    internal sealed class WaitingRoom : Form {
        readonly RotoJob job;
        readonly Label status = new Label();
        readonly Timer timer = new Timer { Interval=400 };
        string script;
        bool sent;
        DateTime launched;
        System.Threading.Tasks.Task<string> check;
        public WaitingRoom(RotoJob current) {
            job=current;
            Text="Quick Roto  /  VEGAS";
            Font=new Font("Microsoft YaHei UI",9);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(390,146);
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MinimizeBox=MaximizeBox=false;
            BackColor=Color.FromArgb(37,39,43);
            ForeColor=Color.WhiteSmoke;
            status.SetBounds(18,15,354,75);
            status.Text="正在连接 After Effects…";
            Controls.Add(status);
            var cancel=new Button {Text="取消回传", DialogResult=DialogResult.Cancel, FlatStyle=FlatStyle.Flat};
            cancel.SetBounds(260,95,112,34);
            Controls.Add(cancel);
            CancelButton=cancel;
            Shown+=delegate { Guard(Start); };
            timer.Tick+=delegate { Guard(Poll); };
            FormClosed+=delegate {
                timer.Dispose();
                if (DialogResult!=DialogResult.OK) {
                    try { job.Stop(); } catch (IOException) {}
                }
            };
        }
        void Guard(Action fn) {
            try { fn(); }
            catch(Exception ex) {
                timer.Stop();
                MessageBox.Show(this,ex.GetBaseException().Message,"Quick Roto");
                DialogResult=DialogResult.Cancel;
            }
        }
        void Start() {
            script=job.Prepare();
            sent=false;
            check=null;
            launched=DateTime.UtcNow;
            if (Process.GetProcessesByName("AfterFX").Length==0) Process.Start(RotoJob.Adobe+".exe").Dispose();
            timer.Start();
        }
        void Poll() {
            if (!sent) {
                foreach (var ae in Process.GetProcessesByName("AfterFX")) {
                    bool ready;
                    using (ae) { ready=ae.MainWindowHandle!=IntPtr.Zero && ae.MainWindowTitle.Contains("After Effects"); }
                    if (!ready) continue;
                    var psi=new ProcessStartInfo(RotoJob.Adobe+".com","-r \""+script+"\"");
                    psi.UseShellExecute=false;
                    psi.CreateNoWindow=true;
                    Process.Start(psi).Dispose();
                    sent=true;
                    break;
                }
            }
            if(job.Has("error"))throw new Exception(File.ReadAllText(job.FileAt("error.txt")));
            if(job.Has("cancel")) { DialogResult=DialogResult.Cancel; return; }
            if(job.Has("done")) {
                if (check==null) {
                    status.Text="正在检查透明通道与帧数…";
                    check=System.Threading.Tasks.Task.Factory.StartNew<string>(job.CheckAlpha);
                } else if (check.IsCompleted) {
                    timer.Stop();
                    string warning=check.Result;
                    if(warning==null) { DialogResult=DialogResult.OK; return; }
                    if(MessageBox.Show(this,warning+"\n返回当前合成继续修正？","Quick Roto",
                        MessageBoxButtons.RetryCancel,MessageBoxIcon.Warning)==DialogResult.Retry) Start();
                    else DialogResult=DialogResult.Cancel;
                }
            } else if(job.Has("rendering")) status.Text="AE 正在渲染透明视频，完成后将自动添加到所选事件。";
            else if(job.Has("ready")) status.Text="请切到 AE 的图层窗口涂抹主体。\n检查传播范围后，点击「渲染并送回 VEGAS」。\n回传后按 T 可切换 Take。";
            else if ((DateTime.UtcNow-launched).TotalSeconds>120)
                throw new Exception("等待 AE 超时。请先打开 AE 并处理启动对话框，再运行 Quick Roto。");
        }
    }
}
