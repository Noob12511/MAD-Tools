using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Globalization;
namespace MotionPath {
    // At most one outstanding decode. The editor clock never waits for a frame.
    sealed class Preview : IDisposable {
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
        string path;
        readonly string exe;
        readonly double offset,rate,loop,fps;
        int target=-1,shown=-1;
        bool busy,still;
        volatile bool closed;
        readonly Action update;
        public Bitmap Image;
        public bool Fallback;
        public Preview(string file,double start,double speed,double cycle,double frameRate,Action changed){
            path=file;offset=start;rate=speed;loop=cycle;fps=frameRate;update=changed;
            exe=File.Exists(file)?GetFFmpeg():null;
            Fallback=exe==null;
            if(!Fallback)still=System.Text.RegularExpressions.Regex.IsMatch(file,@"(?i)\.(png|jpg|jpeg|tiff?|bmp|webp|tga)$");
        }
        public async void Seek(int f){
            target=still?0:f;
            if(busy||closed||Fallback||shown==target)return;
            busy=true;
            while(!closed&&shown!=target){
                int at=target;
                double time=still?0:Math.Max(0,(offset+at/fps)*rate);
                if(loop>0&&!still)time%=loop;
                Bitmap b=null;
                try{b=await Task.Run(()=>Decode(time));}catch{}
                if(closed){if(b!=null)b.Dispose();return;}
                if(b!=null){
                    if(Image!=null)Image.Dispose();
                    Image=b;
                }else if(Image==null){Fallback=true;update();break;}
                shown=at;update();
            }
            busy=false;
        }
        Bitmap Decode(double time){

            var si=new ProcessStartInfo(exe,
                "-nostdin -loglevel error -threads 2 -ss "+time.ToString("0.########",CultureInfo.InvariantCulture)+
                " -i \""+path+"\" -an -frames:v 1 -vf \"scale=800:540:force_original_aspect_ratio=decrease\" -threads 1 -c:v png -f image2pipe pipe:1"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true
            };
            using(var proc=Process.Start(si))using(var s=new MemoryStream()){
                var read=proc.StandardOutput.BaseStream.CopyToAsync(s);
                if(!proc.WaitForExit(5000)){proc.Kill();return null;}
                read.Wait();
                if(s.Length==0)return null;
                s.Position=0;using(var pic=new Bitmap(s))return new Bitmap(pic);
            }
        }
        public void Dispose(){closed=true;if(Image!=null)Image.Dispose();}
    }
}
