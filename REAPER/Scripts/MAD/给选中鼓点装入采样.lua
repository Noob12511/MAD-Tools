-- REAPER ReaScript. 给选中的鼓点加入一个新 take，对象音量与时值保留。
local r = reaper
local targets = {}
local function collect(item)
  local _, notes = r.GetSetMediaItemInfo_String(item, "P_NOTES", "", false)
  if notes:match("^鼓点 / ") then targets[#targets+1] = item end
end
local selected = r.CountSelectedMediaItems(0)
if selected > 0 then
  for i = 0, selected-1 do collect(r.GetSelectedMediaItem(0,i)) end
else
  for i = 0, r.CountSelectedTracks(0)-1 do
    local track = r.GetSelectedTrack(0,i)
    for j = 0, r.CountTrackMediaItems(track)-1 do collect(r.GetTrackMediaItem(track,j)) end
  end
end
if #targets == 0 then
  r.ShowMessageBox("请选择鼓点对象。也可以清除对象选择，再选鼓轨来填充整轨。", "装入鼓点采样", 0)
  return
end
local ok, path = r.GetUserFileNameForRead("", "为 " .. #targets .. " 个鼓点选择同一份采样", "")
if not ok or path == "" then return end
local first = r.PCM_Source_CreateFromFile(path)
if not first then r.ShowMessageBox("REAPER 无法读取该音频。", "装入鼓点采样", 0) return end
local duration, isQN = r.GetMediaSourceLength(first)
if isQN or duration <= 0 then
  r.PCM_Source_Destroy(first)
  r.ShowMessageBox("请选择有时长的音频文件。", "装入鼓点采样", 0)
  return
end
local filename = path:match("[^/\\]+$") or path
local changed = false
r.Undo_BeginBlock2(0)
r.PreventUIRefresh(1)
local success, err = xpcall(function()
  for i, item in ipairs(targets) do
    local src = i == 1 and first or assert(r.PCM_Source_CreateFromFile(path), "读取音频失败")
    local take = r.AddTakeToMediaItem(item)
    if not take then r.PCM_Source_Destroy(src) error("无法添加 take") end
    changed = true
    assert(r.SetMediaItemTake_Source(take,src), "无法设置音频源")
    r.GetSetMediaItemTakeInfo_String(take,"P_NAME",filename,true)
    r.SetActiveTake(take)
    r.SetMediaItemInfo_Value(item,"B_LOOPSRC",0)
    r.UpdateItemInProject(item)
  end
end, debug.traceback)
r.PreventUIRefresh(-1)
r.Undo_EndBlock2(0,"为鼓点装入采样",-1)
if not success then
  if changed then r.Undo_DoUndo2(0) end
  r.ShowMessageBox(tostring(err),"装入鼓点采样失败",0)
end
r.UpdateArrange()
