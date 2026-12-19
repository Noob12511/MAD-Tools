-- @description OTM - Export selected MIDI item from its left edge
-- @version 1.0
-- @about Windows / REAPER 7. Exports the visible active take as SMF type 0.
local r = reaper
local title = "导出所选 MIDI 块"
local resolution = 960
local function round(x) return math.floor(x + 0.5) end

local function vlq(n)
  assert(n >= 0 and n <= 0x0fffffff, "MIDI 事件间隔超出格式上限。")
  local bytes = string.char(n & 127)
  n = n >> 7
  while n > 0 do
    bytes = string.char(128 | (n & 127)) .. bytes
    n = n >> 7
  end
  return bytes
end

local function meta(kind, data)
  return string.char(255, kind) .. vlq(#data) .. data
end

-- The last all-notes-off in REAPER's raw event list marks the source end,
-- including any intentional silence. This works for beat and time sources.
local function sourceEvents(take)
  local ok, buf = r.MIDI_GetAllEvts(take, "")
  assert(ok, "读取 MIDI 失败。")
  local pos, ppq = 1, 0
  local events, releases = {}, {}
  while pos <= #buf do
    local delta, flags, msg, nextpos = string.unpack("<i4Bs4", buf, pos)
    pos, ppq = nextpos, ppq + delta
    if flags & 2 == 0 and #msg > 0 then
      local status, a, b = msg:byte(1, 3)
      local kind = status >> 4
      if kind == 8 or (kind == 9 and b == 0) then
        releases[ppq .. ":" .. (status & 15) .. ":" .. a] = b or 0
      elseif kind >= 10 and kind <= 14 then
        if not (pos > #buf and kind == 11 and a == 123) then
          events[#events + 1] = {at = ppq, msg = msg}
        end
      elseif status == 240 or status == 247 then
        events[#events + 1] = {at = ppq, msg = msg:sub(1,1) .. vlq(#msg - 1) .. msg:sub(2)}
      elseif status == 255 and a and a >= 1 and a <= 9 and a ~= 3 then
        events[#events + 1] = {at = ppq, msg = meta(a, msg:sub(3))}
      end
    end
  end
  local _, count = r.MIDI_CountEvts(take)
  for i = 0, count - 1 do
    local valid, _, muted, first, last, chan, pitch, vel = r.MIDI_GetNote(take, i)
    if valid and not muted and last > first then
      local key = round(last) .. ":" .. chan .. ":" .. pitch
      events[#events + 1] = {
        at = first, ending = last, msg = string.char(144 + chan, pitch, vel),
        off = string.char(128 + chan, pitch, releases[key] or 0)
      }
    end
  end
  return ppq, events
end

local function render(item, take, name)
  local start = r.GetMediaItemInfo_Value(item, "D_POSITION")
  local finish = start + r.GetMediaItemInfo_Value(item, "D_LENGTH")
  local first = r.MIDI_GetPPQPosFromProjTime(take, start)
  local last = r.MIDI_GetPPQPosFromProjTime(take, finish)
  local origin = r.TimeMap2_timeToQN(0, start)
  local function fromQN(qn) return round((qn - origin) * resolution) end
  local length = math.max(1, fromQN(r.TimeMap2_timeToQN(0, finish)))
  local function fromPPQ(p)
    return math.min(length, math.max(0, fromQN(r.MIDI_GetProjQNFromPPQPos(take, p))))
  end
  local output = {}
  local function add(tick, msg, priority)
    output[#output + 1] = {tick=tick, msg=msg, priority=priority, order=#output}
  end
  add(0, meta(3, name), 0)
  local oldNum, oldDen, oldTempo
  local function conductor(time)
    local num, den, bpm = r.TimeMap_GetTimeSigAtTime(0, time)
    local tick = math.max(0, fromQN(r.TimeMap2_timeToQN(0, time)))
    local tempo = math.min(0xffffff, round(60000000 / bpm))
    if tempo ~= oldTempo then add(tick, meta(81, string.pack(">I3", tempo)), 0) end
    if num ~= oldNum or den ~= oldDen then
      add(tick, meta(88, string.char(num, round(math.log(den,2)), 24, 8)), 0)
    end
    oldNum, oldDen, oldTempo = num, den, tempo
  end
  conductor(start)
  for i = 0, r.CountTempoTimeSigMarkers(0)-1 do
    local ok, time = r.GetTempoTimeSigMarker(0, i)
    if ok and time > start and time < finish then conductor(time) end
  end

  local period, events = sourceEvents(take)
  local loop = r.GetMediaItemInfo_Value(item, "B_LOOPSRC") > 0 and period > 0
  local cycle = loop and math.floor((first + 1e-7) / period) or 0
  local final = loop and math.ceil((last - 1e-7) / period) - 1 or 0
  assert(final - cycle < 100000, "循环次数太多，请缩短选中的 MIDI 块。")
  for rep = cycle, final do
    local base = rep * period
    for _, ev in ipairs(events) do
      local a = ev.at + base
      if ev.ending then
        local b = math.min(last, ev.ending + base)
        if a < last - 1e-7 and b > first + 1e-7 then
          local on = math.min(length - 1, fromPPQ(math.max(first, a)))
          local off = math.max(on + 1, fromPPQ(b))
          add(on, ev.msg, 3)
          add(off, ev.off, 1)
        end
      elseif a >= first - 1e-7 and a < last - 1e-7 then
        add(fromPPQ(a), ev.msg, 2)
      end
    end
  end
  add(length, meta(47, ""), 4)
  table.sort(output, function(a, b)
    if a.tick ~= b.tick then return a.tick < b.tick end
    if a.priority ~= b.priority then return a.priority < b.priority end
    return a.order < b.order
  end)
  local chunks, previous = {}, 0
  for i, ev in ipairs(output) do
    chunks[i] = vlq(ev.tick - previous) .. ev.msg
    previous = ev.tick
  end
  local data = table.concat(chunks)
  return "MThd" .. string.pack(">I4I2I2I2", 6, 0, 1, resolution) ..
         "MTrk" .. string.pack(">I4", #data) .. data
end

local function clean(name)
  return name:gsub("^%s+", ""):gsub("[%s%.]+$", ""):gsub("%.[Mm][Ii][Dd][Ii]?$", "")
end

local function export()
  assert(r.CountSelectedMediaItems(0) == 1, "请在编曲窗口选中一个 MIDI 块。")
  local item = r.GetSelectedMediaItem(0, 0)
  local take = r.GetActiveTake(item)
  assert(take and r.TakeIsMIDI(take), "当前选中的对象不是 MIDI 块。")
  local _, project = r.EnumProjects(-1, "")
  local parent = project:match("^(.*)[/\\][^/\\]+$")
  local dir = (parent or r.GetProjectPath("")) .. "\\mid"
  local name = clean(r.GetTakeName(take) or ""):gsub('[<>:"/\\|%?%*%c]', "_")
  if utf8.len(name) and utf8.len(name) > 100 then name = name:sub(1, utf8.offset(name, 101)-1) end
  if name == "" then name = "MIDI" end
  local ok, values = r.GetUserInputs(title, 2, "MIDI 名字,路径,extrawidth=320,separator=|", name .. "|" .. dir)
  if not ok then return end
  name, dir = values:match("^([^|]*)|(.*)$")
  assert(dir and name, "请填写路径和文件名。")
  dir = dir:gsub('^%s*"?', ''):gsub('"?%s*$', ''):gsub("/", "\\"):gsub("\\+$", "")
  name = clean(name)
  assert(dir:match("^%a:\\") or dir:match("^%a:$") or dir:match("^\\\\[^\\]+\\[^\\]+"), "请填写完整的文件夹路径。")
  assert(name ~= "" and not name:find('[<>:"/\\|%?%*%c]'), "请填写有效的 MIDI 文件名。")
  local data = render(item, take, name)
  r.RecursiveCreateDirectory(dir .. "\\", 0)
  local stem = dir .. "\\" .. name
  local target = stem .. ".mid"
  local number = 2
  while r.file_exists(target) do
    target = stem .. " (" .. number .. ").mid"
    number = number + 1
  end
  local temp = target .. "." .. r.genGuid() .. ".tmp"
  local file, err = io.open(temp, "wb")
  assert(file, "无法写入文件夹，请检查路径和权限。\n" .. tostring(err))
  local wrote, writeErr = file:write(data)
  local closed, closeErr = file:close()
  if not wrote or not closed then
    os.remove(temp)
    error(writeErr or closeErr or "写入失败。")
  end
  local moved, moveErr = os.rename(temp, target)
  if not moved then os.remove(temp) error(moveErr) end
  local x,y = r.GetMousePosition()
  r.TrackCtl_SetToolTip("已导出 MIDI\n" .. target, x+14, y+20, true)
  local untilTime = r.time_precise() + 1.8
  local function clearTip()
    if r.time_precise() < untilTime then r.defer(clearTip)
    else r.TrackCtl_SetToolTip("", 0, 0, false) end
  end
  r.defer(clearTip)
end

local ok, err = pcall(export)
if not ok then r.ShowMessageBox(tostring(err):gsub("^.-:%d+: ", ""), title, 0) end
r.defer(function() end)
