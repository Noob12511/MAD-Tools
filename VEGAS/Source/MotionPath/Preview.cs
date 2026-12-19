using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Globalization;
namespace MotionPath {
    // At most one outstanding decode. The editor clock never waits for a frame.
    sealed class Preview : IDisposable {
        static string GetFFmpeg(){
            var pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var saved=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools","QuickRoto","ffmpeg.exe.txt");
            string choice=null;
            try{if(File.Exists(saved))choice=File.ReadAllText(saved).Trim();}catch{}
            foreach(var file in new[]{Environment.GetEnvironmentVariable("MAD_FFMPEG"),choice,Path.Combine(pf,"FFmpeg","ffmpeg.exe"),Path.Combine(pf,"FFmpeg","bin","ffmpeg.exe")})
                if(File.Exists(file))return file;
            foreach(string part in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
                string partDir=part.Trim().Trim('"');
                if(partDir.Length<3 || partDir[1]!=':')continue;
                try { string file=Path.Combine(partDir,"ffmpeg.exe"); if(File.Exists(file))return file; }catch(ArgumentException){}
            }
            return null;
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
            Fallback=!File.Exists(file);exe=GetFFmpeg();
            if(!Fallback && exe==null){
                Fallback=true;
                System.Windows.Forms.MessageBox.Show("没有找到 ffmpeg.exe，改用占位画面。可将可执行文件完整路径写入 MAD_FFMPEG 后重启 VEGAS，轨迹编辑仍可用。","Motion Path");
            }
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
