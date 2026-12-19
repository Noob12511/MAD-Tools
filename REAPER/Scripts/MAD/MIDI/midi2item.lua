--[[
    midi2item by ePi

    使い方
        MIDIアイテムを選択した状態で実行すると,子トラックにノーツの長さ・ピッチに対応した空のアイテムを生成します.
        和音は自動でトラックを分割します.
    
    ライセンス(License)
        The MIT License
        Copyright (C) 2021 ePi

        Permission is hereby granted, free of charge, to any person obtaining a copy ofthis software and associated documentation files (the "Software"),
        to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
        and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,DAMAGES OR OTHER LIABILITY,
        WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

    更新履歴
        v1 20/01/07
            公開

        v1.0.1 20/03/17
            エラー処理をxpcallでやるように変更

        v1.1 20/03/24
            同一トラックにあるMIDIアイテムが全く違うトラック群に展開されてしまう問題を修正
            MIDIアイテムのループを行ったとき2回目以降のループがアイテムにならなかった問題を修正
            その他コードの修正

        v1.1.1 20/03/29
            トラックの親子関係を正しく設定できていなかったので修正

        v1.1.2 21/06/12
            不完全なループの開始をした時に挙動がおかしくなるのを修正
            
        v1.2 22/04/12
            アイテムを選択していないときは選択中のトラックを使用することにした

]]

local R = reaper
local project = 0
local referencePitch = 72
-- Project-time conversions can differ by a rounding error at a shared edge.
local timeEpsilon = 1e-9

local function selectedMidiByTrack()
    local groups = {}
    local indices = {}
    local function addItem(item)
        local take = R.GetActiveTake(item)
        if not take or not R.TakeIsMIDI(take) then return end

        local track = R.GetMediaItemTrack(item)
        local index = R.GetMediaTrackInfo_Value(track, "IP_TRACKNUMBER")
        if not groups[index] then
            groups[index] = {}
            indices[#indices + 1] = index
        end
        local items = groups[index]
        items[#items + 1] = {item = item, take = take}
    end

    local selectedCount = R.CountSelectedMediaItems(project)
    if selectedCount > 0 then
        for i = 0, selectedCount - 1 do
            addItem(R.GetSelectedMediaItem(project, i))
        end
    else
        for i = 0, R.CountSelectedTracks(project) - 1 do
            local track = R.GetSelectedTrack(project, i)
            for j = 0, R.CountTrackMediaItems(track) - 1 do
                addItem(R.GetTrackMediaItem(track, j))
            end
        end
    end

    table.sort(indices)
    return groups, indices
end

local function loopLengthPPQ(take)
    local length, isQN = R.GetMediaSourceLength(R.GetMediaItemTake_Source(take))
    if length <= 0 then return 0 end

    -- Source length is measured before applying the take's playback rate.
    local duration = length / R.GetMediaItemTakeInfo_Value(take, "D_PLAYRATE")
    if isQN then
        local sourceStartQN = R.MIDI_GetProjQNFromPPQPos(take, 0)
        return R.MIDI_GetPPQPosFromProjQN(take, sourceStartQN + duration)
    end
    local sourceStartTime = R.MIDI_GetProjTimeFromPPQPos(take, 0)
    return R.MIDI_GetPPQPosFromProjTime(take, sourceStartTime + duration)
end

local function collectNotes(notes, item, take)
    local _, count = R.MIDI_CountEvts(take)
    if count == 0 then return end

    local itemStart = R.GetMediaItemInfo_Value(item, "D_POSITION")
    local itemEnd = itemStart + R.GetMediaItemInfo_Value(item, "D_LENGTH")
    local startPPQ = R.MIDI_GetPPQPosFromProjTime(take, itemStart)
    local endPPQ = R.MIDI_GetPPQPosFromProjTime(take, itemEnd)
    local loopLength = 0
    if R.GetMediaItemInfo_Value(item, "B_LOOPSRC") ~= 0 then
        loopLength = loopLengthPPQ(take)
    end

    for i = 0, count - 1 do
        local ok, _, muted, noteStart, noteEnd, _, pitch = R.MIDI_GetNote(take, i)
        if ok and not muted and noteEnd > noteStart then
            local firstLoop, lastLoop = 0, 0
            if loopLength > 0 then
                firstLoop = math.max(0, math.floor((startPPQ - noteEnd) / loopLength) + 1)
                lastLoop = math.ceil((endPPQ - noteStart) / loopLength) - 1
            end
            for loop = firstLoop, lastLoop do
                local offset = loop * loopLength
                local startTime = math.max(itemStart, R.MIDI_GetProjTimeFromPPQPos(take, noteStart + offset))
                local endTime = math.min(itemEnd, R.MIDI_GetProjTimeFromPPQPos(take, noteEnd + offset))
                if endTime - startTime > timeEpsilon then
                    notes[#notes + 1] = {startTime = startTime, endTime = endTime, pitch = pitch - referencePitch}
                end
            end
        end
    end
end

local function splitOverlaps(notes)
    table.sort(notes, function(a, b)
        if a.startTime ~= b.startTime then return a.startTime < b.startTime end
        if a.endTime ~= b.endTime then return a.endTime < b.endTime end
        return a.pitch > b.pitch
    end)

    local lanes = {}
    for _, note in ipairs(notes) do
        local index = 1
        while lanes[index] and lanes[index][#lanes[index]].endTime - note.startTime > timeEpsilon do
            index = index + 1
        end
        local lane = lanes[index]
        if not lane then
            lane = {}
            lanes[index] = lane
        end
        lane[#lane + 1] = note
    end
    return lanes
end

local function createItems(parentIndex, lanes)
    local parent = R.GetTrack(project, parentIndex - 1)
    local folderDepth = R.GetMediaTrackInfo_Value(parent, "I_FOLDERDEPTH")
    R.SetMediaTrackInfo_Value(parent, "I_FOLDERDEPTH", 1)

    for i, lane in ipairs(lanes) do
        local index = parentIndex + i - 1
        R.InsertTrackAtIndex(index, false)
        local track = R.GetTrack(project, index)
        if i == #lanes then
            R.SetMediaTrackInfo_Value(track, "I_FOLDERDEPTH", folderDepth - 1)
        end
        for _, note in ipairs(lane) do
            local item = R.AddMediaItemToTrack(track)
            local take = R.AddTakeToMediaItem(item)
            R.SetMediaItemPosition(item, note.startTime, false)
            R.SetMediaItemLength(item, note.endTime - note.startTime, false)
            R.SetMediaItemTakeInfo_Value(take, "D_PITCH", note.pitch)
        end
    end
end

local editing = false
local ok, err = xpcall(function()
    local groups, indices = selectedMidiByTrack()
    if #indices == 0 then
        R.ShowConsoleMsg("midi2item: Select a MIDI item, or select a MIDI track with no items selected.\n")
        return
    end

    local output = {}
    -- Insert from the bottom up so earlier track indices remain valid.
    for i = #indices, 1, -1 do
        local index = indices[i]
        local notes = {}
        for _, entry in ipairs(groups[index]) do
            collectNotes(notes, entry.item, entry.take)
        end
        if #notes > 0 then
            output[#output + 1] = {parentIndex = index, lanes = splitOverlaps(notes)}
        end
    end
    if #output == 0 then return end

    R.Undo_BeginBlock2(project)
    R.PreventUIRefresh(1)
    editing = true
    for _, entry in ipairs(output) do
        createItems(entry.parentIndex, entry.lanes)
    end
end, debug.traceback)

if editing then
    R.PreventUIRefresh(-1)
    R.TrackList_AdjustWindows(false)
    R.UpdateArrange()
    R.Undo_EndBlock2(project, "midi2item work", -1)
end
if not ok then R.ShowConsoleMsg("midi2item: " .. err .. "\n") end
