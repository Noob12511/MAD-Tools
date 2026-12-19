-- Restore older WAV-only results in place, without changing their local timebase.
local r,proj,link,base,alert,count=...
local rows,jobs,seen={},{},{}
local function chunk(i)
 local ok,s=r.GetItemStateChunk(i,"",false)
 if ok then return (s:gsub("SEL %d+","SEL")) end
end
for n=0,count-1 do
 local i=r.GetSelectedMediaItem(proj,n)
 local t=r.GetActiveTake(i)
 local src=t and r.GetMediaItemTake_Source(t)
 local info=src and not r.GetMediaSourceParent(src) and link.old(r.GetMediaSourceFileName(src,""))
 if info then
  local dir=info.media:match("^(.*)[\\/][^\\/]+$")
  local mov=dir.."\\result.mov"
  rows[#rows+1]={i=i,t=t,info=info,mov=mov,before=chunk(i)}
  if not seen[dir] and not r.file_exists(mov) then
   jobs[#jobs+1]=dir
   seen[dir]=true
  end
 end
end
if #rows==0 then return alert("新分离请只选一个音视频块。批量补画面需要选择保留原视频记录的 MSST result.wav。") end
if count>1 and r.MB("给选中的 "..#rows.." 个旧 MSST 块补画面？其他块保持不变。\n\n沿用分离音频，生成 "..#jobs.." 份预览。完成后可一起撤销。","MSST · 批量补画面",4)~=6 then return end
local function replace(row)
 local t,i,info=row.t,row.i,row.info
 if not r.ValidatePtr2(proj,i,"MediaItem*") or not r.ValidatePtr2(proj,t,"MediaItem_Take*") or
  not row.before or row.before~=chunk(i) or not r.file_exists(row.mov) then return false end
 local new=r.PCM_Source_CreateFromFile(row.mov)
 if not new then return false end
 local old=r.GetMediaItemTake_Source(t)
 if r.GetMediaSourceType(new,"")~="VIDEO" or r.GetMediaSourceNumChannels(new)<1 or
    math.abs(r.GetMediaSourceLength(old)-r.GetMediaSourceLength(new))>0.15 then
  r.PCM_Source_Destroy(new)
  return false
 end
 local start=r.GetMediaItemTakeInfo_Value(t,"D_STARTOFFS")
 if not r.SetMediaItemTake_Source(t,new) then r.PCM_Source_Destroy(new) return false end
 r.SetMediaItemTakeInfo_Value(t,"D_STARTOFFS",start)
 r.GetSetMediaItemTakeInfo_String(t,"P_EXT:MSST_LINK",row.mov,true)
 local _,label=r.GetSetMediaItemTakeInfo_String(t,"P_NAME","",false)
 if label=="" or label=="result.wav" or label:match("^MSST · ") then
  label="MSST · "..info.stem.." · 取样于 "..link.clock(info.base+start).." · "..info.original:match("[^\\/]+$")
  r.GetSetMediaItemTakeInfo_String(t,"P_NAME",label,true)
 end
 r.UpdateItemInProject(i)
 r.PCM_Source_Destroy(old)
 return true
end
local function apply(dir)
 if not r.ValidatePtr(proj,"ReaProject*") then return end
 local changed={}
 r.Undo_BeginBlock2(proj)
 for _,row in ipairs(rows) do
  if replace(row) then changed[#changed+1]=row.i end
 end
 r.Undo_EndBlock2(proj,"MSST 补回原片画面",-1)
 link.peaks(changed)
 local n=#changed
 if n<#rows then
  alert(("已补回 %d 块，%d 块因原片不可用、解码失败或编辑发生变化而保留原样。"):format(n,#rows-n)..(dir and "\n日志："..dir.."\\run.log" or ""))
 end
end
if #jobs==0 then return apply() end
local res=assert(loadfile(base.."resources.lua"))(r,base)
local cfg=res.choose(true)
if not cfg then return end
local dir=(os.getenv("TEMP") or r.GetProjectPathEx(proj,"")).."\\MSST-Restore-"..r.genGuid():sub(2,-2)
r.RecursiveCreateDirectory(dir,0)
local f,err=io.open(dir.."\\relink","wb")
if not f then return alert(err) end
f:write(table.concat(jobs,"\n"))
f:close()
local rc=res.start(cfg,dir)
if not rc or rc:match("^%-") then return alert("补画面任务启动失败。") end
local started=r.time_precise()
local function poll()
 local f=io.open(dir.."\\status","rb")
 if not f then
  if r.time_precise()-started>15 and not r.file_exists(dir.."/run.log") then return alert("MSST 未能启动，请检查 MSST-Start.exe、Python 环境和任务目录写权限。") end
  if r.time_precise()-started>3600 then return alert("补画面超时，请检查 "..dir.."\\run.log") end
  return r.defer(poll)
 end
 local status=f:read("*a")
 f:close()
 if status~="OK" then return alert(status) end
 apply(dir)
end
r.defer(poll)
