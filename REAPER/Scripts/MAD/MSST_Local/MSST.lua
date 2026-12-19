local r = reaper
local base = debug.getinfo(1,"S").source:sub(2):match("^(.*[\\/])")
local function alert(s) r.MB(s,"MSST 本地分离",0) end
for _,part in ipairs({'link.lua','restore.lua','resources.lua'}) do
 if not r.file_exists(base..part) then return alert('缺少 '..part..'，请完整复制 MSST_Local 目录。') end
end
local proj = r.EnumProjects(-1,"")
local item = r.GetSelectedMediaItem(proj,0)
local count=r.CountSelectedMediaItems(proj)
if count==0 then return alert("请选择一个音视频块，或多选需要补画面的旧 MSST WAV。") end
local take = r.GetActiveTake(item)
local link=assert(loadfile(base.."link.lua","t",_ENV))(r,proj,item,take,alert)
local function restore()
 return assert(loadfile(base.."restore.lua","t",_ENV))(r,proj,link,base,alert,count)
end
if count>1 then return restore() end
if not take or r.TakeIsMIDI(take) then return alert("请选择音频 take。") end
local function tv(key) return r.GetMediaItemTakeInfo_Value(take,key) end
local src = r.GetMediaItemTake_Source(take)
local file = r.GetMediaSourceFileName(src,"")
local len = r.GetMediaItemInfo_Value(item,"D_LENGTH")
local offset,rate = tv("D_STARTOFFS"),tv("D_PLAYRATE")
local handled,original,sourceOffset,repair=link.menu(file)
if repair then return restore() end
if handled then return end
if file=="" or r.GetMediaSourceParent(src) or offset<0 or offset+len*rate>r.GetMediaSourceLength(src)+0.001
 or r.GetTakeNumStretchMarkers(take)>0 or r.TakeFX_GetCount(take)>0 or r.CountTakeEnvelopes(take)>0
 or tv("I_CHANMODE")~=0 or r.GetMediaSourceNumChannels(src)>2 or r.GetMediaItemInfo_Value(item,"B_ALLTAKESPLAY")~=0 then
 return alert("此片段含循环跨界、反向、拉伸标记、take 效果或特殊声道等设置。请先将它粘合为普通音频块。")
end
if original then
 if sourceOffset<0 or not r.file_exists(original) then return alert("原片离线或范围无效，当前块已保留。\n"..original) end
 file,offset=original,sourceOffset
end
local res=assert(loadfile(base.."resources.lua"))(r,base)
local cfg=res.choose(false)
if not cfg then return end
local models=cfg.models
local ns="MSST_Local"
local previous=r.GetExtState(ns,"model")
local names={speech="对白",effects="效果音",music="音乐",vocals="人声",instrumental="伴奏",
             speaker_a="说话人 A",speaker_b="说话人 B",music_vocals="歌曲里的歌声",
             music_instrumental="歌曲伴奏",sfx="效果音"}
local opts,choices={},{}
local function entry(m,s,label)
 opts[#opts+1]=label
 choices[#choices+1]={m,s}
end
for _,m in ipairs(models) do
 if m[1]==previous then
  local stem=r.GetExtState(ns,m[1])
  for i=5,#m do if m[i]==stem then entry(m,stem,"沿用上次 · "..(names[stem] or stem).." · "..m[1]) end end
 end
end
for _,m in ipairs(models) do
 opts[#opts+1]=">"..m[1]
 for i=5,#m do
  local s=m[i]
  entry(m,s,(i==#m and "<" or "")..(names[s] and names[s].."  ("..s..")" or s))
 end
end
local mx,my=r.GetMousePosition()
gfx.init("MSST",1,1,0,mx,my)
gfx.x,gfx.y=0,0
local pick=choices[gfx.showmenu(table.concat(opts,"|"))]
gfx.quit()
if not pick then return end
local m,stem=table.unpack(pick)
r.SetExtState(ns,"model",m[1],true)
r.SetExtState(ns,m[1],stem,true)
local dir=r.GetProjectPathEx(proj,"").."\\MSST Takes\\"..r.genGuid():sub(2,-2)
r.RecursiveCreateDirectory(dir,0)
local f,err=io.open(dir.."\\request","wb")
if not f then return alert(err) end
f:write(table.concat({file,tostring(offset),tostring(len*rate),m[2],m[1],m[3],m[4],stem},"\n"))
f:close()
local _,before=r.GetItemStateChunk(item,"",false)
local rc=res.start(cfg,dir,m.assets)
if not rc or rc:match("^%-") then return alert("无法启动 MSST 后台任务："..tostring(rc)) end
local started=r.time_precise()
local function poll()
 local f=io.open(dir.."\\status","rb")
 if not f then
  if r.time_precise()-started>15 and not r.file_exists(dir.."/run.log") then return alert("MSST 未能启动，请检查 MSST-Start.exe、Python 环境和任务目录写权限。") end
  if r.time_precise()-started>1800 then return alert("等待超过 30 分钟，请检查 "..dir.."\\run.log") end
  return r.defer(poll)
 end
 local status=f:read("*a")
 f:close()
 if status~="OK" then return alert(status.."\n日志："..dir.."\\run.log") end
 if not r.ValidatePtr(proj,"ReaProject*") or not r.ValidatePtr2(proj,item,"MediaItem*") or not r.ValidatePtr2(proj,take,"MediaItem_Take*") then return alert("原片段已关闭或删除，结果保存在 "..dir) end
 local _,after=r.GetItemStateChunk(item,"",false)
 if before:gsub("SEL %d+","SEL")~=after:gsub("SEL %d+","SEL") then return alert("原片段在分离期间发生编辑，结果保存在 "..dir) end
 if r.file_exists(dir.."\\result.mov") then return link.attach(dir.."\\result.mov") end
 local wave=r.PCM_Source_CreateFromFile(dir.."\\result.wav")
 if not wave then return alert("无法读取结果："..dir) end
 local sourceTrack=r.GetMediaItemTrack(item)
 local nextIndex=math.floor(r.GetMediaTrackInfo_Value(sourceTrack,"IP_TRACKNUMBER"))
 local dest=r.GetTrack(proj,nextIndex)
 local created=not dest
 if created and not r.InsertTrackInProject and (not r.InsertTrackAtIndex or r.EnumProjects(-1,"")~=proj) then
  r.PCM_Source_Destroy(wave)
  return alert("当前 REAPER 无法在后台工程新建音轨，未改变工程。请切回原工程后导入 "..dir.."\\result.wav")
 end
 r.Undo_BeginBlock2(proj)
 if created then
  if r.InsertTrackInProject then r.InsertTrackInProject(proj,nextIndex,0)
  else r.InsertTrackAtIndex(nextIndex,false) end
  dest=r.GetTrack(proj,nextIndex)
 end
 local output=dest and r.AddMediaItemToTrack(dest)
 local new=output and r.AddTakeToMediaItem(output)
 if not new then
  if output then r.DeleteTrackMediaItem(dest,output) end
  if created and dest then r.DeleteTrack(dest) end
  r.PCM_Source_Destroy(wave)
  r.Undo_EndBlock2(proj,"MSST 分离",-1)
  return alert("无法添加结果音频块，文件保存在 "..dir)
 end
 if created then
  r.GetSetMediaTrackInfo_String(dest,"P_NAME","MSST",true)
  r.TrackList_AdjustWindows(false)
 end
 for _,key in ipairs({"D_POSITION","D_LENGTH","D_VOL","D_FADEINLEN","D_FADEOUTLEN",
                      "D_FADEINDIR","D_FADEOUTDIR","C_FADEINSHAPE","C_FADEOUTSHAPE"}) do
  r.SetMediaItemInfo_Value(output,key,r.GetMediaItemInfo_Value(item,key))
 end
 r.SetMediaItemInfo_Value(output,"B_LOOPSRC",0)
 r.SetMediaItemTake_Source(new,wave)
 for _,k in ipairs({"D_PLAYRATE","D_PITCH","B_PPITCH","I_PITCHMODE","D_VOL","D_PAN","D_PANLAW"}) do
  r.SetMediaItemTakeInfo_Value(new,k,tv(k))
 end
 r.GetSetMediaItemTakeInfo_String(new,"P_NAME","MSST · "..(names[stem] or stem),true)
 r.SetActiveTake(new)
 r.UpdateItemInProject(output)
 r.Undo_EndBlock2(proj,"MSST 分离："..stem,-1)
 link.peaks({output})
end
r.defer(poll)
