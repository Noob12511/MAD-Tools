using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using ScriptPortal.Vegas;

namespace MadEdit {
 public sealed class Module : ICustomCommandModule {
    Vegas host;
    readonly Timer timer=new Timer{Interval=65};
    readonly CustomCommand[] cmds=new CustomCommand[4];
    static readonly string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MadMultiEdit");
    readonly string flag=Path.Combine(home,"paused");
    Shortcut keys;
    Project project;
    bool wasEditing;
    bool paused,dirty=true,busy,down,alt,pinned,structural;
    long next,refresh,undoGuard,collapse,activeUntil;
    Dictionary<long,State> basis;
    // TrackEvent equality handles wrappers returned by successive timeline enumerations.
    // Local IDs last only for this selection. Never use positions or hash codes as IDs.
    readonly Dictionary<TrackEvent,long> ids=new Dictionary<TrackEvent,long>();
    Dictionary<long,State> Capture(IEnumerable<TrackEvent> items){
        return items.Select(e=>new State(e,ids[e])).ToDictionary(s=>s.Id);
    }
    readonly Queue<string> history=new Queue<string>();
    static long Now {get{return System.Diagnostics.Stopwatch.GetTimestamp()*1000/System.Diagnostics.Stopwatch.Frequency;}}
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int n);
    static bool Held(Keys k){return GetAsyncKeyState((int)k)<0;}
    public void InitializeModule(Vegas v){
        host=v;paused=File.Exists(flag);
        Command(0,"MadAlternate","隔选 · 保留第 1、3、5… 块   Ctrl+Alt+I");
        Command(1,"MadMirror","水平翻转选中视频   Ctrl+Alt+H");
        Command(2,"MadPin","锁定 / 释放联动选区   Ctrl+Alt+G");
        Command(3,"MadLink","启用多选联动   Ctrl+Alt+Shift+L");
        cmds[3].Checked=!paused;
        host.TrackEventStateChanged+=Change;host.TrackEventTimeChanged+=Change;host.TrackEventDataChanged+=Change;
        host.TrackEventCountChanged+=delegate{if(!busy){structural=true;dirty=true;}};
        host.ProjectOpening+=delegate{Reset();project=null;};
        host.ProjectClosed+=delegate{Reset();project=null;};
        timer.Tick+=Tick;timer.Start();
    }
    void Command(int i,string key,string title){
        var c=cmds[i]=new CustomCommand(CommandCategory.Tools,key);
        c.CanAddToKeybindings=c.CanAddToToolbar=c.CanAddToMenu=true;
        c.DisplayName=title;c.Invoked+=delegate{Invoke(i);};
    }
    void Change(object s,EventArgs e){
        if(busy)return;
        if(Held(Keys.ControlKey)&&(Held(Keys.Z)||Held(Keys.Y)))undoGuard=Now+450;
        if(!dirty)next=Now+105;
        dirty=true;
        if(Held(Keys.Menu) && !Held(Keys.ControlKey))alt=true;
    }
    public ICollection GetCustomCommands(){return cmds;}
    void Reset(){
        ids.Clear();basis=null;wasEditing=false;pinned=false;collapse=0;history.Clear();alt=false;down=false;
        if(cmds[2]!=null)cmds[2].Checked=false;
    }
    void Invoke(int i){
        if(busy)return;
        busy=true;
        try{
            project=host.Project;
            if(i==3){
                paused=!paused;cmds[3].Checked=!paused;Reset();
                Directory.CreateDirectory(home);
                if(paused)File.WriteAllText(flag,"off");else if(File.Exists(flag))File.Delete(flag);
            }else if(i==2){
                if(pinned)Reset();
                else{
                    if(paused)throw new Exception("多选联动已暂停，请按 Ctrl+Alt+Shift+L 开启。");
                    var current=Engine.Selection(project);
                    if(current.Length<2)throw new Exception("请先多选需要一起编辑的事件。");
                    Snap(current);pinned=true;cmds[2].Checked=true;
                }
            }else{
                Reset();
                if(i==0)Engine.Alternate(project);else Engine.Mirror(project);
                host.UpdateUI();
            }
            if(!paused && basis==null)Snap(Engine.Selection(project));
            structural=false;
        }catch(Exception ex){Reset();MessageBox.Show(host.MainWindow,ex.GetBaseException().Message,"多选联动");}
        finally{busy=false;}
    }
    void Snap(TrackEvent[] selection){
        ids.Clear();history.Clear();
        if(selection.Length>1)foreach(var e in selection)ids.Add(e,ids.Count+1L);
        basis=selection.Length>1?Capture(selection):null;
    }
    void Tick(object s,EventArgs e){
        if(busy)return;
        busy=true;
        try{
            if(host.MainWindow==null)return;
            if(keys==null && host.MainWindow.Handle!=IntPtr.Zero)keys=new Shortcut(host.MainWindow.Handle,Invoke);
            if(keys==null)return;
            keys.Focus();
            if(paused || !keys.InVegas || host.Transport==null || host.Transport.IsRecording)return;
            long now=Now;
            if(Held(Keys.ControlKey)&&(Held(Keys.Z)||Held(Keys.Y)))undoGuard=now+450;
            if(down && Held(Keys.Menu) && !Held(Keys.ControlKey))alt=true;
            if(Held(Keys.LButton)){
                down=true;if(Held(Keys.Menu) && !Held(Keys.ControlKey))alt=true;
                return;
            }
            bool editing=basis!=null && (!keys.Main || keys.InFx);
            bool closing=wasEditing && !editing && basis!=null;
            wasEditing=editing;
            if(down){down=false;dirty=true;next=now+(basis==null?0:65);activeUntil=now+1300;}
            if(closing){dirty=true;next=0;collapse=now;activeUntil=now+600;}
            if(now<next || (!dirty && now<refresh))return;
            next=now+65;refresh=now+(editing?200:(now<activeUntil?165:1850));
            var p=host.Project;
            if(p==null)return;
            if(!object.ReferenceEquals(project,p)){Reset();project=p;structural=false;}
            bool inst=structural,usingAlt=alt;
            alt=false;structural=false;dirty=false;
            if(inst){Reset();}
            var sel=Engine.Selection(p);
            if(basis==null){Snap(sel);return;}
            if(basis.Values.Any(x=>!x.E.IsValid() || x.E.Locked || x.E.ActiveTake==null || !ids.ContainsKey(x.E) || ids[x.E]!=x.Id)){
                Reset();Snap(sel);return;
            }
            bool subset=sel.All(x=>ids.ContainsKey(x));
            bool same=subset && sel.Length==basis.Count;
            // VEGAS may reduce the selection to the dragged A/V group on mouse-up.
            // A slip also needs the original selection, including linked audio.
            bool trimmed=subset && sel.Any(x=>Math.Abs(x.Length.Nanos-basis[ids[x]].Len)>=1000 ||
                (usingAlt && Math.Abs(x.ActiveTake.Offset.Nanos-basis[ids[x]].Off)>=1000));
            bool editor=!same && subset && (editing || closing);
            if(editor && sel.Length==0){collapse=now;refresh=now+165;}
            if(!same && (!subset || (sel.Length==0 && !editor) || (sel.Length>1 && !pinned && !trimmed && !editor))){
                Reset();Snap(sel);return;
            }
            if(!same && !pinned){
                // Clicking an FX or pan/crop icon may narrow the selection before the editor opens.
                if(editor || collapse==0)collapse=now;
                if(editor)refresh=now+165;
                if(!editor && now-collapse>650 && !trimmed){Reset();Snap(sel);return;}
            }else collapse=0;
            var current=Capture(same?sel:basis.Values.Select(x=>x.E).ToArray());
            var pre=Engine.PositionKey(basis);var post=Engine.PositionKey(current);
            bool replay=pre!=post && history.Contains(pre+"->"+post);
            // A two-event FX sync also creates a native undo record. Replaying
            // the follower alone must not send the value straight back.
            if(pre==post && history.Count!=0){
                foreach(var pair in current){
                    var state=pair.Value;var previous=basis[pair.Key];
                    foreach(var key in state.Slots.Keys){
                        if(!state.Changed(previous,key))continue;
                        if((key!="pan" || (!editing && !closing)) && history.Contains("f:"+pair.Key+":"+key+":"+previous.Slots[key].Key+">"+state.Slots[key].Key))
                            undoGuard=now+180;
                    }
                }
            }
            int count=now<undoGuard ? 0 : Engine.Sync(p,basis,current,usingAlt,!replay,!same && !pinned && (!editor || trimmed));
            if(count>0){
                var done=Capture(current.Values.Select(x=>x.E));
                if(pre!=post){
                    history.Enqueue(Engine.PositionKey(done)+"->"+post);
                    history.Enqueue(post+"->"+pre);
                }else foreach(var pair in done){
                    var prior=current[pair.Key];var after=pair.Value;
                    foreach(var key in after.Slots.Keys)if(after.Changed(prior,key))
                        history.Enqueue("f:"+pair.Key+":"+key+":"+after.Slots[key].Key+">"+prior.Slots[key].Key);
                }
                while(history.Count>64)history.Dequeue();
                basis=done;host.UpdateUI();
            }else basis=current;
        }catch(Exception ex){
            Reset();next=Now+700;
            try{Directory.CreateDirectory(home);var log=Path.Combine(home,"last-error.txt");
                File.WriteAllText(log,DateTime.Now+" "+ex);}catch{}
        }finally{busy=false;}
    }
 }
 internal sealed class Shortcut:NativeWindow{
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
    readonly IntPtr frame;
    readonly uint self;
    readonly Action<int> run;
    readonly Keys[] inputs={Keys.I,Keys.H,Keys.G,Keys.L};
    readonly bool[] bound=new bool[4];
    [DllImport("user32.dll")]static extern IntPtr GetFocus();
    [DllImport("user32.dll")]static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,System.Text.StringBuilder name,int size);
    public bool InVegas,Main;
    public bool InFx {
        get{
            var name=new System.Text.StringBuilder(240);
            var h=GetFocus();
            for(int n=0;n<16 && h!=IntPtr.Zero && h!=frame;n++,h=GetParent(h)){
                if(GetWindowText(h,name,name.Capacity)==0)continue;
                var label=name.ToString();
                if(label.IndexOf("Event FX",StringComparison.OrdinalIgnoreCase)>=0 ||
                    label.IndexOf("Pan/Crop",StringComparison.OrdinalIgnoreCase)>=0 ||
                    label.Contains("平移/裁") || label.Contains("平移和裁") || label.Contains("事件 FX") || label.Contains("事件FX") || label.Contains("事件特效"))return true;
            }
            return false;
        }
    }
    public Shortcut(IntPtr h,Action<int> action){
        frame=h;run=action;GetWindowThreadProcessId(h,out self);
        CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
    }
    public void Focus(){
        IntPtr active=GetForegroundWindow();uint pid;
        GetWindowThreadProcessId(active,out pid);InVegas=pid==self;Main=active==frame;
        for(int k=0;k<4;k++){
            if(Main && !bound[k])bound[k]=RegisterHotKey(Handle,k+1,(uint)(k==3?0x4007:0x4003),(uint)inputs[k]);
            if(!Main && bound[k]){UnregisterHotKey(Handle,k+1);bound[k]=false;}
        }
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312 && GetForegroundWindow()==frame)run(m.WParam.ToInt32()-1);
        else base.WndProc(ref m);
    }
 }
}
