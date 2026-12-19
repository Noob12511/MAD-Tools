-- RapGrid 1.0 - dependency-free syllable proposal and global rhythm search.
local M = {}
local function clamp(x,a,b) return math.max(a,math.min(b,x)) end
M.clamp=clamp
function M.detect(e,dt,duration,sensitivity,features,expected,pitches)
  local smooth,peak={},0
  for i=1,#e do
    local s,n=0,0
    for j=math.max(1,i-2),math.min(#e,i+2) do s=s+e[j]; n=n+1 end
    smooth[i]=s/n; peak=math.max(peak,smooth[i])
  end
  if peak<1e-6 then return nil,'没有检测到可用音频。' end
  local floor=peak*0.035
  local candidates={}
  for i=3,#smooth-2 do
    if smooth[i]>=smooth[i-1] and smooth[i]>smooth[i+1] and smooth[i]>floor then
      local lo,hi=smooth[i],smooth[i]
      for j=math.max(1,i-math.floor(.09/dt)),i do lo=math.min(lo,smooth[j]) end
      for j=i,math.min(#smooth,i+math.floor(.09/dt)) do hi=math.min(hi,smooth[j]) end
      local prominence=(smooth[i]-math.max(lo,hi))/math.max(smooth[i],1e-9)
      if prominence>0.35/sensitivity then candidates[#candidates+1]={i=i,v=smooth[i],p=prominence} end
    end
  end
  table.sort(candidates,function(a,b) return a.v*a.p>b.v*b.p end)
  local peaks={}
  for _,c in ipairs(candidates) do
    local good=true
    for _,p in ipairs(peaks) do if math.abs(c.i-p.i)*dt<0.090 then good=false end end
    if good then peaks[#peaks+1]=c end
  end
  table.sort(peaks,function(a,b) return a.i<b.i end)
  local cuts={0}
  for k=2,#peaks do
    local a,b=peaks[k-1].i,peaks[k].i
    local best=a
    for j=a+1,b-1 do if smooth[j]<smooth[best] then best=j end end
    -- Move slightly before the valley to retain consonant attacks with the next vowel.
    local t=clamp((best-1)*dt,cuts[#cuts]+0.045,duration-0.045)
    if t>cuts[#cuts]+0.04 and duration-t>0.04 then cuts[#cuts+1]=t end
  end
  -- Normalized spectral change finds articulations without an energy valley.
  local novelty={}
  if features then
    local averaged={}
    for i=1,#features do
      averaged[i]={}
      for k=1,#features[i] do
        local sum,n=0,0
        for j=math.max(1,i-3),math.min(#features,i+3) do sum=sum+features[j][k]; n=n+1 end
        averaged[i][k]=sum/n
      end
    end
    features=averaged
    local lag=math.max(1,math.floor(.025/dt))
    for i=lag+1,#features-lag do
      local a,b=features[i-lag],features[i+lag]; local xy,xx,yy=0,0,0
      for j=1,#a do xy=xy+a[j]*b[j]; xx=xx+a[j]^2; yy=yy+b[j]^2 end
      novelty[i]=1-xy/math.sqrt(xx*yy+1e-20)
    end
    local proposals={}
    for i=lag+2,#features-lag-1 do
      local v=novelty[i] or 0
      if v>(0.30/sensitivity) and v>=(novelty[i-1] or 0) and v>(novelty[i+1] or 0) and smooth[i]>floor then proposals[#proposals+1]={t=(i-1)*dt,v=v} end
    end
    table.sort(proposals,function(a,b)return a.v>b.v end)
    for _,v in ipairs(proposals) do
      local good=v.t>.06 and duration-v.t>.06
      for _,t in ipairs(cuts) do if math.abs(v.t-t)<.085 then good=false end end
      if good then cuts[#cuts+1]=v.t end
    end
    table.sort(cuts)
  end
  cuts[#cuts+1]=duration
  -- Reject a cut inside a short unvoiced onset followed by a voiced nucleus.
  -- Pitch is evidence of voicing, not text recognition; only automatic cuts change.
  if pitches then
    local k=2
    while k<#cuts do
      local a,b,t=cuts[k-1],cuts[k+1],cuts[k]
      local before,after,bn,an=0,0,0,0
      for j=math.max(1,math.floor(math.max(a,t-.10)/dt)+1),math.min(#pitches,math.floor((t-.015)/dt)) do bn=bn+1;if pitches[j]>0 then before=before+1 end end
      for j=math.max(1,math.floor((t+.015)/dt)+1),math.min(#pitches,math.floor(math.min(b,t+.12)/dt)) do an=an+1;if pitches[j]>0 then after=after+1 end end
      if t-a<=.24 and bn>0 and an>0 and before/bn<.2 and after/an>.6 then table.remove(cuts,k) else k=k+1 end
    end
  end
  -- Optional count is supplied by the user, never inferred from text length.
  if expected and expected>0 then
    while #cuts-1>expected do
      local idx,score=2,math.huge
      for i=2,#cuts-1 do
        local j=clamp(math.floor(cuts[i]/dt)+1,1,#smooth)
        local v=(novelty[j] or 0)+(1-smooth[j]/peak)*.15
        if v<score then idx,score=i,v end
      end
      table.remove(cuts,idx)
    end
    while #cuts-1<expected do
      local idx=1; for i=2,#cuts-1 do if cuts[i+1]-cuts[i]>cuts[idx+1]-cuts[idx] then idx=i end end
      if cuts[idx+1]-cuts[idx]<.09 then break end
      local mid=(cuts[idx]+cuts[idx+1])/2; local best,score=mid,-1
      for j=math.ceil((mid-.04)/dt),math.floor((mid+.04)/dt) do
        if j>0 and j<=#smooth then local v=(novelty[j] or 0)+.2*(1-smooth[j]/peak); if v>score then best,score=(j-1)*dt,v end end
      end
      table.insert(cuts,idx+1,clamp(best,cuts[idx]+.035,cuts[idx+1]-.035))
    end
  end
  local i=1
  while i<#cuts and #cuts>2 do
    local top=0
    for j=math.max(1,math.floor(cuts[i]/dt)+1),math.min(#e,math.ceil(cuts[i+1]/dt)) do top=math.max(top,e[j]) end
    if top<peak*.005 then table.remove(cuts,i==1 and 2 or i); i=math.max(1,i-1) else i=i+1 end
  end
  return cuts,smooth
end
-- Separate source speech spans from the target metrical slots. Silent-only
-- spans are merged before planning, never emitted as stretched silent items.
-- Global quiet runs are independent of syllable cuts; interior gaps also disappear.
function M.quiet(e,dt,duration)
  local peak=0;for _,v in ipairs(e) do peak=math.max(peak,v) end
  local threshold=math.max(1e-6,peak*.012);local out={};local first
  for i=1,#e+1 do
    if i<=#e and e[i]<threshold then first=first or i
    elseif first then
      local a,b=(first-1)*dt,math.min(duration,(i-1)*dt)
      if b-a>=.08 then
        a=a==0 and 0 or a+.012;b=b>=duration and duration or b-.018
        if b>a then out[#out+1]={a=a,b=b} end
      end
      first=nil
    end
  end
  return out
end
function M.spans(cuts,e,dt)
  local spans={};local peak=0;for _,v in ipairs(e) do peak=math.max(peak,v) end
  for i=1,#cuts-1 do
    local a=math.max(1,math.floor(cuts[i]/dt)+1);local b=math.min(#e,math.ceil(cuts[i+1]/dt))
    local threshold=math.max(1e-6,peak*.012)
    while a<=b and e[a]<threshold do a=a+1 end
    while b>=a and e[b]<threshold do b=b-1 end
    if b<a then spans[i]={a=cuts[i],b=cuts[i]}
    else spans[i]={a=math.max(cuts[i],(a-1)*dt-.006),b=math.min(cuts[i+1],b*dt+.006)} end
  end
  return spans
end
-- Manual removals are source-time intervals. Keep disconnected fragments in
-- the same syllable group, so removing a breath does not create extra beats.
function M.merge(ranges)
 local sorted={};for _,v in ipairs(ranges) do if v.b>v.a then sorted[#sorted+1]={a=v.a,b=v.b} end end
 table.sort(sorted,function(a,b)return a.a<b.a end)
 local out={};for _,v in ipairs(sorted) do
  local last=out[#out];if last and v.a<=last.b then last.b=math.max(last.b,v.b) else out[#out+1]=v end
 end;return out
end
function M.subtract(a,b,removed)
  if b<=a then return {} end
  local pieces={{a=a,b=b}}
  for _,cut in ipairs(removed or {}) do
    local nextPieces={}
    for _,v in ipairs(pieces) do
      if cut.b<=v.a or cut.a>=v.b then nextPieces[#nextPieces+1]=v
      else
        if cut.a>v.a then nextPieces[#nextPieces+1]={a=v.a,b=math.min(v.b,cut.a)} end
        if cut.b<v.b then nextPieces[#nextPieces+1]={a=math.max(v.a,cut.b),b=v.b} end
      end
    end
    pieces=nextPieces
  end
  return pieces
end
function M.kept_groups(spans,stress,removed)
  local groups,weights,cuts={},{},{0}
  for i,v in ipairs(spans) do
    local fragments=M.subtract(v.a,v.b,removed);local duration=0
    for _,f in ipairs(fragments) do duration=duration+f.b-f.a end
    if duration>1e-7 then
      groups[#groups+1]={a=fragments[1].a,b=fragments[#fragments].b,duration=duration,fragments=fragments,sourceIndex=i}
      weights[#weights+1]=stress[i] or 0;cuts[#cuts+1]=cuts[#cuts]+duration
    end
  end
  return groups,weights,cuts
end
function M.stresses(cuts,e,dt,pitches)
  local out,vals={},{}
  local total=0
  for i=1,#cuts-1 do
    local energy,maxp,minp,n=0,0,1e9,0
    for j=math.max(1,math.floor(cuts[i]/dt)+1),math.min(#e,math.ceil(cuts[i+1]/dt)) do
      energy=math.max(energy,e[j]); local p=pitches and pitches[j]
      if p and p>0 then maxp=math.max(maxp,p); minp=math.min(minp,p); n=n+1 end
    end
    vals[i]=energy*(1+0.15*math.log(1+(cuts[i+1]-cuts[i])*5))*(n>2 and (1+0.12*math.min(2,math.log(maxp/minp)/math.log(2))) or 1)
    total=total+vals[i]
  end
  local avg=total/math.max(1,#vals)
  for i,v in ipairs(vals) do out[i]=clamp((v/math.max(avg,1e-9)-0.85)/0.9,0,1) end
  return out
end
-- times[k+1] is absolute project time for selected grid slot k; accents are 0..1.
function M.solve(cuts,stress,times,accents,weight,spans,maxStep,natural)
  local n,K=#cuts-1,#times-1
  if K<n then return nil end
  natural=natural or 1
  local lengths,prefix={}, {0}; local orig=0
  for i=1,n do lengths[i]=spans and (spans[i].duration or spans[i].b-spans[i].a) or cuts[i+1]-cuts[i]; orig=orig+lengths[i];prefix[i+1]=orig end
  local span=times[#times]-times[1]
  -- Reserve the minimum grid duration before fitting source proportions.
  local minimum=math.huge
  for k=2,#times do minimum=math.min(minimum,times[k]-times[k-1]) end
  local lo,hi=0,span/math.max(orig,1e-9)
  for pass=1,40 do
    local scale=(lo+hi)/2;local sum=0
    for i=1,n do sum=sum+math.max(minimum,lengths[i]*scale) end
    if sum>span then hi=scale else lo=scale end
  end
  local ideal={};for i=1,n do ideal[i]=math.max(minimum,lengths[i]*(lo+hi)/2) end
  local dp={[0]=0}; local back={}
  for i=1,n do
    local nextdp={}; back[i]={}
    for k,cost in pairs(dp) do
      local maxstep=math.min(maxStep or 24,K-k-(n-i))
      for step=1,maxstep do
        local dest=k+step; local target=times[dest+1]-times[k+1]
        local fitted=target
        if spans and spans[i].fitTarget then fitted=target+(spans[i].first and 0 or spans[i].anchor)-spans[i].nextAnchor end
        local src=lengths[i]; local rate=src/math.max(1e-9,fitted)
        local emph=stress[i] or 0
        local fit=0
        if spans and spans[i].fitTarget then fit=spans[i].fitTarget(target) end
        if fit and rate<=4 and (rate>=.25 or step==1) and fitted<=math.max(minimum*1.01,ideal[i]*1.8)+1e-8 and fitted>=ideal[i]/2.5-1e-8 then
          local ratio=math.log(fitted/ideal[i])
          local drift=((times[k+1]-times[1])/span-prefix[i]/orig)*n
          local c=cost+ratio*ratio*(8+natural*4)+math.log(rate)^2*1.5+drift*drift*(.25+natural*.5)+fit
          c=c+(stress[i] or 0)*(1-(accents[k+1] or 0))*weight
          if not nextdp[dest] or c<nextdp[dest] then nextdp[dest]=c; back[i][dest]=k end
        end
      end
    end
    dp=nextdp
  end
  if not dp[K] then return nil end
  local slots={[n+1]=K}; local k=K
  for i=n,1,-1 do k=back[i][k]; slots[i]=k end
  return {slots=slots,times=times,ideal=ideal,score=dp[K]/n+(0.8+natural*2)*math.log(span/orig)^2}
end
return M
