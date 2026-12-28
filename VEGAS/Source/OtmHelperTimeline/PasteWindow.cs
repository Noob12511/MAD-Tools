using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using ScriptPortal.Vegas;
namespace OtmTimeline {
 internal sealed class PasteWindow:Form {
    readonly Vegas host;
    readonly ComboBox mode,effect;
    readonly CheckBox absolute,fill,rate,audio;
    readonly TrackBar stretch;
    int Px(int n){return host.UIScale(n);}
    public PasteWindow(Vegas v){
        host=v;Text="粘贴 REAPER 物件";
        Font=new Font("Microsoft YaHei UI",9);AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.FixedToolWindow;StartPosition=FormStartPosition.CenterParent;
        BackColor=Color.FromArgb(34,36,40);ForeColor=Color.WhiteSmoke;
        ClientSize=new Size(Px(422),Px(211));
        mode=ListAt(18,18,234);
        mode.Items.AddRange(new[]{"自动 · 有视频选区就对轨","仅粘贴参考轨","原工程 · 音视频分轨"});
        absolute=CheckAt(261,18,143,"原工程位置",false);
        fill=CheckAt(18,61,126,"连续铺满",false);
        rate=CheckAt(150,61,121,"继承速度",true);
        audio=CheckAt(286,61,118,"含音频",true);
        effect=ListAt(18,61,165);effect.Items.AddRange(new[]{"交替左右翻转","交替上下翻转","保留原方向"});effect.SelectedIndex=0;
        var amount=AddLabel(196,61,112,28);
        stretch=new TrackBar{Minimum=0,Maximum=100,TickStyle=TickStyle.None,AutoSize=false,BackColor=BackColor};
        Place(stretch,300,61,110,30);
        amount.Text="拉伸 0%";stretch.ValueChanged+=delegate{amount.Text="拉伸 "+stretch.Value+"%";};
        var explain=AddLabel(18,96,386,36);
        mode.SelectedIndexChanged+=delegate{
            fill.Visible=rate.Visible=audio.Visible=mode.SelectedIndex==2;
            stretch.Visible=effect.Visible=amount.Visible=mode.SelectedIndex==0;
            explain.Text=new[]{"选中视频时按节奏生成，否则只粘贴参考轨。","只插入参考块，便于稍后对齐。","按原轨道粘贴视频和音频。"}[mode.SelectedIndex];
        };
        mode.SelectedIndex=0;RestoreOptions();
        var keep=new Button{Text="保存设置",FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(61,65,72)};
        var paste=new Button{Text="粘贴",FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(70,202,181),ForeColor=Color.Black};
        Place(keep,18,151,172,38);Place(paste,202,151,202,38);
        keep.FlatAppearance.BorderSize=paste.FlatAppearance.BorderSize=0;
        keep.Click+=delegate{RememberOptions();Close();};
        paste.Click+=delegate{try{Paste();Close();}catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}};
        AcceptButton=paste;
    }
    internal void PasteClipboard(){Paste();}

        static readonly string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OtmHelper","ReaperPaste.txt");
        void RestoreOptions(){
            try {
                int mask;
                if(!File.Exists(settings)||!int.TryParse(File.ReadAllText(settings),out mask)||mask<0||mask>25600+191||(mask&3)>2)return;
                absolute.Checked=(mask&4)!=0;fill.Checked=(mask&8)!=0;
                rate.Checked=(mask&16)!=0;audio.Checked=(mask&32)!=0;
                mode.SelectedIndex=mask&3;
                if(mask>=64){effect.SelectedIndex=(mask>>6)&3;stretch.Value=(mask>>8)&127;}
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void RememberOptions(){
            try {
                int mask=mode.SelectedIndex|(absolute.Checked?4:0)|(fill.Checked?8:0)|(rate.Checked?16:0)|(audio.Checked?32:0);
                Directory.CreateDirectory(Path.GetDirectoryName(settings));
                File.WriteAllText(settings,(mask|(effect.SelectedIndex<<6)|(stretch.Value<<8)).ToString());
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        void Paste(){
            PasteFrom(Clipboard.GetDataObject());
        }
        internal void PasteFrom(IDataObject data){
            if(host.Transport.IsPlaying)throw new InvalidOperationException("请暂停播放后粘贴。");
            var project=host.Project;
            var cursor=host.Transport.CursorPosition;
            var copy=ReaperCopy.Read(data,project.Ruler.BeatsPerMinute);
            if(copy.ProjectFile)mode.SelectedIndex=2;
            var selected=Timeline.Events(project).OfType<VideoEvent>().Where(v=>v.Selected).Take(2).ToList();
            if(mode.SelectedIndex==0 && selected.Count>1)
                throw new InvalidOperationException("自动对轨请只选一个视频模板，或切换为「仅粘贴参考轨」。");
            var options=new ReaperPaste{
                Absolute=absolute.Checked, Original=mode.SelectedIndex==2, ReferenceOnly=mode.SelectedIndex==1,
                Fill=fill.Checked, Rate=rate.Checked, Audio=audio.Checked, Stretch=stretch.Value,
                Flip=effect.SelectedIndex==2?0:effect.SelectedIndex+1
            };
            var message=options.Apply(project,copy,cursor,selected.FirstOrDefault());
            RememberOptions();
            host.UpdateUI();

            if(message.Contains("上限")||message.Contains("跳过"))MessageBox.Show(host.MainWindow,message,"REAPER");
        }
        void Place(Control item,int x,int y,int w,int h) {
            item.SetBounds(Px(x),Px(y),Px(w),Px(h));
            Controls.Add(item);
        }
        CheckBox CheckAt(int x,int y,int w,string text,bool value) {
            var item=new CheckBox { Text=text, Checked=value, ForeColor=ForeColor };
            Place(item,x,y,w,28);
            return item;
        }
        Label AddLabel(int x,int y,int w,int h) {
            var item = new Label { TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false };
            Place(item,x,y,w,h);
            return item;
        }
        ComboBox ListAt(int x,int y,int w) {
            var item = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
            Place(item,x,y,w,28);
            return item;
        }
}}
