--[[
    item2midi by ePi

    使い方
        アイテムを選択した状態で実行すると,子トラックにアイテムの長さ・ピッチに対応したMIDIアイテムを生成します.
        連続した、親子関係が同一のトラックがあれば1つのMIDIアイテムに統合します.
    
    ライセンス(License)
        The MIT License
        Copyright (C) 2022 ePi

        Permission is hereby granted, free of charge, to any person obtaining a copy ofthis software and associated documentation files (the "Software"),
        to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
        and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,DAMAGES OR OTHER LIABILITY,
        WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

    更新履歴
        v1 22/04/10
            公開

        v1.1 22/04/12
            アイテムを選択していないときは選択中のトラックを使用することにした

]]
local R=reaper
local function print(...)
    local t={...}
    for k,v in pairs(t)do t[k]=tostring(v) end
    R.ShowConsoleMsg(table.concat(t,"\t").."\n")
end

local proj=0
R.Undo_BeginBlock2(proj)

xpcall(function()

local items={}
local track_ids={}
for i=0,R.CountSelectedMediaItems(proj)-1 do
    local item=R.GetSelectedMediaItem(proj,i)
    local take=R.GetActiveTake(item)
    local track=R.GetMediaItemTake_Track(take)
    local idx=R.GetMediaTrackInfo_Value(track,"IP_TRACKNUMBER")
    if(items[idx]==nil)then
        items[idx]={}
        table.insert(track_ids,idx)
    end
    table.insert(
        items[idx],
        {
            item=item,
            take=take,
        }
    )
end

if(next(items)==nil)then
    for _,track in(function(proj)
        local i=-1
        local function f(_,k)
            i=i+1
            local track=R.GetSelectedTrack(proj,i)
            if(track==nil)then return nil,nil end
            return i,track
        end
        return f
    end)(proj)do
        local n=R.GetTrackNumMediaItems(track)
        for i=0,n-1 do
            local item=R.GetTrackMediaItem(track,i)

            local take=R.GetActiveTake(item)
            local track=R.GetMediaItemTake_Track(take)
            local idx=R.GetMediaTrackInfo_Value(track,"IP_TRACKNUMBER")
            if(items[idx]==nil)then
                items[idx]={}
                table.insert(track_ids,idx)
            end
            table.insert(
                items[idx],
                {
                    item=item,
                    take=take,
                }
            )
        end
    end

    if(next(items)==nil)then
        error("アイテム、もしくは有効なトラックが選択されていません.")
    end
end

table.sort(track_ids)

local track_units={}
do
    local last_track_id=-1
    for _,track_id in ipairs(track_ids)do
        local current_track=R.GetTrack(proj,track_id-1)
        if(last_track_id+1==track_id)then
            table.insert(track_units[#track_units],track_id)
            if(R.GetMediaTrackInfo_Value(current_track,"I_FOLDERDEPTH")~=0)then
                track_id=-math.huge
            end
        else
            track_units[#track_units+1]={track_id}
        end
    
        last_track_id=track_id
    end
end

local units={}
for _,track_unit in ipairs(track_units)do
    local unit={}
    local unit_id=-math.huge
    for _,track in ipairs(track_unit)do
        unit_id=math.max(unit_id,track)
        for _,item in ipairs(items[track])do
            table.insert(unit,item)
        end
    end
    units[unit_id]=unit
end

for track_idx,items in (function(t)
    local kt={}
    for k,v in pairs(t)do table.insert(kt,k) end
    table.sort(kt)
    local i=#kt+1
    local function itr(t,k)
        if(i<1)then return nil end
        i=i-1
        return kt[i],t[kt[i]]
    end
    return itr,t
end)(units) do
    local notes={}
    local midi_st=math.huge
    local midi_ed=-math.huge
    for i,v in ipairs(items)do
        local item_st=R.GetMediaItemInfo_Value(v.item,"D_POSITION")
        local item_ed=item_st+R.GetMediaItemInfo_Value(v.item,"D_LENGTH")
        local pitch=R.GetMediaItemTakeInfo_Value(v.take,"D_PITCH")
        table.insert(notes,{item_st,item_ed,pitch})
        midi_st=math.min(midi_st,item_st)
        midi_ed=math.max(midi_ed,item_ed)
    end

    R.InsertTrackAtIndex(track_idx,false)
    local track=R.GetTrack(proj,track_idx)
    local item=R.CreateNewMIDIItemInProj(track,midi_st,midi_ed)
    local midi=R.GetActiveTake(item)
    
    for i,v in ipairs(notes)do
        local st_ppq=R.MIDI_GetPPQPosFromProjTime(midi,v[1])
        local ed_ppq=R.MIDI_GetPPQPosFromProjTime(midi,v[2])
        R.MIDI_InsertNote(midi,false,false,st_ppq,ed_ppq,0,math.floor(v[3]+.5)+72,127,false)
    end
    R.MIDI_Sort(midi)

    local parent=R.GetTrack(proj,track_idx-1)
    local depth=R.GetMediaTrackInfo_Value(parent,"I_FOLDERDEPTH")
    R.SetMediaTrackInfo_Value(parent,"I_FOLDERDEPTH",1)
    R.SetMediaTrackInfo_Value(R.GetTrack(proj,track_idx),"I_FOLDERDEPTH",depth-1)
end

end,function(err)
    print("エラーが発生しました:\n\n%s",err)
end)
R.UpdateArrange()

R.Undo_EndBlock2(proj,"item2midi work",-1)