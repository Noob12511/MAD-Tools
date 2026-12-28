namespace OtmTimeline { internal static class Glue {
internal const string Header=@"<div class=""header-actions""><span id=""desk-info"">正在接收 MIDI…</span><select id=""desk-mode"" title=""自动逐音使用原视频和可编辑 VEGAS FX，只有手选 PNG 才生成图片。""><option value=""auto"">自动逐音 · FX</option><option value=""png"">手动 PNG</option></select><button id=""desk-load"" title=""载入过去保存的 Motion.effects.json，保留当前 MIDI 和原片"">载入动效</button><button id=""desk-save"">仅保存</button><button id=""desk-send"" style=""background:#ffc567;color:#151b25;font-weight:700"">保存并回传</button>";
internal const string Style=@"<style>.header-actions{align-items:center;gap:7px!important}#desk-info{font-size:12px;color:#bcea8b;white-space:nowrap}#desk-mode{width:138px} @media(max-width:1450px){.version,#desk-info{display:none}}@media(max-width:1100px){.header-actions button{padding-inline:7px!important}.header-actions>.split-action:first-of-type{display:none}}</style>";
internal const string Transport=@"
    function connectVegas(m,seconds){
       const notes=m.beats.map(n=>({tick:n,seconds:n/m.fps,channel:0}))
       const entry={id:crypto.randomUUID(),source:{filename:'VEGAS · MIDI 选区',size_bytes:0,last_modified:0},parsed:{duration:seconds,timing:'ppq',tracks:[{name:'参考块',index:0,channels:[0],notes}]}}
       library.push(entry);assign(entry);bindCurrent()
       // A silent timebase drives the stock transport. Never play the reference waveform.
       const length=Math.ceil(seconds*8000),h=new DataView(new ArrayBuffer(44+length*2))
       const tag=(pos,s)=>[...s].forEach((c,i)=>h.setUint8(pos+i,c.charCodeAt(0)))
       tag(0,'RIFF');tag(8,'WAVEfmt ');tag(36,'data')
       for(const [p,v] of [[4,length*2+36],[16,16],[24,8000],[28,16000],[40,length*2]])h.setUint32(p,v,true)
       for(const [p,v] of [[20,1],[22,1],[32,2],[34,16]])h.setUint16(p,v,true)
       const f=new File([h.buffer],'选区时钟（静音）.wav',{type:'audio/wav'})
       replaceAudio(f,meta(f),false);setMode('midi');return entry
    }
";
internal const string Link=@"// VEGAS connector. Only the time positions of the selected reference are used.
async function startDesk(){
 const h=$('desk-send'),mode=$('desk-mode'),save=$('desk-save')
 let busy=false,abort
 async function request(name,body){
   let response
   try{response=await fetch(name,body===undefined?{}:{method:'POST',headers:{'X-Desk':'vegas'},body})}
   catch(e){throw Error('已断开连接。请保留 VEGAS 面板，并从面板重新打开四季动效台。')}
   if(!response.ok)throw Error((await response.text()).slice(0,300)||'请重新打开面板建立连接。')
   return response
 }
 const m=await (await request('meta')).json()
 const fps=m.grid,W=m.frames,seconds=W/m.fps
 const proxy=new File([await (await request('Sample.mp4')).blob()],'Sample.mp4',{type:'video/mp4'})
 let last=await (await request('config')).json()
 const pending='desk-import:'+location.pathname
 try{
   const raw=sessionStorage.getItem(pending)
   if(raw){sessionStorage.removeItem(pending);last=JSON.parse(raw)}
 }catch{}
 $('desk-load').onclick=()=>{
   const picker=document.createElement('input');picker.type='file';picker.accept='.json'
   picker.onchange=async()=>{
     if(!picker.files[0])return
     try{
       const file=picker.files[0]
       if(file.size>4*1024*1024)throw Error('动效配置请控制在 4 MB 以内。')
       const data=JSON.parse((await file.text()).replace(/^\uFEFF/,''))
       if(data.format!=='ytpmv-material-effects'||data.materials?.length!==1||data.fps!==fps)throw Error('请选择仅含一个素材的 '+fps+' fps 四季配置。')
       const item=data.materials[0],t=item.settings
       F.validate(t);F.bounds(t.playback,a.source.duration_seconds,fps)
       if(!confirm('载入「'+(t.name||file.name)+'」的动效和选段设置？将继续使用本次的原视频和 MIDI。当前网页未保存的调整将丢失。'))return
       sessionStorage.setItem(pending,JSON.stringify(data));location.reload()
     }catch(e){alert('无法载入。'+e.message)}
   }
   picker.click()
 }

 $('project-fps').value=fps;$('project-fps').onchange();$('project-fps').disabled=true
 const a=addFiles([proxy]);await a.loading
 if(a.loadError)throw Error(a.loadError)
 let s=a.settings
 s.effects=[];s.frame_effect.effects=[]
 Object.assign(s.flip,{enabled:m.flip===0,vertical_enabled:m.flip===1,four_step_enabled:false})
 Object.assign(s.frame_effect.flip,{enabled:false,vertical_enabled:false,four_step_enabled:false})
 s.name=m.name
 // Previous versions measured pixels on the unprocessed file. Fit the old
 // design into the event canvas by a single scale so circles and stars stay round.
 function adapt(item){
   const t=structuredClone(item.settings)
   if(m.fromFile)return t
   const prev=item.source,W=a.source.width,H=a.source.height
   if(!prev?.width||!prev.height||(prev.width===W&&prev.height===H))return t
   const d=Math.min(W/prev.width,H/prev.height)
   const point=p=>[(p[0]-.5)*prev.width*d/W+.5,(p[1]-.5)*prev.height*d/H+.5]
   const length=(obj,k,max=Infinity)=>{if(Number.isFinite(obj?.[k]))obj[k]=Math.min(max,Math.max(-max,obj[k]*d))}
   const frame=f=>{
     if(!f)return
     if(f.center)f.center=point(f.center)
     for(const k of ['width_px','height_px','radius_px','outer_radius_px','inner_radius_px','round_corners_px'])length(f,k)
     length(f.stroke,'width_px',50)
   }
   const motion=layer=>{
     for(const p of [layer?.translate,...(layer?.effects||[]).map(e=>e.params)]){
       for(const k of ['distance_px','x_start_px','y_start_px','x_end_px','y_end_px','amplitude_px'])length(p,k,100000)
       for(const k of ['x_px','y_px'])length(p,k,10000)
     }
   }
   const g=t.geometry
   frame(g.frame);motion(t);motion(t.frame_effect)
   if(g.coordinate_space==='source-normalized'&&g.anchor)g.anchor=point(g.anchor)
   if(g.transform?.position_px)g.transform.position_px=g.transform.position_px.map(x=>x*d)
   for(const part of t.compound_frame?.parts||[]){
     frame(part.frame);motion(part.motion)
     if(part.offset_px)part.offset_px=part.offset_px.map(x=>x*d)
   }
   return t
 }

 let restored=false
 if(last?.materials?.length===1&&last.fps===fps){
    try{const t=adapt(last.materials[0]);F.validate(t);F.bounds(t.playback,a.source.duration_seconds,fps);a.settings=s=t;restored=true}catch(err){alert(""旧配置不适用于当前画幅或选段，未自动应用。可用载入动效重新选择。""+err.message)}
 }
 const midi=transport.connectVegas(m,seconds)
 select(a.id);setTab('sync');setSidebar('materials')
 const w=a.source.width,v=a.source.height,src=a.url
 const info=$('desk-info')
 if(m.fromFile)setTab('source')
 info.textContent=m.beats.length+' 个起音 · '+m.fps.toFixed(2)+' fps'+(restored?' · 已恢复配置':'')
 info.title='预览取自原素材，事件 FX 和裁剪在 VEGAS 中保留。'
 $('project-name').value='VEGAS · '+m.name
 document.title='四季动效台 · '+m.name
 $('export-dialog').querySelector('#download-json').insertAdjacentHTML('afterend','<button id=""desk-export"" class=""primary"">保存并回传 VEGAS</button>')
 // Convert the actual desk evaluator to VEGAS event-local channels.
 // Vertices contain point, incoming handle, outgoing handle. VEGAS Y points up.
 function outline(s,g,warnings,angle){
   const f=g.frame,r=G.rect(g,w,v)
   const enabled=s.compound_frame||f.mode==='custom'||f.stroke?.width_px>0||s.frame_effect?.effects?.length||s.frame_effect?.rotation?.enabled
   if(!enabled)return null
   const shape=f.mode==='custom'?f.shape:'rectangle',x=r.w/2,y=r.h/2
   let pts=[],type=shape==='ellipse'?0:1
   if(s.compound_frame){
      const path=window.CompoundFrame.merge(s,w,v,null,0,fps,true,{})
      if(!path)throw Error('组合框的静态交集为空。请检查框的位置。')
      const parts=[...(path.children||[path])].sort((a,b)=>Math.abs(b.area)-Math.abs(a.area))
      if(parts.length>1)warnings.push('组合框有多个轮廓或孔洞，只传最大外轮廓')
      if(s.compound_frame.motion_mode!=='group')warnings.push('独立子框按初始合并轮廓回传，无法还原各自的动画')
      type=3
      pts=parts[0].segments.map(z=>{
         const u=z.point.x-r.x-x,t=z.point.y-r.y-y
         return [[u,t],[u+z.handleIn.x,t+z.handleIn.y],[u+z.handleOut.x,t+z.handleOut.y]]
      })
   }else if(shape==='star'||shape==='polygon'){
      const poly={...f,rotation_deg:f.rotation_deg-angle}
      type=3
      if(f.round_corners_px>0){
        const seg=G.polygonSegments(poly)
        pts=seg.map((c,i)=>[c[0],seg[(i+seg.length-1)%seg.length][2],c[1]])
      }else pts=G.polygonVertices(poly).map(p=>[p,p,p])
   }else if(shape==='rectangle'&&r.radius>0){
      type=3
      const d=Math.min(x,y,r.radius),k=d*.55228475
      for(const [u,t] of [[1,-1],[1,1],[-1,1],[-1,-1]]){
        const a=[u*(x-d),t*y],b=[u*x,t*(y-d)],c=[a[0]+u*k,a[1]],e=[b[0],b[1]+t*k]
        pts.push(...(u*t<0?[[a,a,c],[b,e,b]]:[[b,b,e],[a,c,a]]))
      }
   }
   const stroke=f.stroke||{}
   return {type,vertices:pts.flat(1).flatMap(p=>[p[0]/w,-p[1]/v]),stroke:(stroke.width_px||0)/v,
     rgb:stroke.width_px?window.FrameStroke.hex(stroke.color).slice(1).match(/../g).map(c=>parseInt(c,16)/255):[1,1,1],
     align:({inside:2,outside:1,center:3})[stroke.alignment]||3,follow:!!stroke.scale_with_frame}
 }
 function flash(e){
    if(!e)return [0,1,0,1,1]
    // Fit the black, white, clipping and middle points of the desk's linear-light curve.
    const enc=x=>x<=.0031308?12.92*x:1.055*x**(1/2.4)-.055
    const lin=x=>x<=.04045?x/12.92:((x+.055)/1.055)**2.4
    const clamp=x=>Math.min(1,Math.max(0,x)),g=2**e.exposure_ev,add=e.offset_mode==='linear-add'?e.offset:0
    const white=e.offset_mode==='white-mix-srgb'?e.offset:0
    const fn=x=>white+(1-white)*enc(clamp(g*lin(x)+add))
    const a=enc(clamp(-add/g)),b=enc(clamp((1-add)/g)),l=fn(0),h=fn(1)
    if(b-a<.0001||h-l<.0001)return [0,1,l,h,1]
    const mid=(fn((a+b)/2)-l)/(h-l)
    return [a,b,l,h,Math.max(.45,Math.min(5,Math.log(.5)/Math.log(mid)))]
 }
 function nativePlan(s,beats,cuts){
   const g=s.compound_frame?window.CompoundFrame.basis(s,w,v):s.geometry,f=g.frame,r=G.rect(g,w,v),keys=[],pixels=(s.effects||[]).filter(e=>['blur','flash'].includes(e.type))
   const warnings=[]
   const angle=f.mode==='custom'&&G.isPolystar(f)&&!s.frame_effect?.effects?.some(e=>e.type==='scale'&&e.params.locked===false)?(f.rotation_deg||0):0
   const mask=outline(s,g,warnings,angle)
   if(f.mode==='unsupported')warnings.push('外部框无法转换，仅传素材')
   if(s.frame_effect?.effects?.some(e=>['flash','blur'].includes(e.type)))warnings.push('框上的闪光、模糊无法单独施加到描边，将跳过这两项')
   if(warnings.length&&!confirm(warnings.join('。\n')+'。\n继续以原视频和可编辑 FX 回传吗？'))return null
   const dir=cuts.slice(0,-1).map(i=>{
     const idx=F.at(beats,i).index
     return idx<0?0:((s.playback.rate<0||!!s.playback.reverse)!==(!!s.playback.alternate_direction&&idx%2===1)?-1:1)
   })
   for(let i=0;i<W;i++){
     const q=F.at(beats,i)
     if(q.elapsedFrames!==null)q.elapsedFrames=q.elapsedFrames*fps/m.fps
     F.sampleLayers(s,q,fps,a.source.duration_seconds)
     const e=q.effect,k=q.frameEffect,mat=G.materialMatrix(g,w,v,e),center=G.mapPoint(mat,[w/2,v/2])
     const sx=e.scaleX*e.mirror,sy=e.scaleY*e.mirrorY,base=g.transform||{scale:1,rotation_deg:0}
     const ang=e.rotation+base.rotation_deg*e.mirror*e.mirrorY
     const fr=G.frameMatrix(g,w,v,k),c=G.mapPoint(fr,[r.x+r.w/2,r.y+r.h/2])
     const row=[center[0]/w,1-center[1]/v,sx*base.scale,sy*base.scale,ang,q.visible?e.opacity:0,
       c[0]/w,1-c[1]/v,k.scaleX*k.mirror,k.scaleY*k.mirrorY,k.rotation+angle*k.mirror*k.mirrorY,k.opacity,
       e.rotation]
     for(const p of pixels){
       const z=F.sampleEffect(p,q.elapsedFrames,q.index,fps).pixelEffect
       if(p.type==='flash')row.push(...flash(z))
       else row.push((360-Math.atan2(p.params.y_px,p.params.x_px)*180/Math.PI)%360,z?Math.hypot(z.x_px,z.y_px)/w:0)
     }
     keys.push(row.map(x=>Math.round(x*1e9)/1e9))
   }
   const pre=g.transform?.rotation_deg||0
   const separate=!!(pre%180)&&keys.some(k=>Math.abs(Math.abs(k[2])-Math.abs(k[3]))>1e-7)
   return {keys,dir,mask,pre:separate?pre:0,fw:r.w/w,fh:r.h/v,pixels:pixels.map(e=>e.type)}
 }


 async function png(s,beats,signal){
    const t={events:beats.map(n=>Math.round(n*fps/m.fps)),offset:0,audioFrames:Math.ceil(seconds*fps),midiFrames:Math.ceil(seconds*fps)}
    let snap=TrackRenderer.snapshot(a,t,fps)
    let seq=TrackRenderer.sequence(snap,{start:0,end:t.audioFrames-1,rate:fps,width:w,height:v,crop:false,format:'png'})
    let view=await seq.layout(signal,()=>{}),canvas=document.createElement('canvas')
    canvas.width=view.width;canvas.height=view.height
    let ctx=canvas.getContext('2d'),dec=await TrackRenderer.openSource(snap,signal)
    try{
     await request('begin','start')
     for(let i=0;i<W;i++){
       signal.throwIfAborted()
       h.textContent='取消 · '+(i+1)+' / '+W
       let st=seq.stateAt(Math.round(i*fps/m.fps)),pic=await dec.read(st);seq.draw(ctx,view,st,pic)
       const data=await new Promise(resolve=>canvas.toBlob(resolve,'image/png'))
       if(!data)throw Error('浏览器无法生成透明画面。')
       await request('frame/'+i,data)
     }
     signal.throwIfAborted()
    }finally{dec.close()}
 }
 async function send(onlySave=false){
    if(busy){abort?.abort();return}
    busy=true;$('desk-load').disabled=save.disabled=mode.disabled=true
    let upload=false,committing=false
    try{
      stop()
      if(assets.length!==1||current()!==a||a.url!==src||a.settings.preview_midi?.file_id!==midi.id||projectFps!==fps)throw Error('回传需要最初关联的单个素材和 MIDI，请从 VEGAS 重新选择。')
      $('export-json').value='';await exportProject(false)
      let raw=$('export-json').value
      if(!raw)throw Error('配置校验失败。请检查素材选段和动效。')
      $('export-dialog').close()
      let settings=JSON.parse(raw).materials[0].settings
      if(onlySave){toast(await (await request('save',raw)).text());return}
      const tl=transport.exportTimeline(),shift=Math.round((settings.material_offset_frames-tl.offset)*m.fps/fps)
      const beats=m.beats.map(t=>t+shift).filter(n=>n<W)
      if(!beats.length)throw Error('偏移后没有有效起音。')
      const cuts=[0,...beats.filter(n=>n>0),W]
      const isPng=mode.value==='png'
      const plan=isPng?{}:nativePlan(settings,beats,cuts)
      if(!plan)return
      const b=F.bounds(settings.playback,a.source.duration_seconds,fps)
      const speed=Math.abs(settings.playback.rate),span=b.length/fps/speed
      if(isPng){
       if(!confirm('手动透明模式'+'将输出 '+W+' 张透明 PNG，并在 MIDI 下方切成 '+(cuts.length-1)+' 块。原事件的 FX 和裁剪将在回传后叠加。透明模式按网页的选段和速度播放，不使用面板拉伸。继续吗？'))return
       abort=new AbortController();upload=true
       await png(settings,beats,abort.signal)
      }
      abort=null;h.disabled=true;h.textContent='正在写入…'
      await request('save',raw)
      committing=true
      let result=await (await request('apply',JSON.stringify({png:isPng,...plan,cuts,speed,span,start:b.start/fps,last:(b.last??b.end)/fps}))).text()
      info.textContent='已回传 '+(cuts.length-1)+' 块';info.title=result;toast(result);if(result.includes('注意'))alert(result)
    }catch(e){
      if(upload&&!committing)await request('cancel','cancel').catch(()=>{})
      alert(e.name==='AbortError'?'已取消透明回传。':e.message)
    }finally{abort=null;busy=false;$('desk-load').disabled=mode.disabled=save.disabled=h.disabled=false;h.textContent='保存并回传'}
 }
 h.onclick=()=>send(false);save.onclick=()=>send(true)
 $('desk-export').onclick=()=>{$('export-dialog').close();send(false)}
 window.addEventListener('keydown',e=>{if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='s'){e.preventDefault();if(!busy&&!e.repeat)send(e.shiftKey)}},true)
 if(m.hasVelocity)toast('预览只按基础速度播放，回传保留原速度包络。')
}
startDesk().catch(e=>{console.error(e);alert('自动关联失败：'+e.message)})
";
}}