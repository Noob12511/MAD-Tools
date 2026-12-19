-- The media directory is the durable link. A take tag also survives splits,
-- renaming by RapGrid and switching back to the original source.
local r,proj,item,take,alert=...
local function tv(k) return r.GetMediaItemTakeInfo_Value(take,k) end
local function tag(v) return select(2,r.GetSetMediaItemTakeInfo_String(take,"P_EXT:MSST_LINK",v or "",v~=nil)) end
local function clock(s)
 local n=math.floor(s*1000+0.5)
 return string.format("%02d:%02d:%02d.%03d",n//3600000,n//60000%60,n//1000%60,n%1000)
end
local function name(path) return path:match("[^\\/]+$") or path end
local function read(media)
 local dir=media:match("^(.*[\\/])[^\\/]+$")
 if not dir or not dir:lower():match("[\\/]msst takes[\\/][%x%-]+[\\/]$") or
    not (name(media):lower()=="result.mov" or name(media):lower()=="result.wav") then return end
 local f=io.open(dir.."request","rb")
 if not f then return end
 local lines={}
 for i=1,8 do lines[i]=(f:read("l") or ""):gsub("\r$","") end
 f:close()
 if not lines[1]:match("^%a:[\\/]") or not tonumber(lines[2]) or not tonumber(lines[3]) or lines[8]=="" then return end
 return {original=lines[1],base=tonumber(lines[2]),duration=tonumber(lines[3]),stem=lines[8],media=media}
end
-- SetMediaItemTake_Source does not schedule the waveform build. Prefer the
-- selected-item action, but the selection can change during separation.
local function peaks(changed)
 local selectedOnly=true
 for _,i in ipairs(changed) do
  if not r.IsMediaItemSelected(i) then selectedOnly=false break end
 end
 if #changed>0 then r.Main_OnCommandEx(selectedOnly and 40245 or 40047,0,proj) end
 r.UpdateArrange()
end
local function swap(info,original,first)
 local file=original and info.original or info.media
 local start=first and 0 or tv("D_STARTOFFS")+(original and info.base or -info.base)
 local finish=start+tv("D_PLAYRATE")*r.GetMediaItemInfo_Value(item,"D_LENGTH")
 if not original and (start< -0.00001 or finish>info.duration+0.001) then
  return alert("剪辑超出已分离的范围。请在原片上重新选择范围并分离。")
 end
 local src=r.PCM_Source_CreateFromFile(file)
 if not src then return alert("无法打开媒体，保留当前块。\n"..file) end
 if r.GetMediaSourceNumChannels(src)<1 or r.GetMediaSourceLength(src)<finish-0.05 or
    (not original and file:lower():match("%.mov$") and r.GetMediaSourceType(src,"")~="VIDEO") then
  r.PCM_Source_Destroy(src)
  return alert("媒体不能完整解码，保留当前块。\n"..file)
 end
 local old=r.GetMediaItemTake_Source(take)
 r.Undo_BeginBlock2(proj)
 local ok=r.SetMediaItemTake_Source(take,src)
 if ok then
  r.SetMediaItemTakeInfo_Value(take,"D_STARTOFFS",math.max(0,start))
  r.SetMediaItemInfo_Value(item,"B_LOOPSRC",0)
  tag(info.media)
  local label=(original and "原声" or "MSST · "..info.stem).." · 取样于 "..clock(original and start or info.base+start).." · "..name(info.original)
  r.GetSetMediaItemTakeInfo_String(take,"P_NAME",label,true)
  r.UpdateItemInProject(item)
  r.PCM_Source_Destroy(old)
 else r.PCM_Source_Destroy(src) end
 r.Undo_EndBlock2(proj,original and "MSST 切回原片" or "MSST 关联原片和分离音频",-1)
 if ok then peaks({item}) end
 if not ok then alert("替换失败，结果保存在 "..info.media) end
end
local function at(t)
 local x=t*tv("D_PLAYRATE")
 local count=r.GetTakeNumStretchMarkers(take)
 if count==0 then return tv("D_STARTOFFS")+x end
 local _,a,b=r.GetTakeStretchMarker(take,0)
 if x<=a then return b+x-a end
 for i=1,count-1 do
  local _,c,d=r.GetTakeStretchMarker(take,i)
  if x<=c and c>a then
   local u=(x-a)/(c-a)
   local slope=r.GetTakeStretchMarkerSlope(take,i-1)
   return b+(d-b)*u*(1+slope*(u-1))
  end
  a,b=c,d
 end
 return b+x-a
end
local video={mp4=true,m4v=true,mov=true,mkv=true,avi=true,webm=true,ts=true,mts=true,m2ts=true,wmv=true,flv=true,mpg=true,mpeg=true}
local function old(file)
 if not file:lower():match("[\\/]result%.wav$") then return end
 local info=read(file)
 if info and video[info.original:lower():match("%.([%w]+)$")] then return info end
end
local function menu(file)
 local info=read(file)
 local original=false
 if not info then
  info=read(tag() or "")
  if not info then return false end
  original=file:lower()==info.original:lower()
  if not original and name(file):lower()~=name(info.media):lower() then return false end
 end
 local legacy=not original and info.media:lower():match("%.wav$")
 if legacy and not old(file) then return false end
 local len=r.GetMediaItemInfo_Value(item,"D_LENGTH")
 local cur=r.GetCursorPositionEx(proj)-r.GetMediaItemInfo_Value(item,"D_POSITION")
 local base=original and 0 or info.base
 local range=clock(base+at(0)).." — "..clock(base+at(len))
 local cursor=(cur>=0 and cur<=len) and ("    光标 "..clock(base+at(cur))) or ""
 local x,y=r.GetMousePosition()
 gfx.init("MSST",1,1,0,x,y)
 gfx.x,gfx.y=0,0
 local opt=gfx.showmenu("原片 "..range..cursor.."   ·   查看路径|"..
  (original and "切回已分离音频" or "切回原片和原声").."|重新从原片分离…"..(legacy and "|给旧 WAV 补回画面（沿用当前声音）" or ""))
 gfx.quit()
 if opt==1 then alert(info.original.."\n\n原片区间  "..range.."\n"..cursor.."\n\n分离结果\n"..info.media)
 elseif opt==4 and legacy then return false,nil,nil,true
 elseif opt==2 or opt==3 then
  if r.GetTakeNumStretchMarkers(take)>0 then alert("已对齐的片段可以查原片时间和粘贴到 VEGAS。切换或重新分离请选对齐前的原句。")
  elseif opt==2 then swap(info,not original)
  else return false,info.original,base+at(0) end
 end
 return true
end
return {menu=menu,old=old,clock=clock,peaks=peaks,attach=function(path)
 local info=read(path)
 if not info then return alert("原片记录缺失，保留当前块。\n"..path) end
 swap(info,false,true)
end}
