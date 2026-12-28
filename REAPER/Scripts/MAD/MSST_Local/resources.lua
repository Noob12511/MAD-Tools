-- Locate resources only when the user invokes MSST.
local r,base=...
local M={}
local function clean(s) return (s or ''):gsub('^%s*"?',''):gsub('"?%s*$',''):gsub('\\','/'):gsub('/+$','') end
local function file(p) return p and p~='' and r.file_exists(p) end
local home=clean(os.getenv('LOCALAPPDATA'))..'/MADTools/'
local function shared(name)
 local f=io.open(home..name,'rb')
 if not f then return '' end
 local value=clean(f:read('*l')); f:close()
 return value
end
local function remember(v)
 r.SetExtState('MAD_Resources','MSST',v.root,true)
 if r.RecursiveCreateDirectory and home:match('^%a:/') then
  r.RecursiveCreateDirectory(home,0)
  if shared('msst-root.txt')~=v.root then
   local f=io.open(home..'msst-root.txt','wb')
   if f then f:write(v.root);f:close() end
  end
 end
 return v
end
local function one(d,names)
 for _,name in ipairs(names) do if file(d..'/'..name) then return d..'/'..name end end
end
local function ff(root)
 local paths={root..'/ffmpeg/bin',root..'/ffmpeg',root..'/bin',root..'/workenv',root,
   clean(os.getenv('ProgramFiles'))..'/FFmpeg',clean(os.getenv('ProgramFiles'))..'/FFmpeg/bin'}
 for _,name in ipairs({'QuickRoto/ffmpeg.exe.txt','ffmpeg-path.txt'}) do
  local dir=shared(name):match('^(%a:/.+)/[^/]+$')
  if dir then table.insert(paths,1,dir) end
 end
 local override=clean(os.getenv('MAD_FFMPEG')):match('^(.+)/[^/]+$')
 if override then table.insert(paths,1,override) end
 for dir in (os.getenv('PATH') or ''):gmatch('[^;]+') do
  dir=clean(dir);if dir:match('^%a:/') then paths[#paths+1]=dir end
 end
 for _,dir in ipairs(paths) do if file(dir..'/ffmpeg.exe') and file(dir..'/ffprobe.exe') then return dir end end
end
local function models(root)
 local found,missing={},{}
 local manifest=base..'models.tsv'
 if not file(manifest) then return found,{'models.tsv'} end
 for line in io.lines(manifest) do
  local m={}
  for v in line:gmatch('[^\t\r\n]+') do m[#m+1]=v end
  if #m>=5 then
   local ok=false
   if m[2]=='local' then
    local dir=base..'speech_models/'
    local legacy=r.GetResourcePath and r.GetResourcePath()..'/Scripts/MSST_Local/speech_models/' or dir
    for _,assets in ipairs({dir,legacy,root..'/speech_models/',root..'/pretrain/'}) do
     if file(dir..'speaker_models.py') and ((m[4]=='bandit_split' and file(assets..'bandit-split.ckpt') and file(root..'/modules/bandit_v2/bandit.py')) or
      (m[4]=='mossformer2' and file(assets..'moss16.pt') and file(assets..'MossFormer2_SS_16K.yaml') and file(assets..'mossformer2_ss/mossformer2.py'))) then
      ok=true;m.assets=assets;break
     end
    end
   else
    ok=file(root..'/pretrain/'..m[2]..'/'..m[1]) and file(root..'/'..m[3]) and file(root..'/inference/msst_infer.py')
   end
   if ok then found[#found+1]=m else missing[#missing+1]=m[1] end
  end
 end
 return found,missing
end
function M.inspect(dir,restore)
 dir=clean(dir)
 if not dir:match('^%a:/') or dir:find('["\r\n]') then return nil,'请选择本地绝对路径' end
 local py=one(dir,{'workenv/python.exe','venv/Scripts/python.exe','.venv/Scripts/python.exe','python/python.exe','runtime/python.exe','python.exe'})
 local missing={}
 if not py then missing[#missing+1]='MSST 配套 Python（如 workenv/python.exe）' end
 local tools=ff(dir)
 local list,excluded={},{}
 if not restore then
  list,excluded=models(dir)
  if #list==0 then missing[#missing+1]='没有可用模型。检查 models.tsv、inference/msst_infer.py、pretrain 下的权重及 configs 下对应的 YAML。' end
 end
 if #missing>0 then return nil,table.concat(missing,'\n') end
 if not tools then return nil,'需要同一目录下的 ffmpeg.exe 和 ffprobe.exe',dir end
 return {root=dir,py=py,ff=tools,models=list,excluded=excluded}
end
function M.detect(restore)
 local seen,detail,candidate={},nil,nil
 local function test(d)
  d=clean(d)
  if d=='' or seen[d:lower()] then return end
  seen[d:lower()]=true
  if not (file(d..'/inference/msst_infer.py') or file(d..'/webUI.py') or file(d..'/workenv/python.exe')) then return end
  local ok,msg,partial=M.inspect(d,restore)
  candidate=candidate or partial
  if ok then return ok end
  detail=detail or (d..'\n'..msg)
 end
 for _,d in ipairs({os.getenv('MAD_MSST_ROOT') or '',shared('msst-root.txt'),r.GetExtState('MAD_Resources','MSST'),base..'msst',base..'../msst'}) do
  local v=test(d);if v then return v end
 end
 local dirs={os.getenv('ProgramFiles') or '',os.getenv('USERPROFILE') or '',os.getenv('LOCALAPPDATA') or ''}
 for drive in ('CDEFGHIJKLMNOPQRSTUVWXYZ'):gmatch('.') do dirs[#dirs+1]=drive..':' end
 for _,d in ipairs(dirs) do
  for _,n in ipairs({'/MSST/msst','/MSST','/MSST-WebUI','/Music-Source-Separation-Training'}) do
   local v=test(d..n);if v then return v end
  end
 end
 return nil,detail or '未找到 MSST WebUI。请先准备能独立运行的 MSST WebUI、配套 Python 和对应模型。仅有模型权重无法使用。',candidate
end
function M.choose(restore,manual)
 for _,f in ipairs({'worker.py','models.tsv','MSST-Start.exe'}) do
  if not file(base..f) then r.MB('缺少 '..f..'，请完整复制 MSST_Local 目录。','快速 MSST',0);return end
 end
 local v,msg,candidate
 if not manual then v,msg,candidate=M.detect(restore) end
 while not v do
  if candidate then
   local helper=base..'MAD-Media.exe'
   if not file(helper) then r.MB('缺少 MAD-Media.exe。请完整安装 MSST_Local 或自行配置 FFmpeg 和 FFprobe。','快速 MSST',0);return end
   local result=r.ExecProcess('"'..helper..'" --pair',0)
   v,msg=M.inspect(candidate,restore)
   if v then break end
   if not result or result:match('^%-') then r.MB('未能启动 FFmpeg 设置。请检查 MAD-Media.exe 或手动配置 MAD_FFMPEG。','快速 MSST',0) end
   return
  end
  if msg and r.MB(msg..'\n\n要手动选择安装目录里的 webUI.py 或 webui.exe 吗？','快速 MSST · 资源不完整',4)~=6 then return end
  local yes,path=r.GetUserFileNameForRead('','选择 MSST 安装目录中的 webUI.py 或 webui.exe','')
  if not yes then return end
  local d=clean(path):match('^(.+)/[^/]+$')
  v,msg,candidate=M.inspect(d,restore)
  if candidate then r.SetExtState('MAD_Resources','MSST',candidate,true) end
 end
 return remember(v)
end
function M.start(v,dir,assets)
 local function quote(s) assert(not s:find('["\r\n]'));return '"'..s..'"' end
 local args={base..'MSST-Start.exe',v.py,dir,v.root,v.ff,(clean(assets or (base..'speech_models')))}
 for i=1,#args do args[i]=quote(args[i]) end
 return r.ExecProcess(table.concat(args,' '),-1)
end
return M
