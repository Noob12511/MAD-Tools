-- @description RapGrid - 音MAD 音节切分与节奏编排
-- @version 2.6
local r=reaper
local dir=debug.getinfo(1,'S').source:match('^@(.+[\\/])')
local C=dofile(dir..'RapGrid_Core.lua')
local A=dofile(dir..'RapGrid_Phonetics.lua')
local preview=dofile(dir..'RapGrid_Preview.lua').new(r)
local S={anchors={},deleteHistory={},autoEnabled=true,restored={},auto={},removed={},natural=1,selected=1,sens=1.25,expected=0,weight=5,bars=0,phase=0,choice=1,status='选择一段干声 item，然后点击分析。',last=0}
local allowedGrid={[4]=true,[8]=true,[16]=true,[32]=true}
local savedGrid=tonumber(r.GetExtState('RapGrid','min_note'))
S.grid=allowedGrid[savedGrid] and savedGrid or 8
local function msg(s) S.status=s end
local function setgrid(value)
  local grid=tonumber(value) or tonumber(tostring(value):match('^1/(%d+)$'))
  if not allowedGrid[grid] then error('最短音符请选择 4、8、16、32，或 1/4、1/8、1/16、1/32。') end
  S.grid=grid; S.plans=nil
  r.SetExtState('RapGrid','min_note',tostring(grid),true)
  msg('最短音符已设为 1/'..grid..'；切点保留，请重新生成编排。')
end
local function iv(i,k) return r.GetMediaItemInfo_Value(i,k) end
local function tv(t,k) return r.GetMediaItemTakeInfo_Value(t,k) end
local function normalize(chunk)
  return chunk:gsub('\n%s*SEL [^\n]*',''):gsub('\n%s*MUTE [^\n]*',''):gsub('\n%s*IID [^\n]*','')
end
local function findtrack(guid)
  if not guid then return end
  for i=0,r.CountTracks(S.project)-1 do local tr=r.GetTrack(S.project,i); if r.GetTrackGUID(tr)==guid then return tr end end
end
local function sourcevalid()
  if not S.guid or r.EnumProjects(-1,'')~=S.project then return false end
  local found
  for i=0,r.CountMediaItems(S.project)-1 do
    local it=r.GetMediaItem(S.project,i);local _,guid=r.GetSetMediaItemInfo_String(it,'GUID','',false)
    if guid==S.guid then found=it;break end
  end
  if not found then return false end
  local ok,chunk=r.GetItemStateChunk(found,'',false)
  if not ok or normalize(chunk)~=S.signature then return false end
  S.item=found;S.take=r.GetActiveTake(found)
  return true
end
local function valid()
  if not sourcevalid() then return false end
  if S.applied and findtrack(S.applied) then S.invalid='上一方案仍在工程中，请先撤销应用。';return false end
  S.applied=nil;S.invalid=nil
  return true
end
local function tempokey()
 local out={tostring(r.Master_GetTempo())}
 for i=0,r.CountTempoTimeSigMarkers(S.project)-1 do
  local ok,t,m,b,bpm,num,den,linear=r.GetTempoTimeSigMarker(S.project,i)
  out[#out+1]=table.concat({t,m,b,bpm,num,den,tostring(linear)},':')
 end
 return table.concat(out,';')
end
local function focus()
 if not S.pos then return end
 local p=S.plans and S.plans[S.choice]
 local a=math.min(S.pos,p and p.times[1] or S.pos)
 local b=math.max(S.pos+S.dur,p and p.times[#p.times] or S.pos+S.dur)
 r.GetSet_ArrangeView2(S.project,true,0,0,math.max(0,a-.15),b+.15)
end
local function audition(index)
 if not sourcevalid() then error('原素材确实发生变化，请重新分析。') end
 if index then index=C.clamp(index,1,#S.cuts-1);S.selected=index end
 local a=index and S.cuts[index] or 0;local b=index and S.cuts[index+1] or S.dur
 preview.play(S.project,S.item,S.pos+a,S.pos+b,findtrack(S.applied))
end
local function playresult()
 if not S.applied or not findtrack(S.applied) then error('请先应用方案，再试听结果；撤销后仍可继续换方案。') end
 local p=S.appliedPlan
 preview.play(S.project,nil,p.times[1],p.times[#p.times])
end
local function nextplan()
 preview.stop()
 if not valid() then error(S.invalid or '原素材已改变，请重新分析。') end
 if S.plans then S.choice=S.choice%#S.plans+1;msg('候选已切换，可再次应用；音节切点和重音保留。') end
end

local function auto_ranges()
 local out={}
 if S.autoEnabled then
  for _,v in ipairs(S.auto or {}) do
   for _,f in ipairs(C.subtract(v.a,v.b,S.restored)) do out[#out+1]=f end
  end
 end
 return C.merge(out)
end
local function effective_ranges()
 local out=auto_ranges();for _,v in ipairs(S.removed) do out[#out+1]=v end;return out
end
local function refresh_auto()
 for i=1,#S.cuts-1 do if S.anchors[i]==nil then S.anchors[i]=false end end
 S.units=A.describe(S.cuts,S.e,S.p,.005,S.anchors)
 local raw=C.quiet(S.e,.005,S.dur)
 -- VAD is a phrase/speech-region detector, not a phoneme boundary detector.
 -- Snap partially retained speech regions outward to the acoustic unit, rather
 -- than cutting a vowel in half. Fully excluded units can still be removed.
 local speechUnits={}
 for _,u in ipairs(S.units) do
  local retained=0
  for _,f in ipairs(C.subtract(u.a,u.b,S.vadRemoved or {})) do retained=retained+f.b-f.a end
  if u.b>u.a and retained>=math.min(.025,(u.b-u.a)*.5) then speechUnits[#speechUnits+1]={a=u.a,b=u.b} end
 end
 local safeVad={}
 for _,v in ipairs(S.vadRemoved or {}) do
  for _,f in ipairs(C.subtract(v.a,v.b,speechUnits)) do safeVad[#safeVad+1]=f;raw[#raw+1]=f end
 end
 local protected={}
 for _,u in ipairs(S.units) do
  local retained=0
  for _,f in ipairs(C.subtract(u.anchor,u.vowelB,safeVad)) do retained=retained+f.b-f.a end
  if u.confidence=='voiced' and retained>=math.min(.025,(u.vowelB-u.anchor)*.5) then
   protected[#protected+1]={a=u.a,b=math.min(u.b,u.vowelB+.01)}
  end
 end
 S.auto={}
 for _,v in ipairs(raw) do for _,f in ipairs(C.subtract(v.a,v.b,protected)) do S.auto[#S.auto+1]=f end end
 for i,u in ipairs(S.units) do
  if u.a>S.cuts[i] then S.auto[#S.auto+1]={a=S.cuts[i],b=u.a} end
  if u.b<S.cuts[i+1] then S.auto[#S.auto+1]={a=u.b,b=S.cuts[i+1]} end
 end
 -- A VAD edge can leave a few milliseconds of a much longer rejected unit.
 -- Mark that automatic remnant too instead of assigning it a whole rhythmic slot.
 -- Restored/manual decisions are applied later and remain authoritative.
 for i,u in ipairs(S.units) do
  local kept=0
  for _,f in ipairs(C.subtract(u.a,u.b,S.auto)) do kept=kept+f.b-f.a end
  if kept>0 and kept<.025 and kept<(u.b-u.a)*.5 then
   S.auto[#S.auto+1]={a=S.cuts[i],b=S.cuts[i+1]}
  end
 end
end
local function move_anchor(i,value)
 if not S.units or not S.units[i] then return end
 local u=S.units[i];S.anchors[i]=C.clamp(value,u.a,math.max(u.a,u.b-.005))
 S.plans=nil;refresh_auto();msg('听感落点已调整；切分边界保留，请重新生成编排。')
end
local function edit_anchor()
 if not S.units or not S.units[S.selected] then error('请先分析并选择音节。') end
 local u=S.units[S.selected]
 local ok,value=r.GetUserInputs('音节 '..S.selected..' 听感落点',1,'相对原 item 起点（秒）',string.format('%.3f',u.anchor))
 if not ok then return end
 value=tonumber(value)
 if not value or value<u.a or value>=u.b then error('落点必须位于当前音节的完整发音范围内。') end
 move_anchor(S.selected,value)
end
local function clone_ranges(ranges)
 local out={};for i,v in ipairs(ranges) do out[i]={a=v.a,b=v.b} end;return out
end
local function remember_deletion()
 S.deleteHistory[#S.deleteHistory+1]={removed=clone_ranges(S.removed),restored=clone_ranges(S.restored)}
 if #S.deleteHistory>64 then table.remove(S.deleteHistory,1) end
end
local function move_boundary(i,value)
 local old=S.cuts[i];local left,right=S.cuts[i-1],S.cuts[i+1]
 local new=C.clamp(value,left+.025,right-.025)
 local function map(t)
  if t<=left or t>=right then return t end
  if t<=old then return left+(t-left)/(old-left)*(new-left) end
  return new+(t-old)/(right-old)*(right-new)
 end
 local function warp(ranges) for _,v in ipairs(ranges) do v.a=map(v.a);v.b=map(v.b) end end
 warp(S.removed);warp(S.restored)
 for _,v in ipairs(S.deleteHistory) do warp(v.removed);warp(v.restored) end
 if S.range then warp({S.range}) end
 S.cuts[i]=new;S.plans=nil;refresh_auto()
end
local function toggle_segment(t)
 preview.stop()
 if not valid() then error(S.invalid or '请先分析有效素材。') end
 remember_deletion()
 local hit=false;for i=#S.removed,1,-1 do local v=S.removed[i];if t>=v.a and t<v.b then table.remove(S.removed,i);hit=true end end
 if hit then
  for _,v in ipairs(auto_ranges()) do if t>=v.a and t<v.b then S.restored[#S.restored+1]={a=v.a,b=v.b} end end
  S.plans=nil;return
 end
 for _,v in ipairs(auto_ranges()) do if t>=v.a and t<v.b then
  S.restored[#S.restored+1]={a=v.a,b=v.b};S.plans=nil;return
 end end
 for i=1,#S.cuts-1 do if t>=S.cuts[i] and t<S.cuts[i+1] then
  S.removed[#S.removed+1]={a=S.cuts[i],b=S.cuts[i+1]};S.selected=i;S.range=nil;S.plans=nil;return
 end end
end
local function remove_range(a,b)
 preview.stop()
 if not valid() then error(S.invalid or '请先分析有效的原素材。') end
 a,b=math.min(a,b),math.max(a,b);a=C.clamp(a,0,S.dur);b=C.clamp(b,0,S.dur)
 if b-a<.001 then error('请至少选择 1ms 的区间。') end
 remember_deletion()
 S.removed[#S.removed+1]={a=a,b=b};S.plans=nil;S.autoSpans=nil
 msg(string.format('已标记删除 %.3f～%.3fs（相对原句）；红色区间将从输出中跳过，请重新编排。',a,b))
end
local function remove_selected()
 if not S.cuts then error('请先分析。') end
 local i=C.clamp(S.selected,1,#S.cuts-1);remove_range(S.cuts[i],S.cuts[i+1])
end
local function remove_selection()
 if not S.range then error('先按 Ctrl+Shift 在上方波形拖选，再点击“删除拖选”。') end
 remove_range(S.range.a,S.range.b)
end
local function undo_removal(clear)
 preview.stop()
 if clear then remember_deletion();S.removed={};S.restored={}
 else local previous=table.remove(S.deleteHistory);if previous then S.removed=previous.removed;S.restored=previous.restored end end
 S.plans=nil;S.autoSpans=nil;msg('删除标记已恢复，请重新生成编排。')
end
local function audition_range()
 if not S.range or not sourcevalid() then error('请先在有效原句上拖选区间。') end
 preview.play(S.project,S.item,S.pos+S.range.a,S.pos+S.range.b,findtrack(S.applied))
end

local function pitch(a,sr)
  local best,bestlag=0,0
  for lag=math.floor(sr/450),math.floor(sr/75),2 do
    local xy,xx,yy=0,0,0
    for j=1,#a-lag,2 do local x,y=a[j],a[j+lag]; xy=xy+x*y; xx=xx+x*x; yy=yy+y*y end
    local corr=xy/math.sqrt(xx*yy+1e-20)
    if corr>best then best,bestlag=corr,lag end
  end
  return best>0.65 and sr/bestlag or 0
end
local function analyze()
  preview.stop()
  if r.GetPlayState()~=0 then error('请停止播放后分析。') end
  if r.CountSelectedMediaItems(0)~=1 then error('请只选择一个语音 item。') end
  local item=r.GetSelectedMediaItem(0,0); local take=r.GetActiveTake(item)
  if not take or r.TakeIsMIDI(take) then error('需要一个音频 take。') end
  if r.CountTakes(item)~=1 or r.GetTakeNumStretchMarkers(take)>0 or r.CountTakeEnvelopes(take)>0 then error('当前版本需要单 take、无拉伸标记、无 take 包络的素材。请先在副本上渲染这些处理。') end
  if iv(item,'C_LOCK')~=0 then error('请先解除这个 item 的锁定。') end
  local dur=iv(item,'D_LENGTH'); if dur<0.12 or dur>30 then error('请选取 0.12～30 秒的一句话。') end
  local aa=r.CreateTakeAudioAccessor(take); if not aa then error('无法读取音频。') end
  local audioStart=r.GetAudioAccessorStartTime(aa)
  local pcm={};local e,p,features={},{},{}; local sr,hop=16000,80; local start=iv(item,'D_POSITION')
  local channels=math.min(2,r.GetMediaSourceNumChannels(r.GetMediaItemTake_Source(take)))
  if channels<1 then r.DestroyAudioAccessor(aa); error('音频源无法解码。') end
  local muted=iv(item,'B_MUTE')
  local ok,err=xpcall(function()
    if muted~=0 then r.SetMediaItemInfo_Value(item,'B_MUTE',0); r.AudioAccessorUpdate(aa) end
    local buf=r.new_array(640*channels)
    for f=0,math.ceil(dur/0.005)-1 do
      buf.clear(); local ret=r.GetAudioAccessorSamples(aa,sr,channels,audioStart+f*0.005,640,buf)
      if ret<0 then error('读取样本失败。') end
      local energy=0; local mono={}
      for j=1,640 do
        local x=buf[(j-1)*channels+1]; mono[j]=x
        if j<=hop then for ch=1,channels do energy=energy+buf[(j-1)*channels+ch]^2 end end
      end
      local raw={};for j=1,hop do raw[j]=string.pack('<f',mono[j]) end;pcm[#pcm+1]=table.concat(raw)
      e[f+1]=math.sqrt(energy/(hop*channels))
      p[f+1]=f%2==0 and pitch(mono,sr) or (p[f] or 0)
      local bands={}
      for k,freq in ipairs({180,300,450,650,900,1200,1500,1800}) do
        local coeff=2*math.cos(2*math.pi*freq/4000); local u,v=0,0
        for j=1,128 do
          local x=mono[(j-1)*4+1]*(.5-.5*math.cos(2*math.pi*(j-1)/127))
          local z=x+coeff*u-v; v=u; u=z
        end
        bands[k]=math.sqrt(math.max(0,u*u+v*v-coeff*u*v))
      end
      features[f+1]=bands
    end
  end,debug.traceback)
  if muted~=0 then r.SetMediaItemInfo_Value(item,'B_MUTE',muted) end
  r.DestroyAudioAccessor(aa); if not ok then error(err) end
  -- Pitch windows look ahead 40 ms: label their centre, not their left edge.
  local centred,coarse={},{};for i=1,#e do centred[i]=p[math.max(1,i-4)] or 0;coarse[i]=p[math.floor((i-1)/8)*8+1] or 0 end;p=centred
  -- Preserve the existing proposal detector's voicing cadence; detailed centred
  -- evidence is used by the new boundary review and perceptual anchors.
  local cuts,sm=C.detect(e,0.005,dur,S.sens,features,S.expected,coarse); if not cuts then error(sm) end
  if S.expected==0 then cuts=A.refine(cuts,e,p,.005,features) end
  S.anchors={}
  S.item,S.take,S.pos,S.dur,S.e,S.p,S.cuts,S.smooth=item,take,start,dur,e,p,cuts,sm
  S.project=r.EnumProjects(-1,''); _,S.chunk=r.GetItemStateChunk(item,'',false)
  S.signature=normalize(S.chunk); _,S.guid=r.GetSetMediaItemInfo_String(item,'GUID','',false); S.applied=nil;S.selected=1;S.deleteHistory={};S.removed={};S.restored={};S.range=nil;S.autoSpans=nil;S.plans=nil; focus()
  S.stress=C.stresses(cuts,e,0.005,p); for i,v in ipairs(S.stress) do S.stress[i]=math.min(.95,v) end; S.plans=nil
  S.vadRemoved={};S.vadStatus='能量检测（VAD 未配置）'
  local function findVAD()
   if not r.file_exists(dir..'RapGrid_VAD.py') then return end
   local function exists(f) return f and f~='' and r.file_exists(f) end
   local py,model=os.getenv('MAD_VAD_PYTHON'),os.getenv('MAD_VAD_MODEL')
   for _,cfg in ipairs({dir..'RapGrid_Local.lua',r.GetResourcePath()..'/Scripts/RapGrid/RapGrid_Local.lua'}) do
    local cf=io.open(cfg,'r')
    if cf then
     local t=cf:read('*a');cf:close()
     if not exists(py) then py=t:match([=[python%s*=%s*['"]([^'"]+)['"]]=]) end
     if not exists(model) then model=t:match([=[model%s*=%s*['"]([^'"]+)['"]]=]) end
    end
   end
   if not exists(model) then model=dir..'silero_vad.onnx' end
   if not exists(model) then model=(os.getenv('LOCALAPPDATA') or '')..'/VideoCaptioner/resource/bin/Faster-Whisper-XXL/_xxl_data/faster_whisper/assets/silero_vad.onnx' end
   if not exists(py) then py=dir..'venv/Scripts/python.exe' end
   if not exists(py) then
    for d in (os.getenv('PATH') or ''):gmatch('[^;]+') do
     if d:match('^%a:') and not d:lower():find('windowsapps') and exists(d..'/python.exe') then py=d..'/python.exe';break end
    end
   end
   if exists(py) and exists(model) then return {python=py,model=model} end
  end
  local config=findVAD()
  if config then
   local temp=(os.getenv('TEMP') or dir)..'/RapGrid_'..r.genGuid():gsub('%W','')..'.pcm';local file=io.open(temp,'wb')
   if file then
    file:write(table.concat(pcm));file:close()
    local function quote(v) return '"'..v:gsub('"','')..'"' end
    local result=r.ExecProcess(quote(config.python)..' '..quote(dir..'RapGrid_VAD.py')..' '..quote(temp)..' '..quote(config.model),5000)
    os.remove(temp)
    if result and result:find('OK') then
     local cursor=0;local count=0
     for aa,bb in result:gmatch('([%d.]+) ([%d.]+)') do
      local a,b=tonumber(aa),math.min(S.dur,tonumber(bb));count=count+1
      if a>cursor then S.vadRemoved[#S.vadRemoved+1]={a=cursor,b=a} end;cursor=b
     end
     if cursor<S.dur then S.vadRemoved[#S.vadRemoved+1]={a=cursor,b=S.dur} end
     if count==0 then
      -- No speech evidence is different from confirmed non-speech. In particular,
      -- do not leave only protected consonant islands after deleting every vowel.
      S.vadRemoved={};S.vadStatus='Silero 未检出语音：退回能量检测，请试听确认'
     else S.vadStatus='Silero 本地语音检测' end
    else S.vadStatus='VAD 失败/超时，已退回能量检测' end
   end
  end
  refresh_auto()
  msg('检测完成：'..(#cuts-1)..' 个候选音节；'..S.vadStatus..'。红色区间自动去除。')
end
local function plan()
  preview.stop()
  if not valid() then error(S.invalid or '原素材已变化，请重新分析。') end
  local q=r.TimeMap2_timeToQN(0,S.pos)
  local _,measure=r.TimeMap2_timeToBeats(0,S.pos)
  local _,mq,_,num,den=r.TimeMap_GetMeasureInfo(0,measure)
  if num~=4 or den~=4 then error('当前版本支持 4/4 拍。') end
  -- Snap output to the nearest actual bar line; never move the source item.
  local nextTime,nextQ=r.TimeMap_GetMeasureInfo(0,measure+1)
  local startTime=r.TimeMap2_QNToTime(0,mq)
  if nextTime-S.pos<S.pos-startTime then measure=measure+1; mq=nextQ end
  q=mq; S.outputMeasure=measure
  refresh_auto()
  S.autoSpans={};for i=1,#S.cuts-1 do S.autoSpans[i]={a=S.cuts[i],b=S.cuts[i+1]} end
  S.spans,S.planStress,S.planCuts=C.kept_groups(S.autoSpans,S.stress,effective_ranges())
  A.attach(S.spans,S.units)
  if #S.spans==0 then error('没有保留的发声，请恢复删除区间或关闭自动去除。') end
  local plans={}; local n=#S.spans
  local slotsPerBar=S.grid; local stepQN=4/S.grid
  if S.bars>0 and n>S.bars*slotsPerBar then error('音节数超过指定小节的 1/'..S.grid..' 网格容量，请增加小节数或选更短音符。') end
  local minbars=math.max(1,math.ceil(n/slotsPerBar)); local near=math.ceil((r.TimeMap2_timeToQN(0,S.pos+S.dur)-q)/4)
  local first=S.bars>0 and S.bars or minbars
  local last=S.bars>0 and S.bars or math.min(16,math.max(minbars+2,near+2))
  for bars=first,last do
    local times,accents={},{}
    for k=0,bars*slotsPerBar do
      times[k+1]=r.TimeMap2_QNToTime(0,q+k*stepQN)
      if math.abs(r.TimeMap2_timeToQN(0,times[k+1])-(q+k*stepQN))>1e-6 then
        error('目标范围包含截断小节或拍号重置，无法建立均匀网格；请换到完整的 4/4 小节范围。')
      end
      local _,m=r.TimeMap2_timeToBeats(0,times[k+1]+1e-7)
      local _,mstart,_,nn,dd=r.TimeMap_GetMeasureInfo(0,m)
      if nn~=4 or dd~=4 then error('目标范围跨越了非 4/4 拍号。') end
      local phase=(q+k*stepQN-mstart-S.phase)%2
      accents[k+1]=(phase<0.01 or phase>1.99) and 1 or (math.abs(phase-1)<0.01 and 0.35 or 0)
      if S.guide and S.guideProject==S.project then
        for _,hit in ipairs(S.guide) do
          if math.abs(hit-times[k+1])<0.055 then accents[k+1]=1 end
        end
      end
    end
    local seen={}
    for _,factor in ipairs({1,0.5,1.8}) do
      local out=C.solve(S.planCuts,S.planStress,times,accents,S.weight*factor,S.spans,3*slotsPerBar,S.natural)
      local layout,penalty,uncertain
      if out then layout,penalty,uncertain=A.layout(out,S.spans) end
      if out and layout then
        out.layout=layout;out.uncertain=uncertain;out.score=out.score+penalty
        local key=table.concat(out.slots,',')
        if not seen[key] then
          seen[key]=true
          -- Rank alternatives using the same requested stress weight.
          local correction=0
          for i=1,n do correction=correction+(S.planStress[i] or 0)*(1-accents[out.slots[i]+1])*S.weight*(1-factor) end
          out.score=out.score+correction/n
          out.bars=bars; out.grid=S.grid; plans[#plans+1]=out
        end
      end
    end
  end
  table.sort(plans,function(a,b) return a.score<b.score end)
  if #plans==0 then error('没有满足辅音保护/元音伸缩限制的方案。请增加目标小节、改用更细网格，或校正音节落点。') end
  S.plans=plans; S.choice=1; S.tempo=tempokey(); msg('已生成 '..#plans..' 个候选。点击“下一方案”比较；应用后可直接试听、撤销。')
end
local function apply()
  preview.stop()
  if not valid() then error(S.invalid or '原素材已变化，请重新分析。') end
  local plan=S.plans and S.plans[S.choice]; if not plan then error('请先生成编排。') end
  if r.GetPlayState()~=0 then error('请停止播放后应用。') end
  if S.tempo~=tempokey() then error('速度图已变化，请重新生成编排（无需重新分析音频）。') end
  local sourceTrack=r.GetMediaItemTrack(S.item); local tridx=r.GetMediaTrackInfo_Value(sourceTrack,'IP_TRACKNUMBER')
  local pieces={}; local track
  r.Undo_BeginBlock2(0); r.PreventUIRefresh(1)
  local ok,err=xpcall(function()
    r.InsertTrackAtIndex(tridx,true); track=r.GetTrack(0,tridx)
    r.GetSetMediaTrackInfo_String(track,'P_NAME','RapGrid · '..plan.bars..' bars',true)
    -- New track sends to the original track, retaining its FX and folder routing.
    r.SetMediaTrackInfo_Value(track,'B_MAINSEND',0)
    local send=r.CreateTrackSend(track,sourceTrack); if send<0 then error('无法创建回送路由。') end
    local chunk=S.chunk:gsub('\n%s*IGUID [^\n]+',''):gsub('\n%s*GUID [^\n]+','')
    local originalRate=tv(S.take,'D_PLAYRATE');local originalOffset=tv(S.take,'D_STARTOFFS')
    for i,span in ipairs(S.spans) do
      local layout=plan.layout[i]
      local consumed=0
      for j,fragment in ipairs(span.fragments) do
        local from=consumed;consumed=consumed+fragment.b-fragment.a
        local da,db=A.map(layout.nodes,from),A.map(layout.nodes,consumed)
        local a,b=layout.a+da,layout.a+db
        local piece=r.AddMediaItemToTrack(track)
        if not r.SetItemStateChunk(piece,chunk,false) then error('无法复制音节片段。') end
        pieces[#pieces+1]=piece
        local take=r.GetActiveTake(piece)
        r.SetMediaItemInfo_Value(piece,'C_LOCK',0)
        r.SetMediaItemTakeInfo_Value(take,'D_STARTOFFS',originalOffset+fragment.a*originalRate)
        r.SetMediaItemInfo_Value(piece,'B_LOOPSRC',0)
        r.SetMediaItemTakeInfo_Value(take,'D_PLAYRATE',1)
        r.SetMediaItemTakeInfo_Value(take,'B_PPITCH',1)
        r.SetMediaItemInfo_Value(piece,'D_POSITION',a);r.SetMediaItemInfo_Value(piece,'D_LENGTH',b-a)
        local nodes={{src=from,dst=da}}
        for _,node in ipairs(layout.nodes) do if node.src>from+1e-8 and node.src<consumed-1e-8 then nodes[#nodes+1]=node end end
        nodes[#nodes+1]={src=consumed,dst=db}
        for _,node in ipairs(nodes) do
          local source=originalOffset+(fragment.a+node.src-from)*originalRate
          if r.SetTakeStretchMarker(take,-1,node.dst-da,source)<0 then error('写入局部伸缩标记失败。') end
        end
        local anchorHere=span.anchor>=from and span.anchor<consumed
        r.SetMediaItemInfo_Value(piece,'D_SNAPOFFSET',anchorHere and layout.anchor-a or 0)
        if anchorHere and r.SetTakeMarker then r.SetTakeMarker(take,-1,'听感落点',originalOffset+(fragment.a+span.anchor-from)*originalRate,r.ColorToNative(85,210,255)|0x1000000) end
        r.SetMediaItemInfo_Value(piece,'C_BEATATTACHMODE',0)
        r.SetMediaItemInfo_Value(piece,'D_FADEINLEN',math.min(.001,(b-a)*.005))
        r.SetMediaItemInfo_Value(piece,'D_FADEOUTLEN',math.min(.002,(b-a)*.01))
        r.SetMediaItemInfo_Value(piece,'D_FADEINLEN_AUTO',-1);r.SetMediaItemInfo_Value(piece,'D_FADEOUTLEN_AUTO',-1)
        r.SetMediaItemInfo_Value(piece,'B_MUTE',0);r.SetMediaItemInfo_Value(piece,'I_GROUPID',0)
        r.SetMediaItemInfo_Value(piece,'I_CUSTOMCOLOR',r.ColorToNative((S.planStress[i] or 0)>.6 and 242 or 65,160,130)|0x1000000)
        r.GetSetMediaItemTakeInfo_String(take,'P_NAME',string.format('RG %02d.%d%s | %s',span.sourceIndex,j,(S.planStress[i] or 0)>.6 and ' *' or '',layout.mode=='vowel' and '元音伸缩' or '待确认/保留音头'),true)
      end
    end
    local actualStart=iv(pieces[1],'D_POSITION')
    local last=pieces[#pieces]; local actualEnd=iv(last,'D_POSITION')+iv(last,'D_LENGTH')
    if math.abs(actualStart-plan.times[1])>1e-7 or math.abs(actualEnd-plan.times[#plan.times])>1e-7 then error('整小节边界校验失败。') end
    for i=2,#pieces do
      if math.abs(iv(pieces[i],'D_POSITION')-iv(pieces[i-1],'D_POSITION')-iv(pieces[i-1],'D_LENGTH'))>1e-7 then error('检测到 item 间隙。') end
    end
    r.GetSet_LoopTimeRange2(0,true,false,actualStart,actualEnd,false)
    r.SetMediaItemInfo_Value(S.item,'B_MUTE',1)
    r.SelectAllMediaItems(0,false)
    for _,piece in ipairs(pieces) do r.SetMediaItemSelected(piece,true) end
  end,debug.traceback)
  if not ok and track then r.DeleteTrack(track) end
  r.PreventUIRefresh(-1); r.TrackList_AdjustWindows(false); r.UpdateArrange()
  r.Undo_EndBlock2(0,'RapGrid: 独立音节编排（保留静音原句）',-1)
  if not ok then error(err) end
  S.applied=r.GetTrackGUID(track);S.appliedPlan=plan; msg('已生成 '..#pieces..' 个独立 item，原句已静音保留。Ctrl+Z 可整体撤销。')
end
local function safe(fn) local ok,err=xpcall(fn,debug.traceback); if not ok then msg(tostring(err):match('^[^\n]+')); r.ShowConsoleMsg(tostring(err)..'\n') end end
local function settings()
  local ok,s=r.GetUserInputs('RapGrid 设置',7,'检测灵敏度 0.5~2,重音权重 0~8,目标小节 0=自动 / 1~16,强拍位置 0=1和3拍 / 1=2和4拍,音节数 0自动 / 1~128辅助细分,最短音符 4或8或16或32,保留原节奏 0~3 默认1',table.concat({S.sens,S.weight,S.bars,S.phase,S.expected,S.grid,S.natural},','))
  if not ok then return end
  local a,b,c,d,e,f,g=s:match('^([^,]+),([^,]+),([^,]+),([^,]+),([^,]+),([^,]+),([^,]+)$'); a,b,c,d,e=tonumber(a),tonumber(b),tonumber(c),tonumber(d),tonumber(e)
  if not e or e<0 or e>128 or e%1~=0 or not a or not b or not c or not d or a<0.5 or a>2 or b<0 or b>8 or c<0 or c>16 or c%1~=0 or (d~=0 and d~=1) then error('设置值无效。') end
  local grid=tonumber(f) or tonumber(tostring(f):match('^1/(%d+)$'))
  if not allowedGrid[grid] then error('最短音符只支持 4、8、16、32（也可填 1/16 等）。') end
  g=tonumber(g);if not g or g<0 or g>3 then error('保留原节奏请填 0～3。') end
  S.natural=g;setgrid(grid)
  local changed=a~=S.sens or e~=S.expected; S.expected=e; S.sens,S.weight,S.bars,S.phase=a,b,c,d; S.plans=nil
  msg(changed and '检测设置已更新，请重新分析。' or '设置已更新，请重新编排。')
end
local function importcuts()
  if not S.cuts then error('请先分析。') end
  local vals={}; for _,t in ipairs(S.cuts) do vals[#vals+1]=string.format('%.3f',t) end
  local ok,s=r.GetUserInputs('精确切点：相对 item 起点秒数，含 0 和终点',1,'切点（空格分隔）',table.concat(vals,' '))
  if not ok then return end
  local c={}; for v in s:gmatch('%S+') do local n=tonumber(v); if not n then error('时间必须为数字。') end; c[#c+1]=n end
  if #c<2 or #c>129 or math.abs(c[1])>0.001 or math.abs(c[#c]-S.dur)>0.01 then error('需包含 0 和原 item 终点，最多 128 音节。') end
  c[1]=0; c[#c]=S.dur
  for i=2,#c do if c[i]-c[i-1]<0.025 then error('切点必须递增，至少相隔 25ms。') end end
  S.cuts=c; S.anchors={};refresh_auto(); S.stress=C.stresses(c,S.e,0.005,S.p); for i,v in ipairs(S.stress) do S.stress[i]=math.min(.95,v) end; S.plans=nil
end
local function guide()
  local hits={}
  for i=0,r.CountSelectedMediaItems(0)-1 do
    local item=r.GetSelectedMediaItem(0,i)
    hits[#hits+1]=iv(item,'D_POSITION')+iv(item,'D_SNAPOFFSET')
  end
  S.guide=#hits>0 and hits or nil; S.guideProject=r.EnumProjects(-1,''); S.plans=nil
  msg(#hits>0 and ('已记录 '..#hits..' 个鼓点 item 起点；现在选择语音并分析。') or '已清除额外鼓点。')
end
if RAPGRID_TEST then return {state=S,analyze=analyze,plan=plan,apply=apply,valid=valid,setgrid=setgrid,nextplan=nextplan,preview=preview,audition=audition,playresult=playresult,focus=focus,remove_range=remove_range,remove_selected=remove_selected,undo_removal=undo_removal,toggle_segment=toggle_segment,effective_ranges=effective_ranges,move_boundary=move_boundary,move_anchor=move_anchor,refresh_auto=refresh_auto} end
r.atexit(preview.stop)
gfx.ext_retina=1
gfx.init('RapGrid | 音MAD rap 辅助',1040,710,0)
local nativegfx=gfx
local scale=math.max(1,gfx.ext_retina or 1)
if scale>1 then gfx.init('',1040*scale,710*scale,0) end
local gfx=setmetatable({}, {
  __index=function(_,key)
    if key=='w' or key=='h' or key=='mouse_x' or key=='mouse_y' or key=='x' or key=='y' then return nativegfx[key]/scale end
    if key=='rect' or key=='line' then return function(a,b,c,d,...) return nativegfx[key](a*scale,b*scale,c*scale,d*scale,...) end end
    if key=='setfont' then return function(i,font,size,...) return nativegfx.setfont(i,font,size*scale,...) end end
    return nativegfx[key]
  end,
  __newindex=function(_,key,v) nativegfx[key]=(key=='x' or key=='y') and v*scale or v end
})
gfx.setfont(1,'Microsoft YaHei',17)
local function text(x,y,s,color) gfx.set(table.unpack(color or {0.86,0.9,0.95})); gfx.x=x; gfx.y=y; gfx.drawstr(s) end
local function button(x,w,label,fn,clicked,y)
  y=y or 48
  local hover=gfx.mouse_x>=x and gfx.mouse_x<=x+w and gfx.mouse_y>=y and gfx.mouse_y<=y+34
  gfx.set(hover and 0.22 or 0.14,0.25,0.32); gfx.rect(x,y,w,34); text(x+9,y+7,label)
  if hover and clicked then safe(fn) end
end
local function loop()
  preview.tick()
  local ch=gfx.getchar(); if ch<0 or ch==27 then preview.stop();gfx.quit(); return end
  if ch==32 then safe(function() if preview.session then preview.stop() else audition(S.selected) end end) end
  if ch==6579564 or ch==127 then safe(function() if S.range and S.range.b-S.range.a>=.001 then remove_selection() else remove_selected() end end) end
  if ch==26 and r.GetPlayState()==0 then
   if S.applied and findtrack(S.applied) then r.Undo_DoUndo2(0)
   elseif #S.deleteHistory>0 then safe(function()undo_removal(false)end) else r.Undo_DoUndo2(0) end
  end
  gfx.set(0.055,0.075,0.105); gfx.rect(0,0,gfx.w,gfx.h)
  local cap=gfx.mouse_cap; local click=cap&1==1 and S.last&1==0; local right=cap&2==2 and S.last&2==0
  text(18,13,'RapGrid 2.6   /   完整发音范围 · 听感落点 · 保护辅音')
  button(18,105,'分析选中项',analyze,click); button(133,80,'设置',settings,click)
  button(223,100,'精确切点',importcuts,click); button(333,100,'生成编排',plan,click)
  button(443,100,'下一方案',nextplan,click)
  button(553,130,'应用为独立块',apply,click)
  button(693,120,'记录鼓点',guide,click)
  button(823,170,'最短 1/'..S.grid,function() setgrid(S.grid==32 and 4 or S.grid*2) end,click)
  text(18,94,'蓝点可拖动=听感落点｜绿线=切点｜Ctrl+右键删/恢复｜Shift补切｜右键删切｜Alt重音')
  local x0,w,y0,h=24,math.max(200,gfx.w-48),150,150
  local va,vb=0,1
  if S.project and r.EnumProjects(-1,'')==S.project then va,vb=r.GetSet_ArrangeView2(S.project,false,0,0,0,0) end
  if vb<=va then vb=va+1 end
  local function tx(t)return x0+(t-va)/(vb-va)*w end
  local function xt(x)return va+(x-x0)/w*(vb-va) end
  if S.cuts and r.EnumProjects(-1,'')==S.project then
    local q0=r.TimeMap2_timeToQN(S.project,va);local q1=r.TimeMap2_timeToQN(S.project,vb)
    local stride=math.max(1,math.ceil((q1-q0)/12))
    for q=math.ceil(q0/stride)*stride,q1,stride do
      local t=r.TimeMap2_QNToTime(S.project,q);local x=tx(t)
      local beat,measure=r.TimeMap2_timeToBeats(S.project,t+1e-7)
      gfx.set(.28,.34,.42);gfx.line(x,122,x,300)
      text(x+2,122,string.format('%d.%d / %.2fs',measure+1,math.floor(beat)+1,t))
    end
    if click and gfx.mouse_y>=118 and gfx.mouse_y<150 and gfx.mouse_x>=x0 and gfx.mouse_x<=x0+w then r.SetEditCurPos2(S.project,xt(gfx.mouse_x),true,false) end
    if gfx.mouse_wheel~=0 and gfx.mouse_y>=118 and gfx.mouse_y<=440 then
      local delta=gfx.mouse_wheel;gfx.mouse_wheel=0
      if cap&8==8 then local shift=-(vb-va)*delta/120*.1;r.GetSet_ArrangeView2(S.project,true,0,0,math.max(0,va+shift),math.max(vb-va,vb+shift))
      else local anchor=xt(gfx.mouse_x);local f=delta>0 and .8 or 1.25;local a=math.max(0,anchor-(anchor-va)*f);r.GetSet_ArrangeView2(S.project,true,0,0,a,a+math.max(.1,(vb-va)*f)) end
    end
    local peak=1e-9; for _,v in ipairs(S.e) do peak=math.max(peak,v) end
    for px=0,w do
      local idx=math.floor((xt(x0+px)-S.pos)/.005)+1; local v=(S.e[idx] or 0)/peak*h*0.45
      gfx.set(0.22,0.55,0.65); gfx.line(x0+px,y0+h/2-v,x0+px,y0+h/2+v)
    end
    local nearest,dist=nil,9
    for i=2,#S.cuts-1 do local dx=math.abs(gfx.mouse_x-(tx(S.pos+S.cuts[i]))); if dx<dist then nearest,dist=i,dx end end
    if gfx.mouse_y>=y0 and gfx.mouse_y<=y0+h and gfx.mouse_x>=x0 and gfx.mouse_x<=x0+w then
      local t=C.clamp(xt(gfx.mouse_x)-S.pos,0,S.dur)
      if click then
        local anchorHit
        if gfx.mouse_y>=y0+h-28 then
          local best=12
          for i,u in ipairs(S.units or {}) do local d=math.abs(gfx.mouse_x-tx(S.pos+u.anchor));if d<best then anchorHit=i;best=d end end
          if not anchorHit then for i,u in ipairs(S.units or {}) do if t>=u.a and t<u.b then anchorHit=i;break end end end
        end
        if anchorHit and cap&28==0 then S.anchorDrag=anchorHit;S.selected=anchorHit;S.drag=nil
        elseif cap&12==12 then S.rangeAnchor=t;S.range={a=t,b=t};S.drag=nil
        elseif cap&8==8 then
          local idx=2; while idx<=#S.cuts and S.cuts[idx]<t do idx=idx+1 end
          if idx<=#S.cuts and t-S.cuts[idx-1]>0.025 and S.cuts[idx]-t>0.025 then table.insert(S.cuts,idx,t); table.insert(S.stress,idx,0);table.insert(S.anchors,idx,false);S.anchors[idx-1]=false;refresh_auto(); S.plans=nil end
        elseif nearest then S.drag=nearest
        else for i=1,#S.cuts-1 do if t>=S.cuts[i] and t<S.cuts[i+1] then
          S.selected=i;S.range=nil
          if cap&16==16 then S.stress[i]=(S.stress[i] or 0)>.6 and 0 or 1;S.plans=nil
          elseif cap&4==4 or (S.clickIndex==i and r.time_precise()-(S.clickTime or 0)<.35) then safe(function()audition(i)end)
          else r.SetEditCurPos2(S.project,S.pos+S.cuts[i],true,false) end
          S.clickIndex=i;S.clickTime=r.time_precise();break end end end
      end
      if right and cap&4==4 then safe(function()toggle_segment(t)end)
      elseif right and nearest then table.remove(S.cuts,nearest); table.remove(S.stress,nearest);table.remove(S.anchors,nearest);S.anchors[nearest-1]=false;refresh_auto(); S.plans=nil end
    end
    if S.rangeAnchor then
      local t=C.clamp(xt(gfx.mouse_x)-S.pos,0,S.dur)
      S.range={a=math.min(S.rangeAnchor,t),b=math.max(S.rangeAnchor,t)}
      if cap&1==0 then S.rangeAnchor=nil end
    end
    if S.anchorDrag and cap&1==1 then move_anchor(S.anchorDrag,xt(gfx.mouse_x)-S.pos) else S.anchorDrag=nil end
    if S.drag and cap&1==1 then local i=S.drag; move_boundary(i,xt(gfx.mouse_x)-S.pos) else S.drag=nil end
    for i=1,#S.cuts-1 do
      local a=tx(S.pos+S.cuts[i]); local strong=(S.stress[i] or 0)>0.6
      if i==S.selected then local left,right=math.max(x0,a),math.min(x0+w,tx(S.pos+S.cuts[i+1]));if right>left then gfx.set(.3,.8,1,.18);gfx.rect(left,y0,right-left,h) end end
      gfx.set(strong and 1 or 0.35,strong and 0.64 or 0.8,0.45); if a>=x0 and a<=x0+w then gfx.line(a,y0,a,y0+h) end
      if a>=x0 and a<=x0+w-15 then text(a+3,y0+2,tostring(i)..(strong and '*' or ''),strong and {1,0.7,0.36} or nil) end
    end
    for _,v in ipairs(C.merge(effective_ranges())) do
      local a,b=math.max(x0,tx(S.pos+v.a)),math.min(x0+w,tx(S.pos+v.b))
      if b>a then gfx.set(1,.15,.2,.40);gfx.rect(a,y0,b-a,h) end
    end
    for i,u in ipairs(S.units or {}) do
      local a,b=math.max(x0,tx(S.pos+u.a)),math.min(x0+w,tx(S.pos+u.b))
      if b>a then
        gfx.set(.35,.8,.55);gfx.line(a,296,b,296);gfx.line(a,292,a,300);gfx.line(b,292,b,300)
        if u.confidence=='voiced' then local x,y=math.max(x0,tx(S.pos+u.vowelA)),math.min(x0+w,tx(S.pos+u.vowelB));if y>x then gfx.set(.28,.55,1,.45);gfx.rect(x,279,y-x,5) end end
      end
      local x=tx(S.pos+u.anchor)
      if x>=x0 and x<=x0+w then
        gfx.set(.3,.8,1);gfx.line(x,174,x,291);gfx.rect(x-4,285,8,8)
        if u.confidence=='uncertain' and x<x0+w-15 then text(x+3,257,'?',{.5,.8,1}) end
      end
    end
    if S.range then
      local a,b=math.max(x0,tx(S.pos+S.range.a)),math.min(x0+w,tx(S.pos+S.range.b))
      if b>a then gfx.set(.7,.45,1,.25);gfx.rect(a,y0,b-a,h) end
    end
    text(18,307,string.format('%d 个候选 | 原长 %.3fs | 重音权重 %.1f | 强拍 %s | 红色=将删除（自动/手动统一）',#S.cuts-1,S.dur,S.weight,S.phase==0 and '1 / 3' or '2 / 4'))
  end
  local p=S.plans and S.plans[S.choice]
  if p then
    text(18,325,string.format('方案 %d/%d · %d 小节 · %.3fs · 小节 %d → %d · 最短 1/%d · 待确认 %d',S.choice,#S.plans,p.bars,p.times[#p.times]-p.times[1],S.outputMeasure+1,S.outputMeasure+p.bars+1,p.grid,p.uncertain))
    local K=#p.times-1
    for i=1,#p.slots-1 do
      local v=p.layout[i];local a=math.max(x0,tx(v.a));local b=math.min(x0+w,tx(v.b));local width=b-a
      gfx.set((S.planStress[i] or 0)>0.6 and 0.75 or 0.14,0.46,0.43); if width>2 then gfx.rect(a+1,365,width-2,50) end
      if width>16 then text(a+4,380,tostring(S.spans[i].sourceIndex)) end
      local ax=tx(v.anchor);if ax>=x0 and ax<=x0+w then gfx.set(.3,.8,1);gfx.line(ax,362,ax,417) end
    end
    for k=0,K do if k%(p.grid/2)==0 then gfx.set(0.8,0.8,0.8); local x=tx(p.times[k+1]);if x>=x0 and x<=x0+w then gfx.line(x,358,x,420) end end end
  end
  if S.project and r.EnumProjects(-1,'')==S.project then
    local cursor=r.GetPlayState()&1==1 and r.GetPlayPosition() or r.GetCursorPosition()
    local x=tx(cursor);if x>=x0 and x<=x0+w then gfx.set(1,.85,.25);gfx.line(x,118,x,430) end
  end
  button(18,130,'试听选中音节',function()audition(S.selected)end,click,485)
  button(158,110,'试听原句',function()audition()end,click,485)
  button(278,110,'试听已应用',playresult,click,485)
  button(398,80,'停止',preview.stop,click,485)
  button(488,130,'聚焦原句/结果',focus,click,485)
  button(18,130,'删选中音节',remove_selected,click,530)
  button(158,130,'删除拖选',remove_selection,click,530)
  button(298,120,'撤回删/恢复',function()undo_removal(false)end,click,530)
  button(428,120,'清空删除',function()undo_removal(true)end,click,530)
  button(558,120,'试听拖选',audition_range,click,530)
  button(688,190,S.autoEnabled and '自动去除：开' or '自动去除：关',function() S.autoEnabled=not S.autoEnabled;S.plans=nil end,click,530)
  text(18,577,S.range and string.format('拖选 %.3f～%.3fs | 删除标记 %d 个 | 原声试听仍包含被标记的区间。',S.range.a,S.range.b,#S.removed) or ('删除标记 '..#S.removed..' 个；改完删除标记后，请重新生成编排。'))
  if S.units and S.units[S.selected] then local u=S.units[S.selected];text(18,463,string.format('音节 %d 范围 %.3f–%.3fs | 落点 %.3fs | %s%s',S.selected,u.a,u.b,u.anchor,u.confidence=='voiced' and '元音区已估计' or '低置信度：请试听确认',u.manual and ' / 手动落点' or '')) end
  button(628,150,'重置选中落点',function()S.anchors[S.selected]=false;S.plans=nil;if S.cuts then refresh_auto() end end,click,485)
  button(788,130,'精确落点',edit_anchor,click,485)
  text(18,607,'时间轴与 REAPER 共用可见范围和播放头；滚轮缩放，Shift+滚轮平移。')
  text(18,635,'蓝色短条=可伸缩元音估计；首音辅音保留在小节内，首落点可能晚于小节线。')
  text(18,444,S.status,{1,0.79,0.42})
  text(18,665,'离线声学估计，非文字/音素识别；低置信度保留音头并标注待确认。输出仍为独立 item。',{0.58,0.65,0.72})
  S.last=cap; gfx.update(); r.defer(loop)
end
loop()
