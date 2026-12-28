-- Native transport audition with reversible solo/mute overrides.
local M={}
function M.new(r)
 local P={}
 function P.stop()
  local s=P.session; if not s then return end; P.session=nil
  local exists=false;for i=0,1000 do local p=r.EnumProjects(i,'');if not p then break end;if p==s.project then exists=true;break end end
  if not exists then return end
  if r.GetPlayStateEx(s.project)&4==0 then r.OnStopButtonEx(s.project) end
  for _,v in ipairs(s.changes) do
   if r.ValidatePtr2(s.project,v.ptr,v.kind) then
    local get=v.kind=='MediaItem*' and r.GetMediaItemInfo_Value or r.GetMediaTrackInfo_Value
    local set=v.kind=='MediaItem*' and r.SetMediaItemInfo_Value or r.SetMediaTrackInfo_Value
    if get(v.ptr,v.key)==v.temporary then set(v.ptr,v.key,v.original) end
   end
  end
  if r.GetSetRepeatEx(s.project,-1)==0 then r.GetSetRepeatEx(s.project,s.repeatMode) end
  r.UpdateArrange()
 end
 function P.play(project,item,a,b,outputTrack)
  P.stop()
  if r.EnumProjects(-1,'')~=project then error('请先切回已分析的工程。') end
  if r.GetPlayStateEx(project)~=0 then error('请先停止当前播放或录音，再开始切片试听。') end
  local s={project=project,finish=b,changes={},repeatMode=r.GetSetRepeatEx(project,-1)}; P.session=s
  local function set(ptr,kind,key,value)
   local get=kind=='MediaItem*' and r.GetMediaItemInfo_Value or r.GetMediaTrackInfo_Value
   local put=kind=='MediaItem*' and r.SetMediaItemInfo_Value or r.SetMediaTrackInfo_Value
   s.changes[#s.changes+1]={ptr=ptr,kind=kind,key=key,temporary=value,original=get(ptr,key)};put(ptr,key,value)
  end
  local ok,err=xpcall(function()
   if item then
    local track=r.GetMediaItemTrack(item)
    for i=0,r.CountTracks(project)-1 do local t=r.GetTrack(project,i);set(t,'MediaTrack*','I_SOLO',t==track and 2 or 0) end
    set(track,'MediaTrack*','B_MUTE',0)
    for i=0,r.CountTrackMediaItems(track)-1 do local it=r.GetTrackMediaItem(track,i);set(it,'MediaItem*','B_MUTE',it==item and 0 or 1) end
    if outputTrack then set(outputTrack,'MediaTrack*','B_MUTE',1) end
   end
   r.GetSetRepeatEx(project,0)
   r.SetEditCurPos2(project,a,true,false);r.OnPlayButtonEx(project)
  end,debug.traceback)
  if not ok then P.stop();error(err) end
 end
 function P.tick()
  local s=P.session
  if s and (r.EnumProjects(-1,'')~=s.project or r.GetPlayStateEx(s.project)&1==0 or r.GetPlayPositionEx(s.project)>=s.finish) then P.stop() end
 end
 return P
end
return M
