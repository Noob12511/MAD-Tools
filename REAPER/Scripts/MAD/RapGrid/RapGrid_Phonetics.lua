-- Acoustic proposals, not phoneme transcription. All times are item-relative seconds.
local M={}
local function clamp(x,a,b)return math.max(a,math.min(b,x))end
local function voiced(p,i)
 if not p then return false end
 local n=0;for k=i,i+4 do if (p[k] or 0)>0 then n=n+1 end end
 return n>=4
end
-- Attach an unvoiced lead-in to its following nucleus, never to the previous vowel.
-- Only run on automatic cuts. Manual splits and explicit counts are authoritative.
function M.refine(cuts,e,p,dt,features)
 local out={};for i,v in ipairs(cuts) do out[i]=v end
 -- An energy ripple within a sustained vowel is not a second syllable. Require
 -- agreement from voicing, spectrum and energy; connected vowel changes remain.
 if features then
  local k=2
  while k<#out do
   local j=math.floor(out[k]/dt)+1;local d=math.max(1,math.floor(.025/dt))
   local f1,f2=features[math.max(1,j-d)],features[math.min(#features,j+d)]
   local xy,xx,yy=0,0,0
   for b=1,#f1 do xy=xy+f1[b]*f2[b];xx=xx+f1[b]^2;yy=yy+f2[b]^2 end
   local novelty=1-xy/math.sqrt(xx*yy+1e-20)
   local energy=math.max(e[math.max(1,j-d)] or 0,e[math.min(#e,j+d)] or 0)
   local lo=math.huge;for h=math.max(1,j-2),math.min(#e,j+2) do lo=math.min(lo,e[h]) end
   if out[k+1]-out[k-1]<.5 and voiced(p,j-d) and voiced(p,j) and voiced(p,j+d)
      and novelty<.10 and lo>energy*.65 then table.remove(out,k) else k=k+1 end
  end
 end
 local i=2
 while i<#out do
  local a,t,b=out[i-1],out[i],out[i+1]
  local j=math.floor(t/dt)+1;local after=false
  for k=j,math.min(#e,math.floor(math.min(b,t+.065)/dt)) do if voiced(p,k) then after=true;break end end
  local lastVoice=nil
  for k=math.floor(a/dt)+1,j-2 do if voiced(p,k) then lastVoice=(k-1)*dt end end
  local unvoiced=(not lastVoice) or t-lastVoice>.025
  if after and unvoiced and not lastVoice and t-a<=.28 then
   table.remove(out,i)
  elseif after and lastVoice and t-lastVoice>=.035 and t-lastVoice<=.18 then
   -- Transition after the previous nucleus is a safer place than the next vowel.
   local boundary=lastVoice+.015
   if boundary>a+.04 and b-boundary>.04 then out[i]=boundary end
   i=i+1
  else i=i+1 end
 end
 return out
end
function M.describe(cuts,e,p,dt,overrides)
 local units={}
 for i=1,#cuts-1 do
  local left,right=cuts[i],cuts[i+1]
  local ia=math.floor(left/dt)+1;local ib=math.min(#e,math.ceil(right/dt));local peak=0
  for k=ia,ib do peak=math.max(peak,e[k] or 0) end
  -- Per-unit, conservative trimming retains weak fricatives before a loud vowel.
  local threshold=math.max(1e-7,peak*.003)
  while ia<=ib and (e[ia] or 0)<threshold do ia=ia+1 end
  while ib>=ia and (e[ib] or 0)<threshold do ib=ib-1 end
  local a=ia<=ib and math.max(left,(ia-1)*dt-.005) or left
  local b=ia<=ib and math.min(right,ib*dt+.005) or left
  local first,last
  for k=ia,ib-4 do
   if voiced(p,k) and (e[k] or 0)>peak*.025 then first=k;break end
  end
  if first then
   last=first
   local misses=0
   for k=first,ib do
    if (p[k] or 0)>0 and (e[k] or 0)>peak*.015 then last=k;misses=0 else misses=misses+1 end
    if misses>3 then break end
   end
  end
  local anchor=first and clamp((first-1)*dt,a,b) or a
  local detectedAnchor=anchor
  local manual=overrides and overrides[i]
  if manual then anchor=clamp(manual,a,math.max(a,b-.005)) end
  local vs=math.min(b,math.max(detectedAnchor,anchor)+.01)
  local ve=last and math.min(b-.01,last*dt-.01) or vs
  local reliable=first~=nil and ve-vs>=.03 and anchor-a<=.25
  if not reliable then vs,ve=anchor,b end
  units[i]={a=a,b=b,anchor=anchor,vowelA=vs,vowelB=math.max(vs,ve),
   confidence=reliable and 'voiced' or 'uncertain',manual=manual and true or false}
 end
 return units
end
-- Convert source time into retained (gap-free) coordinates after deletions.
local function compact(g,t)
 local n=0
 for _,f in ipairs(g.fragments) do
  if t<f.a then return n,false end
  if t<=f.b then return n+t-f.a,true end
  n=n+f.b-f.a
 end
 return n,false
end
function M.attach(groups,units)
 for _,g in ipairs(groups) do
  local u=units[g.sourceIndex]
  local anchor,kept=compact(g,u.anchor)
  g.anchor=clamp(anchor,0,math.max(0,g.duration-.001))
  local va=compact(g,u.vowelA);local vb=compact(g,u.vowelB)
  g.vowelA=math.max(g.anchor,va)
  g.vowelB=math.max(g.vowelA,vb)
  g.reliable=u.confidence=='voiced' and kept and g.vowelB-g.vowelA>=.025
 end
 for i,g in ipairs(groups) do
  g.first=i==1;g.nextAnchor=groups[i+1] and groups[i+1].anchor or 0
  g.fitTarget=function(slotDuration)
   local target=slotDuration+(g.first and 0 or g.anchor)-g.nextAnchor
   return M.fit(g,target)
  end
 end
end
function M.fit(g,target)
 local prefix=g.anchor;local rest=g.duration-prefix
 if target<=prefix+.008 or rest<.008 then return nil end
 local ratio
 if g.reliable then local vowel=g.vowelB-g.vowelA;ratio=(vowel+target-g.duration)/vowel
 else ratio=(target-prefix)/rest end
 if ratio<.35 or ratio>3 then return nil end
 return math.log(ratio)^2
end
function M.map(nodes,x)
 for i=2,#nodes do local a,b=nodes[i-1],nodes[i]
  if x<=b.src+1e-9 then return a.dst+(x-a.src)*(b.dst-a.dst)/(b.src-a.src) end
 end
 return nodes[#nodes].dst
end
-- Grid positions refer to perceptual anchors. Adjacent items share a boundary;
-- consonant lead-ins move before their anchor without adding gaps/overlap.
function M.layout(plan,groups)
 local out={};local n=#groups
 for i,g in ipairs(groups) do
  local grid=plan.times[plan.slots[i]+1]
  local a=i==1 and grid or grid-g.anchor
  out[i]={a=a,anchor=a+g.anchor,grid=grid}
 end
 local penalty=0;local uncertain=0
 for i,g in ipairs(groups) do
  local v=out[i];v.b=i<n and out[i+1].a or plan.times[#plan.times]
  local target=v.b-v.a;local prefix=g.anchor;local rest=g.duration-prefix
  if target<=prefix+.008 or rest<.008 then return nil end
  local points={{src=0,dst=0}}
  local function add(s,d)
   if s>points[#points].src+1e-8 then points[#points+1]={src=s,dst=d} end
  end
  add(prefix,prefix)
  if g.reliable then
   local delta=target-g.duration;local vowel=g.vowelB-g.vowelA
   local ratio=(vowel+delta)/vowel
   if ratio<.35 or ratio>3 then return nil end
   add(g.vowelA,g.vowelA);add(g.vowelB,g.vowelB+delta)
   penalty=penalty+math.log(ratio)^2
   v.mode='vowel'
  else
   local ratio=(target-prefix)/rest
   if ratio<.35 or ratio>3 then return nil end
   uncertain=uncertain+1;penalty=penalty+math.log(ratio)^2
   v.mode='fallback'
  end
  add(g.duration,target)
  for j=2,#points do if points[j].dst<=points[j-1].dst then return nil end end
  v.nodes=points;v.duration=target
 end
 return out,penalty/math.max(1,n),uncertain
end
return M
