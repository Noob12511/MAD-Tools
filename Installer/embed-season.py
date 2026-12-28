from pathlib import Path
import gzip,base64,sys
root=Path(__file__).resolve().parent
transport="""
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
"""
head='''<div class="header-actions"><span id="desk-info">正在接收 MIDI…</span><select id="desk-mode" title="自动逐音使用原视频和可编辑 VEGAS FX，只有手选 PNG 才生成图片。"><option value="auto">自动逐音 · FX</option><option value="png">手动 PNG</option></select><button id="desk-load" title="载入过去保存的 Motion.effects.json，保留当前 MIDI 和原片">载入动效</button><button id="desk-save">仅保存</button><button id="desk-send" style="background:#ffc567;color:#151b25;font-weight:700">保存并回传</button>'''
css='''<style>.header-actions{align-items:center;gap:7px!important}#desk-info{font-size:12px;color:#bcea8b;white-space:nowrap}#desk-mode{width:138px} @media(max-width:1450px){.version,#desk-info{display:none}}@media(max-width:1100px){.header-actions button{padding-inline:7px!important}.header-actions>.split-action:first-of-type{display:none}}</style>'''

# Embed the connector only. The original editor is installed separately.
lines=['namespace OtmTimeline { internal static class Glue {']
for key,text in [('Header',head),('Style',css),('Transport',transport),('Link',(root/'season-link.js').read_text('utf-8-sig'))]:
 lines.append('internal const string '+key+'=@"'+text.replace('"','""')+'";')
(root.parent/'VEGAS/Source/OtmHelperTimeline/Glue.cs').write_text('\n'.join(lines)+'\n}}','utf-8-sig')
