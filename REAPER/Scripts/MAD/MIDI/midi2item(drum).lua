--[[
    midi2item(drum) by ePi

    使い方
        MIDIアイテムを選択した状態で実行すると,子トラックにピッチごとにトラックを分けて,ノーツの長さに対応した空のアイテムを生成します.
    
    ライセンス(License)
        The MIT License
        Copyright (C) 2020 ePi

        Permission is hereby granted, free of charge, to any person obtaining a copy ofthis software and associated documentation files (the "Software"),
        to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense,
        and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,DAMAGES OR OTHER LIABILITY,
        WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

    更新履歴
        v1 20/03/17
            公開

        v1.1 20/03/24
            同一トラックにあるMIDIアイテムが全く違うトラック群に展開されてしまう問題を修正
            MIDIアイテムのループを行ったとき2回目以降のループがアイテムにならなかった問題を修正
            その他コードの修正

        v1.1.1 20/03/29
            CE修正 どうしてテストしてなかったんですか
            トラックの親子関係が正しく設定できていなかったので修正

        v1.1.2 21/06/12
            不完全なループの開始をした時に挙動がおかしくなるのを修正

        v1.2 22/04/12
            アイテムを選択していないときは選択中のトラックを使用することにした
]]

local R=reaper
local function print(str,...)
    R.ShowConsoleMsg(string.format(tostring(str).."\n",...))
end

local function createNewItem(track,st,ed)
    local mi=R.AddMediaItemToTrack(track)
    local take=R.AddTakeToMediaItem(mi)
    R.SetMediaItemPosition(mi,st,false)
    R.SetMediaItemLength(mi,ed-st,false)
    return mi
end

local proj=0
R.Undo_BeginBlock2(proj)

xpcall(function()

local tracks={}
for i=0,R.CountSelectedMediaItems(proj)-1 do
    local item=R.GetSelectedMediaItem(proj,i)
    local take=R.GetActiveTake(item)
    if(R.TakeIsMIDI(take))then
        local track=R.GetMediaItemTake_Track(take)
        local idx=R.GetMediaTrackInfo_Value(track,"IP_TRACKNUMBER")
        if(tracks[idx]==nil)then tracks[idx]={} end
        table.insert(
            tracks[idx],
            {
                item=item,
                take=take
            }
        )
    end
end

if(next(tracks)==nil)then
    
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
            if(R.TakeIsMIDI(take))then
                local track=R.GetMediaItemTake_Track(take)
                local idx=R.GetMediaTrackInfo_Value(track,"IP_TRACKNUMBER")
                if(tracks[idx]==nil)then tracks[idx]={} end
                table.insert(
                    tracks[idx],
                    {
                        item=item,
                        take=take
                    }
                )
            end
        end
    end

    if(next(tracks)==nil)then
        error("アイテム、もしくは有効なトラックが選択されていません.")
    end
end

for i,items in (function(t)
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
end)(tracks) do
    local pitches={}

    for i,v in ipairs(items) do
        local item_st=R.GetMediaItemInfo_Value(v.item,"D_POSITION")
        local item_ed=item_st+R.GetMediaItemInfo_Value(v.item,"D_LENGTH")
        local take=v.take
        local source_length=R.GetMediaSourceLength(R.GetMediaItemTake_Source(take))

        for nc=0,select(2,R.MIDI_CountEvts(take))-1 do
            local ret,_,_,st_ppq,ed_ppq,_,pitch,_=R.MIDI_GetNote(take,nc)
            if(ret==false)then goto CONTINUE end
            if(pitches[pitch]==nil)then pitches[pitch]={}end
            local st_qn=R.MIDI_GetProjQNFromPPQPos(take,st_ppq)
            local ed_qn=R.MIDI_GetProjQNFromPPQPos(take,ed_ppq)

            local note={
                R.TimeMap2_QNToTime(proj,st_qn),
                R.TimeMap2_QNToTime(proj,ed_qn)
            }

            if(note[2]<=item_st)then
                st_qn=st_qn+source_length
                ed_qn=ed_qn+source_length
                note[1]=R.TimeMap2_QNToTime(proj,st_qn)
                note[2]=R.TimeMap2_QNToTime(proj,ed_qn)
            elseif(note[1]<item_st)then
                note[1]=item_st
            end
            
            while(true)do
                if(item_ed<=note[1])then break end
                if(item_ed<note[2])then note[2]=item_ed table.insert(pitches[pitch],note) break end
                table.insert(pitches[pitch],note)
                st_qn=st_qn+source_length
                ed_qn=ed_qn+source_length
                note={
                    R.TimeMap2_QNToTime(proj,st_qn),
                    R.TimeMap2_QNToTime(proj,ed_qn)
                }
            end

            ::CONTINUE::
        end
    end

    local tr_c=0
    for pitch,notes in pairs(pitches) do
        local idx=i+tr_c
        R.InsertTrackAtIndex(idx,false)
        local track=R.GetTrack(proj,idx)
        for _,note in ipairs(notes) do
            createNewItem(track,note[1],note[2])
        end
        tr_c=tr_c+1
    end

    local parent=R.GetTrack(proj,i-1)
    local depth=R.GetMediaTrackInfo_Value(parent,"I_FOLDERDEPTH")
    R.SetMediaTrackInfo_Value(parent,"I_FOLDERDEPTH",1)
    R.SetMediaTrackInfo_Value(R.GetTrack(proj,i+tr_c-1),"I_FOLDERDEPTH",depth-1)
end

end,function(err)
    print("エラーが発生しました:\n%s",err)
end)

R.UpdateArrange()

reaper.Undo_EndBlock2(proj,"midi2item(drum) work",-1)