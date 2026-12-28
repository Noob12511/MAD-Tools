using System;
using System.Text;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.CodeDom.Compiler;
using Microsoft.CSharp;

namespace MadSetup {
 internal class Install {
    internal readonly Dictionary<string,byte[]> payload=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,byte[]> plan=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    internal readonly List<string> report=new List<string>();
    internal Install(){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            foreach(var item in zip.Entries){
                var name=item.FullName;
                if(name.EndsWith("/"))continue;
                if(name.StartsWith("/") || name.Contains("\\") || name.Contains(":") || name.Split('/').Contains(".."))
                    throw new IOException("无效的资源名称");
                using(var s=item.Open())using(var buf=new MemoryStream()){
                    s.CopyTo(buf);payload.Add(name,buf.ToArray());
                }
            }
        }
    }
    internal string Read(string name){return Encoding.UTF8.GetString(payload[name]).TrimStart('\ufeff');}
    void Place(string root,string name,byte[] data){
        string path=Path.GetFullPath(Path.Combine(root,name.Replace('/','\\')));
        if(!path.StartsWith(Path.GetFullPath(root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase)) throw new IOException("无效的目标目录");
        plan.Add(path,data);
    }
    internal void Reaper(string root,bool actions){
        foreach(var pair in payload){
            string k=pair.Key;
            if(k.StartsWith("REAPER/Scripts/") || k.StartsWith("REAPER/UserPlugins/"))
                Place(root,k.Substring(7),pair.Value);
        }
        Place(root,"Scripts/MAD/ThirdParty.md",payload["ThirdParty.md"]);
        if(!actions){report.Add("请自行从动作列表加载入口脚本。");return;}
        string kb=Path.Combine(root,"reaper-kb.ini");
        byte[] raw=File.Exists(kb)?File.ReadAllBytes(kb):new byte[0];
        if(raw.Contains((byte)0))throw new IOException("键位配置编码无法识别，请取消动作注册后再试。");
        var lines=Encoding.UTF8.GetString(raw).Replace('\\','/').Split('\n').Select(x=>x.Trim().TrimEnd('"')).ToArray();
        var add=new List<string>();
        foreach(string line in Read("actions.txt").Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)){
            int idx=line.IndexOf("MAD/",StringComparison.OrdinalIgnoreCase);
            string relative=line.Substring(idx).TrimEnd('"');
            if(!payload.ContainsKey("REAPER/Scripts/"+relative))throw new IOException("缺少入口 "+relative);
            if(lines.Any(x=>x.StartsWith("SCR 4 0 ") && (x.EndsWith("\""+relative,StringComparison.OrdinalIgnoreCase)||x.EndsWith(" "+relative,StringComparison.OrdinalIgnoreCase)||x.EndsWith("/Scripts/"+relative,StringComparison.OrdinalIgnoreCase))))continue;
            if(lines.Any(x=>x.StartsWith("SCR ") && x.Contains(" "+line.Split(' ')[3]+" "))){
                report.Add("动作编号冲突，请手动加载 "+relative);continue;
            }
            add.Add(line);
        }
        if(add.Count>0){
            var text=(raw.Length>0 && raw.Last()!=10?"\r\n":"")+String.Join("\r\n",add)+"\r\n";
            Place(root,"reaper-kb.ini",raw.Concat(Encoding.UTF8.GetBytes(text)).ToArray());
        }
        report.Add("REAPER 新注册 "+add.Count+" 个动作，保留原键位。");
    }
    internal static string[] mods={"MultiEdit","QuickReplace","QuickNest","MotionPath","QuickRoto","OtmHelperTimeline"};
    internal static string[] dlls={"MadMultiEdit","QuickReplace","QuickNest","BezierMotionPath","QuickRotoCommand","OtmHelperTimeline"};
    internal byte[] Build(int i,string api,string docs){
        var opt=new CompilerParameters(new[]{"System.dll","System.Core.dll","System.Drawing.dll","System.Windows.Forms.dll",api});
        string folder="VEGAS/Source/"+mods[i]+"/";
        var files=payload.Keys.Where(x=>x.StartsWith(folder)&&x.EndsWith(".cs")&&!x.EndsWith("/Quick Roto.cs")).Select(x=>Read(x)).ToArray();
        string tmp=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"MAD-"+Guid.NewGuid().ToString("N"))).FullName;
        try {
            if(i==5){
                opt.ReferencedAssemblies.Add("System.Web.Extensions.dll");opt.ReferencedAssemblies.Add("System.IO.Compression.dll");
                foreach(var name in new[]{"NAudio.Core.dll","NAudio.Midi.dll"}){
                    string path=Path.Combine(tmp,name);
                    File.WriteAllBytes(path,payload["VEGAS/NAudio/"+name]);
                    opt.ReferencedAssemblies.Add(path);
                }
                string ns=Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(),"netstandard.dll");
                if(File.Exists(ns))opt.ReferencedAssemblies.Add(ns);
            }
            using(var provider=new CSharpCodeProvider()){
                if(i==4){
                    opt.OutputAssembly=Path.Combine(tmp,"script.dll");
                    Check(provider.CompileAssemblyFromSource(opt,Read(folder+"Quick Roto.cs")));
                }
                opt.OutputAssembly=Path.Combine(tmp,dlls[i]+".dll");
                Check(provider.CompileAssemblyFromSource(opt,files));
                return File.ReadAllBytes(opt.OutputAssembly);
            }
        }finally{
            foreach(var f in Directory.GetFiles(tmp))File.Delete(f);
            Directory.Delete(tmp);
        }
    }
    static void Check(CompilerResults result){
        var errors=result.Errors.Cast<CompilerError>().Where(e=>!e.IsWarning)
            .Select(e=>e.ErrorNumber+" "+e.ErrorText).Distinct().ToArray();
        if(errors.Length>0)throw new Exception(String.Join("\n",errors.Take(3)));
    }
    internal void MotionOnly(string dir,string docs){
        string api=Path.Combine(dir,"ScriptPortal.Vegas.dll");
        Version version=AssemblyName.GetAssemblyName(api).Version;
        int i=Array.IndexOf(mods,"MotionPath");
        byte[] data;
        try{data=Build(i,api,docs);}
        catch(Exception ex){throw new Exception("VEGAS API "+version+" · Motion Path 编译失败。\n"+ex.Message);}
        Place(docs,"Vegas Application Extensions/"+dlls[i]+".dll",data);
        Place(docs,"OtmHelper/Tools/MAD-Media.exe",payload["VEGAS/Tools/MAD-Media.exe"]);
        report.Add("VEGAS API "+version+" · Motion Path 编译通过。");
    }
    internal void Vegas(string dir,string docs){
        Place(docs,"OtmHelper/ThirdParty.md",payload["ThirdParty.md"]);
        foreach(var pair in payload)
            if(pair.Key.StartsWith("docs/season-licenses/",StringComparison.Ordinal))
                Place(docs,"OtmHelper/"+pair.Key,pair.Value);
        string api=Path.Combine(dir,"ScriptPortal.Vegas.dll");
        Version v=AssemblyName.GetAssemblyName(api).Version;
        Place(docs,"OtmHelper/Tools/MAD-Media.exe",payload["VEGAS/Tools/MAD-Media.exe"]);
        foreach(var name in new[]{"NAudio.Core.dll","NAudio.Midi.dll","LICENSE.txt"})
            Place(docs,"OtmHelper/NAudio-2.4.0/"+name,payload["VEGAS/NAudio/"+name]);
        int n=0;
        for(int i=0;i<mods.Length;i++){
            string file=dlls[i]+".dll";
            byte[] data;
            try{data=v.ToString()=="22.0.0.250"?payload["VEGAS/VP22/"+file]:Build(i,api,docs);}
            catch(Exception ex){report.Add("跳过 "+mods[i]+" · "+ex.Message);continue;}
            Place(docs,"Vegas Application Extensions/"+file,data);
            if(i==4){
                Place(docs,"Vegas Script Menu/Quick Roto.cs",payload["VEGAS/Source/QuickRoto/Quick Roto.cs"]);
                Place(docs,"OtmHelper/QuickRoto/Brush.jsx",payload["VEGAS/Source/QuickRoto/Brush.jsx"]);
            }
            n++;
        }
        report.Add("VEGAS API "+v+" · 可安装 "+n+" / 6 个模块。");
        if(n<6)report.Add("其余模块已跳过，已安装的功能可正常使用。");
    }

    internal static void Write(string path,byte[] data){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                stream.Write(data,0,data.Length);
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal string Commit(string store){
        if(plan.Count==0)throw new Exception("没有可安装的项目。请检查路径和依赖。\n"+String.Join("\n",report));
        var changed=new List<KeyValuePair<string,byte[]>>();
        string backup=Path.Combine(store,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8));
        var files=plan.Keys.Where(k=>!File.Exists(k)||!File.ReadAllBytes(k).SequenceEqual(plan[k])).ToList();
        if(files.Count==0){report.Add("所选文件已经是当前版本。");return "";}
        Directory.CreateDirectory(backup);
        string log=Path.Combine(backup,"files.tsv");
        try{
            foreach(var file in files){
                if(File.Exists(file)&&(File.GetAttributes(file)&FileAttributes.ReadOnly)!=0)throw new IOException("目标只读："+file);
                byte[] original=File.Exists(file)?File.ReadAllBytes(file):null;
                string name=original==null?"NEW":changed.Count.ToString("000")+"-"+Path.GetFileName(file);
                if(original!=null)File.WriteAllBytes(Path.Combine(backup,name),original);
                File.AppendAllText(log,name+"\t"+file+"\r\n",Encoding.UTF8);
                Write(file,plan[file]);
                changed.Add(new KeyValuePair<string,byte[]>(file,original));
            }
        }catch(Exception ex){
            changed.Reverse();
            var failed=new List<string>();
            foreach(var x in changed){
                try{
                    if(!File.ReadAllBytes(x.Key).SequenceEqual(plan[x.Key])){failed.Add(x.Key);continue;}
                    if(x.Value==null)File.Delete(x.Key);else Write(x.Key,x.Value);
                }catch{failed.Add(x.Key);}
            }
            throw new IOException(ex.Message+"\n"+(failed.Count==0?"本次已写入的文件已回退。":"请手动恢复："+String.Join("\n",failed))+"\n备份："+backup);
        }
        report.Add("写入 "+changed.Count+" 个文件。备份及清单："+backup);
        return backup;
    }
 }
 internal class Window:Form{
    CheckBox re,ve,register;
    TextBox root;
    ComboBox version;
    Label status;
    Button start;
    readonly string docs=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    readonly string local=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MADTools");
    T Add<T>(T control,string text,int x,int y,int w,int h) where T:Control{
        control.Text=text;control.SetBounds(x,y,w,h);Controls.Add(control);return control;
    }
    Button ButtonAt(string label,int x,int y,int width,Action action){
        var b=Add(new Button(),label,x,y,width,32);b.Click+=delegate{action();};return b;
    }
    static string Choose(string folder,string description){
        using(var d=new FolderBrowserDialog{Description=description,SelectedPath=folder,ShowNewFolderButton=false})
            return d.ShowDialog()==DialogResult.OK?d.SelectedPath:folder;
    }
    public Window(){
        Text="音 MAD 工具箱  ·  Windows x64"; Font=new Font("Microsoft YaHei UI",9F);
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(640,466);MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;
        StartPosition=FormStartPosition.CenterScreen;BackColor=Color.White;
        var head=Add(new Label(),"安装音 MAD 工具箱   ·   beta.9",24,17,580,36);
        head.Font=new Font(Font.FontFamily,16,FontStyle.Bold);
        Add(new Label(),"请先退出所选软件。下一步可选择下载组件或连接本机已有的程序。",26,59,602,26);
        re=Add(new CheckBox(),"REAPER   ·   选择资源目录，便携版请手动选择",26,92,565,27);
        root=Add(new TextBox(),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"REAPER"),47,128,468,28);
        re.Checked=File.Exists(Path.Combine(root.Text,"reaper.ini"));
        ButtonAt("浏览…",525,124,86,()=>{root.Text=Choose(root.Text,"选择含有 reaper.ini 的 REAPER 资源目录");re.Checked=true;});
        register=Add(new CheckBox(),"注册到动作列表，保留现有快捷键",47,159,550,27);register.Checked=true;
        ve=Add(new CheckBox(),"VEGAS Pro   ·   选择程序目录，扩展将写入共享的用户文档目录",26,204,586,28);
        version=Add(new ComboBox(),"",47,241,468,28);version.DropDownStyle=ComboBoxStyle.DropDownList;
        string vegas=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"VEGAS");
        if(Directory.Exists(vegas))foreach(var d in Directory.GetDirectories(vegas).OrderByDescending(x=>x)){
            if(File.Exists(Path.Combine(d,"ScriptPortal.Vegas.dll")))version.Items.Add(d);
        }
        if(version.Items.Count==1){version.SelectedIndex=0;ve.Checked=true;}
        version.SelectedIndexChanged+=delegate{ve.Checked=true;};
        ButtonAt("浏览…",525,237,86,()=>{var d=Choose(version.Text,"选择含有 ScriptPortal.Vegas.dll 的目录");
            if(d.Length>0){if(!version.Items.Contains(d))version.Items.Add(d);version.SelectedItem=d;ve.Checked=true;}});
        Add(new Label(),"22 Build 250 使用预编译版。其他版本按本机接口构建，不兼容的模块会跳过。",47,277,575,44);
        status=Add(new Label(),"安装前会备份同名文件。可选组件可稍后补装。\n跨软件粘贴参考 zzzzzz9125 的 UltraPaste!（超级粘贴）。\nMIDI 转换脚本由 ePi 编写，まいまい 介绍并再发布。",26,321,595,81);
        ButtonAt("使用说明",25,410,110,HelpFile);
        ButtonAt("仅解压…",146,410,108,Extract);
        start=ButtonAt("下一步",469,410,142,RunInstall);
        start.BackColor=Color.FromArgb(20,96,151);start.ForeColor=Color.White;start.FlatStyle=FlatStyle.Flat;
    }
    void HelpFile(){
        try{
            string f=Path.Combine(local,"Help","README.txt");var kit=new Install();
            Install.Write(f,Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(kit.Read("README.md")+"\r\n"+kit.Read("docs/guide.md")+"\r\n"+kit.Read("ThirdParty.md"))).ToArray());
            Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+f+"\"");
        }catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
    void Extract(){
        try{
            var dir=Choose("","选择手动安装包的保存位置");if(dir.Length==0)return;
            string target=Path.Combine(dir,"MAD-Tools-Manual");
            if(Directory.Exists(target))throw new IOException("已存在 "+target+"，请另选目录。");
            foreach(var p in new Install().payload)if(p.Key!="actions.txt")Install.Write(Path.Combine(target,p.Key),p.Value);
            MessageBox.Show(this,"已解压到 "+target+"\n尚未安装，请查看 README.md。");
        }catch(Exception ex){MessageBox.Show(this,ex.Message);}
    }
    void RunInstall(){
        try{
            if(!re.Checked&&!ve.Checked)throw new Exception("请至少选择一个软件。");
            if(re.Checked&&(!Path.IsPathRooted(root.Text)||!File.Exists(Path.Combine(root.Text,"reaper.ini"))))
                throw new Exception("请选择实际的 REAPER 资源目录。首次使用请先启动并退出一次 REAPER。");
            if(ve.Checked&&!File.Exists(Path.Combine(version.Text,"ScriptPortal.Vegas.dll")))throw new Exception("请选择 VEGAS 程序目录。");
            if(re.Checked&&Process.GetProcessesByName("reaper").Length>0)throw new Exception("请保存工程并退出 REAPER 后重试。");
            if(ve.Checked&&Process.GetProcesses().Any(p=>System.Text.RegularExpressions.Regex.IsMatch(p.ProcessName,@"^vegas(?:\d+)?(?:\.\d+)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase)))
                throw new Exception("请保存工程并退出 VEGAS 后重试。");
            UseWaitCursor=true;start.Enabled=false;start.Text="正在检查…";Refresh();
            var kit=new Install();
            var detected=Resources.Detect(kit,local,root.Text,re.Checked,ve.Checked);
            UseWaitCursor=false;
            using(var page=new Choices(kit,detected)){
            var answer=page.ShowDialog(this);
            if(answer!=DialogResult.OK&&answer!=DialogResult.Ignore)return;
            UseWaitCursor=true;start.Text="正在安装…";Refresh();
            if(re.Checked)kit.Reaper(root.Text,register.Checked);
            if(ve.Checked)kit.Vegas(version.Text,docs);
            kit.Commit(Path.Combine(local,"Backups"));
            UseWaitCursor=false;
            if(answer==DialogResult.OK)Fetch.Apply(this,page);
            }
            MessageBox.Show(this,String.Join("\n",kit.report)+"\n\n重新启动所选软件。快捷键与资源配置请查看使用说明。","安装结果",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"未完成安装",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{UseWaitCursor=false;start.Enabled=true;start.Text="下一步";}
    }
    [STAThread] public static void Main(){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Window());
    }
 }
}
