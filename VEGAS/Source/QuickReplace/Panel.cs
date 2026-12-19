using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Collections.Generic;
using ScriptPortal.Vegas;
namespace QuickReplace {
    public sealed class PanelWindow:Form {
        readonly Vegas host;
        Selection targets;
        readonly Label count,status,source,notice;
        readonly Button apply;
        readonly Timer poll=new Timer{Interval=300};
        readonly Dictionary<Pick,CheckBox> fields=new Dictionary<Pick,CheckBox>();
        readonly Color accent=Color.FromArgb(99,225,199),muted=Color.FromArgb(188,198,211),warning=Color.FromArgb(255,199,124);
        bool changing,busy,dirty=true;
        int idle;
        string configError="";
        public PanelWindow(Vegas v,Selection saved){
            host=v;targets=saved;
            AutoScaleMode=AutoScaleMode.None;Font=new Font("Microsoft YaHei UI",9.5f);
            Text="Quick Replace   /   批量替换素材";FormBorderStyle=FormBorderStyle.FixedDialog;
            BackColor=Color.FromArgb(29,33,40);ForeColor=Color.WhiteSmoke;MaximizeBox=MinimizeBox=false;
            StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;ShowIcon=false;
            ClientSize=new Size(504,630);
            count=L("",20,12,348,30,accent);count.Font=new Font(Font.FontFamily,11,FontStyle.Bold);
            B("重新记住目标",360,12,124,delegate{
                try{targets=new Selection(host.Project);RefreshTargets();}
                catch(Exception e){Error(e.Message);}
            });
            L("保持原块的轨道、起点、时长和音视频编组",21,43,463,24,muted);
            Rule(78);
            L("采用新素材的属性",20,89,222,31,accent);
            B("全部采用",264,89,106,()=>Choose(Pick.All));
            B("只换素材",378,89,106,()=>Choose((Pick)0));
            L("取消勾选的项目沿用原块设置。选择会自动保存。",20,125,470,24,muted);
            Row(159,Pick.FX,"事件 FX 与转场",Pick.Offset,"素材入点",Pick.Rate,"播放速率 / 拉伸");
            Row(189,Pick.FadeIn,"淡入与曲线",Pick.FadeOut,"淡出与曲线",Pick.Gain,"不透明度 / 增益");
            Row(219,Pick.Loop,"循环",Pick.Mute,"静音",Pick.Label,"事件与 Take 名称");
            Add(Pick.Snap,"吸附偏移",21,249);
            L("视频",20,284,450,24,accent);
            Row(312,Pick.Motion,"平移 / 裁剪",Pick.Velocity,"速度包络",Pick.Aspect,"保持宽高比");
            Row(342,Pick.Resample,"重采样模式",Pick.Interlace,"减少隔行闪烁",Pick.Undersample,"欠采样率");
            L("音频",20,378,450,24,accent);
            Row(406,Pick.Pitch,"音高与锁定",Pick.Method,"时间拉伸算法",Pick.Normal,"标准化 / 增益");
            Add(Pick.Channels,"声道映射",21,436);Add(Pick.Phase,"反转相位",178,436);
            Rule(474);
            source=L("",20,482,464,27,accent);
            status=L("",20,511,464,45,muted);
            B("从文件替换…",20,563,165,ChooseFile);
            apply=B("用时间轴素材替换   Ctrl+Alt+B",195,563,289,TryTimeline);
            apply.BackColor=accent;apply.ForeColor=BackColor;
            notice=L("",20,598,465,24,warning);
            notice.Font=new Font(Font.FontFamily,8.5f);
            using(var g=CreateGraphics()){
                float factor=Math.Max(1f,g.DpiX/96f);if(factor>1.01f)Scale(new SizeF(factor,factor));
            }
            Choose(Settings.Load(),false);RefreshTargets();
            host.TrackEventStateChanged+=Changed;
            host.TrackEventTimeChanged+=Changed;
            host.TrackEventCountChanged+=Changed;
            host.ProjectClosed+=ProjectClosed;
            poll.Tick+=delegate{
                if(!busy&&Visible&&!host.Transport.IsPlaying&&(dirty||++idle>=8)){
                    dirty=false;idle=0;RefreshSource();
                }
            };
            poll.Start();
        }
        void Changed(object sender,EventArgs args){dirty=true;}
        void ProjectClosed(object sender,EventArgs args){if(!busy&&!IsDisposed)Close();}
        protected override void Dispose(bool disposing){
            if(disposing){
                poll.Dispose();
                if(host!=null){
                    host.TrackEventStateChanged-=Changed;
                    host.TrackEventTimeChanged-=Changed;
                    host.TrackEventCountChanged-=Changed;
                    host.ProjectClosed-=ProjectClosed;
                }
            }
            base.Dispose(disposing);
        }
        Label L(string s,int x,int y,int w,int h,Color color){
            var l=new Label{Text=s,AutoEllipsis=true,UseMnemonic=false,ForeColor=color,TextAlign=ContentAlignment.MiddleLeft};
            l.SetBounds(x,y,w,h);Controls.Add(l);return l;
        }
        Button B(string s,int x,int y,int w,Action action){
            var b=new Button{Text=s,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
                BackColor=Color.FromArgb(58,65,77),ForeColor=ForeColor};
            b.FlatAppearance.BorderSize=0;b.SetBounds(x,y,w,33);b.Click+=delegate{if(!busy)action();};Controls.Add(b);return b;
        }
        void Rule(int y){Controls.Add(new Panel{Left=20,Top=y,Width=464,Height=1,BackColor=Color.FromArgb(63,71,81)});}
        void Add(Pick key,string caption,int x,int y){
            var c=new CheckBox{Text=caption,AutoSize=false,FlatStyle=FlatStyle.Standard};
            c.SetBounds(x,y,152,27);fields.Add(key,c);Controls.Add(c);
            c.CheckedChanged+=delegate{if(!changing)Save();};
        }
        void Row(int y,Pick a,string x,Pick b,string t,Pick c,string z){Add(a,x,21,y);Add(b,t,178,y);Add(c,z,335,y);}
        Pick Flags{get{return fields.Where(kv=>kv.Value.Checked).Aggregate((Pick)0,(r,kv)=>r|kv.Key);}}
        void Choose(Pick flags,bool save=true){
            changing=true;
            foreach(var pair in fields)pair.Value.Checked=(flags&pair.Key)!=0;
            changing=false;if(save)Save();
        }
        void Save(){
            try{Settings.Save(Flags);configError="";}catch{configError="无法写入用户配置，本次选择暂时生效。";}
            notice.Text=configError;
        }
        void RefreshTargets(){
            count.Text="已记住   "+targets.Videos+" 个视频   ·   "+targets.Audios+" 个音频";
            foreach(var p in fields){
                int bit=(int)p.Key;
                p.Value.Enabled=bit<1024||(bit<65536?targets.Videos>0:targets.Audios>0);
            }
            notice.Text=configError;RefreshSource();
        }
        void RefreshSource(){
            try{
                targets.Check(host.Project);
                var list=targets.Sources();
                source.Text="新来源   "+String.Join("  /  ",list.Select(e=>e.ActiveTake.Name).Distinct());
                status.Text="再次按快捷键或点击下方按钮即可替换。来源块本身不会改变。";
                apply.Enabled=true;apply.BackColor=accent;
            }catch(Exception e){
                source.Text="选择来源";status.Text=e.Message+"  也可直接从文件替换。";
                apply.Enabled=false;apply.BackColor=Color.FromArgb(65,74,86);
            }
        }
        void Error(string s){notice.Text=s;}
        void ChooseFile(){
            using(var picker=new OpenFileDialog{Title="选择新素材，该文件将替换所有已记住的目标",CheckFileExists=true,Multiselect=false,
                Filter="常用媒体|*.mp4;*.mov;*.avi;*.mxf;*.mkv;*.webm;*.m4v;*.wmv;*.mpg;*.wav;*.mp3;*.m4a;*.wma;*.flac;*.aac;*.ogg;*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.psd;*.gif;*.veg|所有文件|*.*",RestoreDirectory=true}){
                if(picker.ShowDialog(this)==DialogResult.OK)Perform(picker.FileName);
            }
        }
        public void TryTimeline(){Perform(null);}
        void Perform(string file){
            if(busy)return;
            busy=true;
            try{
                if(host.Transport.IsRecording)throw new Exception("录制结束后再替换。");
                if(host.Transport.IsPlaying)host.Transport.Stop();
                UseWaitCursor=true;
                if(file==null)Engine.FromTimeline(host.Project,targets,Flags);
                else Engine.FromFile(host.Project,targets,Flags,file);
                host.UpdateUI();Close();
            }catch(Exception e){
                Activate();RefreshSource();Error(e.Message);
                if(file!=null||apply.Enabled)MessageBox.Show(this,e.Message,"Quick Replace",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }finally{if(!IsDisposed)UseWaitCursor=false;busy=false;}
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys key){
            if(key==Keys.Escape&&!busy){Close();return true;}
            if(key==(Keys.Control|Keys.Alt|Keys.B)){TryTimeline();return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
    }
}
