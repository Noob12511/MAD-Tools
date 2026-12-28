using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace OtmTimeline {
 internal sealed class DeskHost:IDisposable {
    public readonly string Folder;
    readonly string proxy, config;
    readonly Func<DeskPlan,string,string> apply;
    readonly HttpListener web=new HttpListener();
    readonly object gate=new object();
    volatile bool closed;
    public string Url {get;private set;}
    public readonly int Frames;
    Dictionary<string,byte[]> files;
    public string Meta;
    int next;
    string draft;
    public DeskHost(string dir,int frames,Func<DeskPlan,string,string> handler) {
        Folder=dir;Frames=frames;apply=handler;Directory.CreateDirectory(dir);
        proxy=Path.Combine(dir,"Sample.mp4");config=Path.Combine(dir,"Motion.effects.json");
    }
    public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=32*1024*1024,RecursionLimit=90};}
    static string N(double v){return v.ToString("0.#########",CultureInfo.InvariantCulture);}
    public void ConvertClip(string exe,string file,double offset,double length,double speed,int fps,bool image,bool loop) {
        string staged=Path.Combine(Folder,".sample-"+Guid.NewGuid().ToString("N")+".mp4");
        try{
        if(!File.Exists(file)||file.Contains("\""))throw new IOException("请选择有本地源文件的视频或图片事件。");
        int total=length==0?600*fps:Math.Max(1,(int)Math.Ceiling(length*fps-1e-6));
        string args="-nostdin -v error -y "+(image?"-loop 1 ":((loop?"-stream_loop -1 ":"")+"-ss "+N(Math.Max(0,offset))+" "))+
            "-i \""+file+"\" -an -map 0:v:0 -vf \"setpts=(PTS-STARTPTS)/"+N(speed)+",fps="+fps+",scale=trunc(iw/2)*2:trunc(ih/2)*2,setsar=1"+(length>0?",tpad=stop_mode=clone:stop_duration="+N(length+1):"")+"\" -frames:v "+total+
            " -pix_fmt yuv420p -c:v libx264 -g 6 -crf 14 -preset veryfast -movflags +faststart \""+staged+"\"";
        using(var p=Process.Start(new ProcessStartInfo(exe,args){CreateNoWindow=true,UseShellExecute=false,RedirectStandardError=true})){
            var err=p.StandardError.ReadToEndAsync();
            if(!p.WaitForExit(180000)){p.Kill();throw new IOException("读取选段超时，请缩短采样。");}
            if(p.ExitCode!=0||!File.Exists(staged)||new FileInfo(staged).Length<100)throw new IOException("无法读取选段。"+err.Result);
        }
        if(new FileInfo(staged).Length>512L*1024*1024)throw new IOException("预览文件超过 512 MB，请缩短取样。");
        lock(gate){
            if(closed)return;
            if(File.Exists(proxy))File.Replace(staged,proxy,null);else File.Move(staged,proxy);
        }
        }finally{
            try{File.Delete(staged);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    public void Start(){
        files=DeskPackage.Load();
        var port=new TcpListener(IPAddress.Loopback,0);port.Start();
        int n=((IPEndPoint)port.LocalEndpoint).Port;port.Stop();
        Url="http://127.0.0.1:"+n+"/"+Guid.NewGuid().ToString("N")+"/";
        web.Prefixes.Add(Url);web.Start();
        var t=new Thread(Serve){IsBackground=true};t.Start();
    }
    void Serve(){
        while(!closed){
            try{var c=web.GetContext();ThreadPool.QueueUserWorkItem(_=>ServeOne(c));}
            catch{if(!web.IsListening)return;}
        }
    }
    static byte[] Body(HttpListenerRequest r,int limit){
        if(r.ContentLength64<1||r.ContentLength64>limit)throw new IOException("数据量异常，请分段生成。");
        using(var br=new BinaryReader(r.InputStream)){byte[] buf=br.ReadBytes((int)r.ContentLength64);if(buf.Length!=r.ContentLength64)throw new IOException("数据不完整。");return buf;}
    }
    static void Send(HttpListenerResponse r,byte[] data,string mime){
        r.ContentType=mime;r.ContentLength64=data.Length;r.OutputStream.Write(data,0,data.Length);
    }
    static void Text(HttpListenerResponse r,string s){Send(r,Encoding.UTF8.GetBytes(s),"text/plain; charset=utf-8");}
    static string Mime(string f){
        if(f.EndsWith(".js")||f.EndsWith(".cjs"))return "application/javascript; charset=utf-8";
        if(f.EndsWith(".css"))return "text/css; charset=utf-8";
        if(f.EndsWith(".png"))return "image/png";
        if(f.EndsWith(".html"))return "text/html; charset=utf-8";
        return "text/plain; charset=utf-8";
    }
    void ServeOne(HttpListenerContext c){
        var r=c.Response;var q=c.Request;
        try{
            string origin=new Uri(Url).GetLeftPart(UriPartial.Authority);
            if(closed||!IPAddress.IsLoopback(q.RemoteEndPoint.Address)||q.Headers["Host"]!=new Uri(Url).Authority||!q.Url.AbsoluteUri.StartsWith(Url,StringComparison.Ordinal)){r.StatusCode=403;return;}
            string path=q.Url.AbsoluteUri.Substring(Url.Length);
            r.Headers["Cache-Control"]="no-store";r.Headers["Referrer-Policy"]="no-referrer";r.Headers["X-Frame-Options"]="DENY";
            r.Headers["Content-Security-Policy"]="default-src 'self' blob: data:; script-src 'self' 'unsafe-inline' blob:; style-src 'self' 'unsafe-inline'; connect-src 'self' blob: data:; frame-ancestors 'none'; base-uri 'none'";
            if(q.HttpMethod=="GET"){
                if(path=="meta"){Text(r,Meta);return;}
                if(path=="config"){Text(r,File.Exists(config)?File.ReadAllText(config):"null");return;}
                if(path=="Sample.mp4"){using(var f=File.OpenRead(proxy)){r.ContentType="video/mp4";r.ContentLength64=f.Length;f.CopyTo(r.OutputStream);}return;}
                if(path=="")path="index.html";
                byte[] data;
                if(!files.TryGetValue(path,out data)){r.StatusCode=404;return;}
                Send(r,data,Mime(path));
                return;
            }
            if(q.HttpMethod!="POST"||q.Headers["Origin"]!=origin||q.Headers["X-Desk"]!="vegas"){r.StatusCode=403;return;}
            lock(gate){
                if(closed)throw new IOException("本次连接已关闭。");
                if(path=="save"){
                    var bytes=Body(q,6*1024*1024);var json=Json().Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(bytes));
                    if(json==null||!json.ContainsKey("format")||!object.Equals(json["format"],"ytpmv-material-effects"))throw new IOException("配置格式不正确。");
                    string tmp=config+".new";File.WriteAllBytes(tmp,bytes);
                    if(File.Exists(config))File.Replace(tmp,config,null);else File.Move(tmp,config);
                    Text(r,"已保存配置。");return;
                }
                if(path=="begin"){
                    if(draft!=null)CleanDraft();
                    draft=Directory.CreateDirectory(Path.Combine(Folder,"Alpha-"+Guid.NewGuid().ToString("N"))).FullName;next=0;Text(r,"OK");return;
                }
                if(path=="cancel"){CleanDraft();Text(r,"OK");return;}
                if(path=="frame/"+next && next<Frames && draft!=null){
                    var bytes=Body(q,48*1024*1024);
                    if(bytes.Length<32||bytes[0]!=137||bytes[1]!=80||bytes[2]!=78||bytes[3]!=71)throw new IOException("透明帧不完整。");
                    File.WriteAllBytes(Path.Combine(draft,"Eiki_"+next.ToString("D7")+".png"),bytes);
                    next++;Text(r,"OK");return;
                }
                if(path=="apply"){
                    var plan=Json().Deserialize<DeskPlan>(Encoding.UTF8.GetString(Body(q,32*1024*1024)));
                    plan.Validate(Frames);
                    if(plan.png&&(draft==null||next!=Frames))throw new IOException("透明帧缺失，已取消生成。");
                    string dir=plan.png?draft:null;
                    if(plan.png)draft=null;
                    string msg=apply(plan,dir);
                    Text(r,msg);return;
                }
                r.StatusCode=404;Text(r,"无效的回传请求。");
            }
        }catch(Exception ex){try{r.StatusCode=400;Text(r,ex.GetBaseException().Message);}catch{}}
        finally{try{r.Close();}catch{}}
    }
    void CleanDraft(){
        if(draft==null)return;
        try{foreach(string f in Directory.GetFiles(draft,"Eiki_*.png"))File.Delete(f);Directory.Delete(draft);}catch{}
        draft=null;
    }
    public void Dispose(){closed=true;try{web.Close();}catch{}ThreadPool.QueueUserWorkItem(_=>{lock(gate)CleanDraft();});}
 }
 internal sealed class DeskPlan {
    public bool png {get;set;}
    public int[] cuts {get;set;}
    public double[][] keys {get;set;}
    public double last {get;set;}
    public int[] dir {get;set;}
    public double fw {get;set;}
    public double fh {get;set;}
    public double pre {get;set;}
    public DeskMask mask {get;set;}
    public string[] pixels {get;set;}
    public double speed {get;set;}
    public double start {get;set;}
    public double span {get;set;}
    public void Validate(int n){
        if(cuts==null||cuts.Length<2||cuts.Length>50002||cuts[0]!=0||cuts.Last()!=n||cuts.Skip(1).Where((v,i)=>v<=cuts[i]).Any())throw new IOException("切点范围无效。");
        if(png)return;
        if(keys==null||keys.Length!=n||!(speed>0&&speed<=100&&start>=0&&start<86400&&span>0&&span<=86400))throw new IOException("选段参数无效。");
        if(dir==null||dir.Length!=cuts.Length-1||dir.Any(d=>d< -1||d>1)||!(last>=start&&last<86400&&fw>=0&&fw<10000&&fh>=0&&fh<10000&&Math.Abs(pre)<1e8))throw new IOException("四季选段或画框无效。");
        if(pixels==null||pixels.Length>32||pixels.Any(t=>t!="flash"&&t!="blur"))throw new IOException("四季像素效果无效。");
        int size=13+pixels.Sum(t=>t=="flash"?5:2);
        foreach(var a in keys)if(a==null||a.Length!=size||a.Any(x=>!(Math.Abs(x)<1e8)))throw new IOException("动效采样无效。");
        if(mask!=null)mask.Validate();
    }
 }
 internal sealed class DeskMask {
    public int type {get;set;}
    public double[] vertices {get;set;}
    public double stroke {get;set;}
    public double[] rgb {get;set;}
    public int align {get;set;}
    public bool follow {get;set;}
    public void Validate(){
        if((type!=0&&type!=1&&type!=3)||vertices==null||vertices.Length%6!=0||vertices.Length>24000||(type==3&&vertices.Length<18)||vertices.Any(x=>!(Math.Abs(x)<10000))||
           !(stroke>=0&&stroke<100)||rgb==null||rgb.Length!=3||rgb.Any(x=>!(x>=0&&x<=1))||align<1||align>3)throw new IOException("画框参数无效。");
    }
 }
}
