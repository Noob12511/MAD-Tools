// The VEGAS launcher supplies a per-event "job" object before this script.
(function (job) {
    var folder = new Folder(job.dir);
    var project = app.project;
    var comp, layer, footage, palette;
    var start, finished = false;
    var key = "QuickRoto_" + job.id;

    function signal(name, text) {
        var file = new File(folder.fsName + "/" + name + ".tmp");
        file.encoding = "UTF-8";
        if (!file.open("w")) throw new Error("无法写入 " + file.fsName);
        file.write(String(text || "ok"));
        file.close();
        if (!file.rename(name + ".txt")) throw new Error("无法更新任务状态 " + name);
    }
    function cancelled() {
        return new File(folder.fsName + "/stop.txt").exists;
    }
    function edit(tool) {
        if (!isValid(layer) || !isValid(comp)) throw new Error("请保留本次创建的合成与图层。");
        comp.openInViewer();
        layer.selected = true;
        var viewer = layer.openInViewer();
        if (viewer) viewer.setActive();
        app.project.toolType = tool;
    }
    function render() {
        var queue = app.project.renderQueue;
        if (queue.rendering) throw new Error("AE 渲染队列正忙。");
        var held = [], task = null, i;
        var out = new File(folder.fsName + "/Roto.avi");
        if (out.exists) throw new Error("该任务已输出过文件。");
        try {
            for (i=1; i<=queue.numItems; i++) {
                var old = queue.item(i);
                if (old.status === RQItemStatus.QUEUED) {
                    old.render = false;
                    held.push(old);
                }
            }
            task = queue.items.add(comp);
            task.timeSpanStart = 0;
            task.timeSpanDuration = comp.duration;
            var module = task.outputModule(1);
            var templates = module.templates, pick = "";
            for (i=0; i<templates.length; i++) {
                if (/^(使用 Alpha 无损耗|Lossless with Alpha)$/i.test(templates[i])) {
                    pick = templates[i]; break;
                }
            }
            if (!pick) throw new Error("找不到 AE 的「使用 Alpha 无损耗」输出模块。");
            module.applyTemplate(pick);
            var settings = module.getSettings(GetSettingsFormat.STRING);
            if (settings.Format !== "AVI" || settings.Channels !== "RGB + Alpha")
                throw new Error("请检查 AE 无损 Alpha 模板的格式和通道。");
            module.file = out;
            task.render = true;
            signal("rendering", "ok");
            queue.render();
            if (task.status !== RQItemStatus.DONE || !out.exists || out.length < 128)
                throw new Error("渲染已中止，未替换 VEGAS 素材。");
            if (!cancelled()) signal("done", [start,settings.Color,comp.frameRate,comp.duration].join("\n"));
        } finally {
            if (task) { try { task.remove(); } catch (ignored) {} }
            for (i=0; i<held.length; i++) {
                try { held[i].render = true; } catch (ignored2) {}
            }
        }
    }
    function fail(error) {
        try { signal("error", error.toString() + "  (JSX " + error.line + ")"); }
        catch (e) { alert(error.toString() + "\n" + e.toString()); }
    }
    try {
        if (cancelled()) return;
        if (!project) project = app.newProject();
        app.beginUndoGroup("Quick Roto · " + job.id);
        try {
            if (job.reopen) {
                for (var n=1; n<=project.numItems; n++) {
                    var candidate=project.item(n);
                    if (candidate instanceof CompItem && candidate.name==="Roto · "+job.id) {
                        comp=candidate; break;
                    }
                }
                if (!comp || comp.numLayers !== 1) throw new Error("请保留原来的单图层抠图合成。");
                layer=comp.layer(1);
                start=-layer.startTime;
            } else {
                var input = new File(job.path);
                if (!input.exists) throw new Error("源文件离线。");
                var opts = new ImportOptions(input);
                opts.importAs = ImportAsType.FOOTAGE;
                opts.sequence = false;
                footage = project.importFile(opts);
                if (!footage.hasVideo) throw new Error("AE 无法识别视频流。");
                var still = footage.mainSource.isStill;
                var fps = still ? job.fps : footage.frameRate;
                if (!(fps > 0 && fps <= 99)) throw new Error("素材帧率超出 AE 合成范围。");
                var total = Math.max(1,Math.round(footage.duration * fps));
                var first = Math.max(0,Math.floor(job.begin * fps + 0.00001));
                var end = Math.ceil(job.end * fps - 0.00001);
                if (still) { first=0; end=1; }
                else if (job.full || (job.loop && end > total)) { first=0; end=total; }
                else { first=Math.min(first,total-1); end=Math.min(total,end); }
                start = first / fps;
                var frames = Math.max(1,end-first);
                if (frames * footage.width * footage.height * 4 > 4294967296) {
                    if (!confirm("预计透明 AVI 约 " + (frames*footage.width*footage.height*4/1073741824).toFixed(1) +
                        " GB，包含 " + frames + " 帧。继续创建抠图合成？")) {
                        signal("cancel", "ok"); return;
                    }
                }
                comp = project.items.addComp("Roto · " + job.id,footage.width,footage.height,
                    footage.pixelAspect,frames/fps,fps);
                layer = comp.layers.add(footage);
                layer.startTime = -start;
                layer.inPoint = 0;
                layer.outPoint = comp.duration;
                if (layer.hasAudio) layer.audioEnabled = false;
                comp.time = Math.min((frames-1)/fps,Math.max(0,Math.floor(job.cursor*fps-first+0.00001)/fps));
                comp.resolutionFactor = [1,1];
            }
            edit(ToolType.Tool_Quickselect);
        } finally { app.endUndoGroup(); }

        palette = new Window("palette", "Quick Roto  /  " + job.id, undefined, {closeButton:true});
        $.global[key] = palette;
        palette.orientation = "column";
        palette.alignChildren = ["fill","center"];
        palette.margins = 14;
        palette.preferredSize.width = 280;
        palette.spacing = 9;
        palette.add("statictext",undefined,"涂前景，Alt 涂抹排除背景。");
        palette.add("statictext",undefined,"按住 Ctrl 左右拖动调整笔径。");
        palette.add("statictext",undefined,"检查传播范围，确认后可冻结。");
        var tools = palette.add("group");
        tools.add("button",undefined,"Roto 笔刷").onClick = function(){edit(ToolType.Tool_Quickselect);};
        tools.add("button",undefined,"调整边缘").onClick = function(){edit(ToolType.Tool_Hairbrush);};
        var apply = palette.add("button",undefined,"渲染并送回 VEGAS");
        apply.preferredSize.height = 36;
        palette.onClose = function(){
            if (!finished && !cancelled()) signal("cancel","ok");
            $.global[key] = null;
        };
        apply.onClick = function() {
            if (cancelled()) { palette.close(); return; }
            if (!isValid(layer) || !isValid(comp)) {alert("找不到当前任务的图层。");return;}
            if (!layer.property("ADBE Effect Parade").property("ADBE Samurai") &&
                layer.property("ADBE Mask Parade").numProperties === 0) {
                alert("请先在图层窗口用 Roto 笔刷标出主体。"); return;
            }
            finished = true;
            palette.hide();
            try { render(); } catch(e) { fail(e); }
            finally { palette.close(); $.global[key] = null; }
        };
        palette.show();
        if ($.screens.length) palette.location = [$.screens[0].left + 52,$.screens[0].top + 245];
        signal("ready",comp.name);
    } catch(e) { fail(e); }
})(job);
