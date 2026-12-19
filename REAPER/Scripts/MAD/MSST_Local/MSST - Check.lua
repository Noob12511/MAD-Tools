local dir=debug.getinfo(1,'S').source:sub(2):match('^(.*[\\/])')
local loadres=loadfile(dir..'resources.lua')
if not loadres then return reaper.MB('请补齐 resources.lua。','快速 MSST',0) end
local res=loadres(reaper,dir)
local c=res.choose(false)
if not c then return end
local msg=c.root..'\nPython    '..c.py..'\nFFmpeg    '..c.ff..'\n可用模型 '..#c.models..' 个。'
if #c.excluded>0 then msg=msg..'\n以下模型未找到完整资源，已隐藏\n'..table.concat(c.excluded,'\n') end
if reaper.MB(msg..'\n\n要改选其他安装目录吗？','快速 MSST · 仅检查文件',4)==6 then
 local v=res.choose(false,true);if v then reaper.MB(v.root..'\n可用模型 '..#v.models..' 个。','快速 MSST',0) end
end
