-- @description Detect BPM of selected item
-- @version 1.0
-- Analyzes the selected take on the timeline with REAPER's own audio decoder.

local r = reaper
local title = '测量 BPM'
local sample_rate, hop, fft_size = 12000, 120, 512
local frames_per_second = sample_rate / hop
local min_bpm, max_bpm = 45, 220
local max_seconds = 120
local work_budget = 0.010

local function show(message)
  r.ShowMessageBox(message, title, 0)
end

local project = r.EnumProjects(-1, '')
if r.CountSelectedMediaItems(project) ~= 1 then
  show('请先在时间线上选中一个音频块或含音乐的视频块。')
  return
end

local item = r.GetSelectedMediaItem(project, 0)
local take = r.GetActiveTake(item)
if not take or r.TakeIsMIDI(take) then
  show('请选择带音轨的音频或视频素材。')
  return
end

local source = r.GetMediaItemTake_Source(take)
local channels = source and math.min(2, r.GetMediaSourceNumChannels(source)) or 0
if channels < 1 then
  show('REAPER 无法读取这个素材的音轨。请确认它在 REAPER 里能正常播放声音。')
  return
end

local accessor = r.CreateTakeAudioAccessor(take)
if not accessor then
  show('无法读取选中素材的音频。')
  return
end

local function release()
  if accessor then
    r.DestroyAudioAccessor(accessor)
    accessor = nil
  end
end
r.atexit(release)

local start_time = r.GetAudioAccessorStartTime(accessor)
local item_seconds = r.GetMediaItemInfo_Value(item, 'D_LENGTH')
local available = math.min(item_seconds, r.GetAudioAccessorEndTime(accessor) - start_time)
if available < 5 then
  release()
  show('片段太短。请选择至少 5 秒、含有连续节拍的素材。')
  return
end

local duration = math.min(max_seconds, available)
-- Center the analysis in long items to reduce the influence of intros and outros.
start_time = start_time + (available - duration) * 0.5
local frame_count = 1 + math.floor((math.floor(duration * sample_rate) - fft_size) / hop)
local chunk_frames = 24
local buffer = r.new_array(((chunk_frames - 1) * hop + fft_size) * channels)
local spectrum = r.new_array(fft_size)
local window, previous, flux = {}, {}, {{}, {}, {}}
local band_last_bin = {9, 54, 221}
local frame = 0
local take_name = r.GetTakeName(take)
local playrate = r.GetMediaItemTakeInfo_Value(take, 'D_PLAYRATE')
local stretch_markers = r.GetTakeNumStretchMarkers(take)

for i = 1, fft_size do
  window[i] = 0.5 - 0.5 * math.cos(2 * math.pi * (i - 1) / (fft_size - 1))
end
for i = 1, channels do previous[i] = {} end

local function read_chunk()
  local count = math.min(chunk_frames, frame_count - frame)
  local samples = (count - 1) * hop + fft_size
  buffer.clear()
  local status = r.GetAudioAccessorSamples(accessor, sample_rate, channels,
    start_time + frame * hop / sample_rate, samples, buffer)
  if status < 0 then return false end

  for offset = 0, count - 1 do
    local sums = {0, 0, 0}
    local base = offset * hop * channels
    -- Analyze channels separately so opposite-polarity stereo still has onsets.
    for ch = 1, channels do
      local last = previous[ch]
      for i = 1, fft_size do
        spectrum[i] = buffer[base + (i - 1) * channels + ch] * window[i]
      end
      spectrum.fft_real(fft_size, true)

      local first_bin = 2
      for band, last_bin in ipairs(band_last_bin) do
        local rise = 0
        for bin = first_bin, last_bin do
          local real, imag = spectrum[2 * bin + 1], spectrum[2 * bin + 2]
          local energy = math.log(1 + 0.25 * math.sqrt(real * real + imag * imag))
          rise = rise + math.max(0, energy - (last[bin] or energy))
          last[bin] = energy
        end
        sums[band] = sums[band] + rise / ((last_bin - first_bin + 1) * channels)
        first_bin = last_bin + 1
      end
    end
    for band = 1, 3 do flux[band][frame + offset + 1] = sums[band] end
  end
  frame = frame + count
  return true
end

local function onset_envelope()
  local envelope = {}
  local weights = {1.0, 0.8, 0.65}
  for i = 1, frame_count do envelope[i] = 0 end
  for band, values in ipairs(flux) do
    local peak, sum = 0, 0
    for _, value in ipairs(values) do
      peak = math.max(peak, value)
      sum = sum + value
    end
    -- Subtract the local onset floor and keep very quiet bands from dominating.
    local scale = weights[band] / math.max(0.003, sum / frame_count * 5, peak * 0.12)
    local prefix = {[0] = 0}
    for i, value in ipairs(values) do prefix[i] = prefix[i - 1] + value end
    for i, value in ipairs(values) do
      local lo, hi = math.max(1, i - 15), math.min(frame_count, i + 15)
      local baseline = (prefix[hi] - prefix[lo - 1]) / (hi - lo + 1)
      envelope[i] = envelope[i] + math.min(2, math.max(0, value - baseline) * scale)
    end
  end

  local peaks, total = 0, 0
  for i, value in ipairs(envelope) do total = total + value end
  local mean = total / frame_count
  for i = 3, frame_count - 2 do
    local value = envelope[i]
    if value > math.max(0.065, 1.6 * mean) and value > envelope[i - 1]
      and value >= envelope[i + 1] and value >= envelope[i - 2] and value >= envelope[i + 2] then
      peaks = peaks + 1
    end
  end
  if peaks < 4 then return nil end

  -- Reduce sensitivity to a beat period falling between two 10 ms frames.
  local smoothed = {}
  for i, value in ipairs(envelope) do
    local left = envelope[i - 1] or value
    local right = envelope[i + 1] or value
    smoothed[i] = (3 * value + 2 * (left + right)
      + (envelope[i - 2] or left) + (envelope[i + 2] or right)) / 9 - mean
  end
  return smoothed
end

local function refine_peak(values, i)
  local left, center, right = values[i - 1], values[i], values[i + 1]
  local curve = left - 2 * center + right
  if curve >= 0 then return i, center end
  local offset = math.max(-0.5, math.min(0.5, (left - right) / (2 * curve)))
  local peak_height = center + (right - left) * offset / 2 + curve * offset * offset / 2
  return i + offset, peak_height
end

local from_lag = math.floor(60 * frames_per_second / max_bpm)
local to_lag = math.ceil(60 * frames_per_second / min_bpm)
local ac_limit = math.min(4 * to_lag + 4, math.floor(frame_count / 2))
local correlation, squares = {}, {[0] = 0}
local envelope
local next_lag = from_lag - 1

local function estimate()
  local candidates = {}
  local weights = {0.57, 0.25, 0.12, 0.06}
  for lag = from_lag, to_lag do
    local here = correlation[lag]
    if here >= 0.10 and here > correlation[lag - 1] and here >= correlation[lag + 1] then
      local period = refine_peak(correlation, lag)
      local score, total_weight, periods, period_weight = 0, 0, 0, 0
      for multiple, weight in ipairs(weights) do
        local center = math.floor(period * multiple + 0.5)
        if center + 3 <= ac_limit then
          local peak = center
          for bin = center - 2, center + 2 do
            if correlation[bin] > correlation[peak] then peak = bin end
          end
          local refined, strength = refine_peak(correlation, peak)
          score, total_weight = score + weight * strength, total_weight + weight
          if strength > 0.10 then
            local w = weight * strength * multiple
            periods = periods + refined * w / multiple
            period_weight = period_weight + w
          end
        end
      end
      local bpm = 60 * frames_per_second / (periods / period_weight)
      if bpm >= min_bpm - 0.2 and bpm <= max_bpm + 0.2 then
        candidates[#candidates + 1] = {bpm = bpm, score = score / total_weight}
      end
    end
  end
  table.sort(candidates, function(a, b) return a.score > b.score end)
  local best = candidates[1]
  if not best or best.score < 0.20 then return nil end

  -- If a shorter pulse is just as consistent, prefer it to counting every
  -- second or third onset. Keep the other metrical interpretation visible.
  local strongest = best.score
  for _, candidate in ipairs(candidates) do
    local ratio = candidate.bpm / best.bpm
    if candidate.score >= strongest * 0.89 and
      (math.abs(ratio - 2) <= 0.055 or math.abs(ratio - 3) <= 0.075) then
      best = candidate
    end
  end

  local alternate
  for _, candidate in ipairs(candidates) do
    local ratio = math.max(best.bpm, candidate.bpm) / math.min(best.bpm, candidate.bpm)
    if candidate.score >= best.score * 0.62 and math.abs(ratio - 2) <= 0.055 then
      alternate = candidate.bpm
      break
    end
  end

  local weak = best.score < 0.35
  for _, candidate in ipairs(candidates) do
    local ratio = math.max(best.bpm, candidate.bpm) / math.min(best.bpm, candidate.bpm)
    local harmonic = math.abs(ratio - 2) < 0.06 or math.abs(ratio - 3) < 0.08
    if ratio > 1.05 and not harmonic and candidate.score >= best.score * 0.93 then weak = true end
  end
  return best.bpm, alternate, weak
end

local function analyze(deadline)
  while frame < frame_count and r.time_precise() < deadline do
    if not r.ValidatePtr2(project, take, 'MediaItem_Take*') or r.AudioAccessorStateChanged(accessor) then
      release()
      show('分析期间素材发生变化。请重新选中素材再试。')
      return
    end
    if not read_chunk() then
      release()
      show('读取音频失败。请确认素材在线且能在 REAPER 中播放。')
      return
    end
  end
  if frame < frame_count then return true end

  if accessor then
    release()
    envelope = onset_envelope()
    if not envelope then
      show('未检测到稳定的节拍。请试试鼓点清楚、节奏一致的片段。')
      return
    end
    for i, value in ipairs(envelope) do squares[i] = squares[i - 1] + value * value end
  end

  while next_lag <= ac_limit and r.time_precise() < deadline do
    local lag = next_lag
    local last = frame_count - lag
    local product = 0
    for i = 1, last do product = product + envelope[i] * envelope[i + lag] end
    local norm = math.sqrt(squares[last] * (squares[frame_count] - squares[lag]))
    correlation[lag] = norm > 0 and product / norm or 0
    next_lag = next_lag + 1
  end
  if next_lag <= ac_limit then return true end

  local bpm, alternate, weak = estimate()
  if not bpm then
    show('未检测到稳定的节拍。请试试鼓点清楚、节奏一致的片段。')
    return
  end

  local message = ('主节奏约 %.1f BPM'):format(bpm)
  if alternate then message = message .. ('\n另一种数拍方式约 %.1f BPM'):format(alternate) end
  if weak then message = message .. '\n节拍不够稳定，结果仅供参考。' end
  if math.abs(playrate - 1) > 0.001 or stretch_markers > 0 then
    message = message .. '\n按素材在时间线上的速度测量。'
  end
  if available > max_seconds then message = message .. '\n分析范围为素材中间 120 秒。' end
  show(message .. '\n\n' .. take_name)
end

local function step()
  local ok, detail = pcall(analyze, r.time_precise() + work_budget)
  if not ok then
    release()
    show('分析失败。\n' .. tostring(detail))
  elseif detail then
    r.defer(step)
  end
end
r.defer(step)
