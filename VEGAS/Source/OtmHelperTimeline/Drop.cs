using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ScriptPortal.Vegas;
using OleData = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace OtmTimeline {
    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOleDropTarget {
        [PreserveSig] int DragEnter([MarshalAs(UnmanagedType.Interface)] OleData data, int keys, long xy, ref int effect);
        [PreserveSig] int DragOver(int keys, long xy, ref int effect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop([MarshalAs(UnmanagedType.Interface)] OleData data, int keys, long xy, ref int effect);
    }

    // VEGAS 22 registers the frame, leaving the document HWND free. Register
    // only on that child. Pass all other formats to the original frame target.
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    public sealed class TimelineDrop : IOleDropTarget {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr hwnd,string name);
        [DllImport("ole32.dll")] static extern int RegisterDragDrop(IntPtr hwnd,IOleDropTarget target);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hwnd);
        readonly Vegas host;
        readonly IOleDropTarget native;
        readonly Action<string> notify;
        OleData converted;
        Score score;
        string error;
        bool entered;

        internal TimelineDrop(Vegas vegas,Action<string> message) {
            host = vegas;
            notify = message;
            IntPtr doc = host.TimelineWindow.Handle;
            if (doc == IntPtr.Zero || GetParent(doc) != host.MainWindow.Handle)
                throw new InvalidOperationException("时间轴窗口尚未就绪");
            IntPtr target = GetProp(host.MainWindow.Handle,"OleDropTargetInterface");
            if (target == IntPtr.Zero) throw new InvalidOperationException("VEGAS 拖放接口未就绪");
            native = (IOleDropTarget)Marshal.GetObjectForIUnknown(target);
            Marshal.ThrowExceptionForHR(RegisterDragDrop(doc,this));
        }
        public int DragEnter(OleData data,int keys,long xy,ref int effect) {
            converted = null; score = null; error = null; entered = false;
            try {
                string[] paths = null;
                try { paths = new DataObject(data).GetData(DataFormats.FileDrop,false) as string[]; }
                catch (ExternalException) { }
                if (paths != null && paths.Length == 1 && IsMidi(paths[0])) {
                    score = Score.Import(paths[0],host.Project.Ruler.BeatsPerMinute);
                    var proxy = new DataObject();
                    proxy.SetData(DataFormats.FileDrop,new[]{score.PathName});
                    converted = (OleData)proxy;
                }
                entered = true;
                return native.DragEnter(converted ?? data,keys,xy,ref effect);
            } catch (Exception ex) {
                error = ex.Message;
                effect = 0;
                return 0;
            }
        }
        internal static bool IsMidi(string path) {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".mid" || ext == ".midi";
        }
        public int DragOver(int keys,long xy,ref int effect) {
            if (entered) return native.DragOver(keys,xy,ref effect);
            effect = 0;
            return 0;
        }
        public int DragLeave() {
            converted = null; score = null;
            if (!entered) return 0;
            entered = false;
            return native.DragLeave();
        }
        public int Drop(OleData data,int keys,long xy,ref int effect) {
            try {
                if (!entered) { effect = 0; notify(error); return 0; }
                entered = false;
                if (converted == null) return native.Drop(data,keys,xy,ref effect);
                var project = host.Project;
                var before = Timeline.Events(project).Where(Timeline.IsReference).ToArray();
                int trackCount = project.Tracks.Count;
                int result = 0, action = 1;
                Timeline.Edit(project,"OTM · MIDI 参考块",delegate {
                    result = native.Drop(converted,keys,xy,ref action);
                    var added = Timeline.Events(project).Where(e=>Timeline.IsReference(e) &&
                        string.Equals(e.ActiveTake.MediaPath,score.PathName,StringComparison.OrdinalIgnoreCase) &&
                        !before.Contains(e)).ToList();
                    if (added.Count == 0)
                        throw new InvalidOperationException("请将 MIDI 拖至时间轴空白处，或拖入面板。");
                    foreach (var clip in added) {
                        clip.Mute = true;
                        clip.Loop = false;
                        clip.Selected = true;
                        clip.ActiveTake.Name = score.Title;
                        if (project.Tracks.Count > trackCount && clip.Track.Events.Count == 1) {
                            clip.Track.Mute = true;
                            clip.Track.Name = "MIDI · " + score.Bpm.ToString("0.##") + " BPM";
                        }
                    }
                });
                effect = 1;
                host.UpdateUI();
                return result;
            } catch (Exception ex) {
                effect = 0;
                notify(ex.Message);
                return 0;
            } finally { converted = null; score = null; }
        }
    }
}
