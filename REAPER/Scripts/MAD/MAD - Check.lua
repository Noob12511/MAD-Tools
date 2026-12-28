-- @description MAD Tools - Check REAPER APIs (read only)
local groups={
  ["item2midi"]="CountSelectedMediaItems CreateNewMIDIItemInProj GetActiveTake GetMediaItemInfo_Value GetMediaItemTake_Track GetMediaItemTakeInfo_Value GetMediaTrackInfo_Value GetSelectedMediaItem GetSelectedTrack GetTrack GetTrackMediaItem GetTrackNumMediaItems InsertTrackAtIndex MIDI_GetPPQPosFromProjTime MIDI_InsertNote MIDI_Sort SetMediaTrackInfo_Value ShowConsoleMsg Undo_BeginBlock2 Undo_EndBlock2 UpdateArrange",
  ["midi2item"]="AddMediaItemToTrack AddTakeToMediaItem CountSelectedMediaItems CountSelectedTracks CountTrackMediaItems GetActiveTake GetMediaItemInfo_Value GetMediaItemTake_Source GetMediaItemTakeInfo_Value GetMediaItemTrack GetMediaSourceLength GetMediaTrackInfo_Value GetSelectedMediaItem GetSelectedTrack GetTrack GetTrackMediaItem InsertTrackAtIndex MIDI_CountEvts MIDI_GetNote MIDI_GetPPQPosFromProjQN MIDI_GetPPQPosFromProjTime MIDI_GetProjQNFromPPQPos MIDI_GetProjTimeFromPPQPos PreventUIRefresh SetMediaItemLength SetMediaItemPosition SetMediaItemTakeInfo_Value SetMediaTrackInfo_Value ShowConsoleMsg TakeIsMIDI TrackList_AdjustWindows Undo_BeginBlock2 Undo_EndBlock2 UpdateArrange",
  ["midi2item(drum)"]="AddMediaItemToTrack AddTakeToMediaItem CountSelectedMediaItems GetActiveTake GetMediaItemInfo_Value GetMediaItemTake_Source GetMediaItemTake_Track GetMediaSourceLength GetMediaTrackInfo_Value GetSelectedMediaItem GetSelectedTrack GetTrack GetTrackMediaItem GetTrackNumMediaItems InsertTrackAtIndex MIDI_CountEvts MIDI_GetNote MIDI_GetProjQNFromPPQPos SetMediaItemLength SetMediaItemPosition SetMediaTrackInfo_Value ShowConsoleMsg TakeIsMIDI TimeMap2_QNToTime Undo_BeginBlock2 Undo_EndBlock2 UpdateArrange",
  ["给选中鼓点装入采样"]="AddTakeToMediaItem CountSelectedMediaItems CountSelectedTracks CountTrackMediaItems GetMediaSourceLength GetSelectedMediaItem GetSelectedTrack GetSetMediaItemInfo_String GetSetMediaItemTakeInfo_String GetTrackMediaItem GetUserFileNameForRead PCM_Source_CreateFromFile PCM_Source_Destroy PreventUIRefresh SetActiveTake SetMediaItemInfo_Value SetMediaItemTake_Source ShowMessageBox Undo_BeginBlock2 Undo_DoUndo2 Undo_EndBlock2 UpdateArrange UpdateItemInProject",
  ["Detect BPM of selected item"]="atexit AudioAccessorStateChanged CountSelectedMediaItems CreateTakeAudioAccessor defer DestroyAudioAccessor EnumProjects GetActiveTake GetAudioAccessorEndTime GetAudioAccessorSamples GetAudioAccessorStartTime GetMediaItemInfo_Value GetMediaItemTake_Source GetMediaItemTakeInfo_Value GetMediaSourceNumChannels GetSelectedMediaItem GetTakeName GetTakeNumStretchMarkers new_array ShowMessageBox TakeIsMIDI time_precise ValidatePtr2",
  ["OTM - Export selected MIDI item"]="CountSelectedMediaItems CountTempoTimeSigMarkers defer EnumProjects file_exists genGuid GetActiveTake GetMediaItemInfo_Value GetMousePosition GetProjectPath GetSelectedMediaItem GetTakeName GetTempoTimeSigMarker GetUserInputs MIDI_CountEvts MIDI_GetAllEvts MIDI_GetNote MIDI_GetPPQPosFromProjTime MIDI_GetProjQNFromPPQPos RecursiveCreateDirectory ShowMessageBox TakeIsMIDI time_precise TimeMap_GetTimeSigAtTime TimeMap2_timeToQN TrackCtl_SetToolTip",
  ["MSST_Local"]="AddMediaItemToTrack AddTakeToMediaItem CountSelectedMediaItems CountTakeEnvelopes defer DeleteTrack DeleteTrackMediaItem EnumProjects ExecProcess file_exists genGuid GetActiveTake GetCursorPositionEx GetExtState GetItemStateChunk GetMediaItemInfo_Value GetMediaItemTake_Source GetMediaItemTakeInfo_Value GetMediaItemTrack GetMediaSourceFileName GetMediaSourceLength GetMediaSourceNumChannels GetMediaSourceParent GetMediaSourceType GetMediaTrackInfo_Value GetMousePosition GetProjectPathEx GetResourcePath GetSelectedMediaItem GetSetMediaItemTakeInfo_String GetSetMediaTrackInfo_String GetTakeNumStretchMarkers GetTakeStretchMarker GetTakeStretchMarkerSlope GetTrack GetUserFileNameForRead InsertTrackInProject IsMediaItemSelected Main_OnCommandEx MB PCM_Source_CreateFromFile PCM_Source_Destroy RecursiveCreateDirectory SetActiveTake SetExtState SetMediaItemInfo_Value SetMediaItemTake_Source SetMediaItemTakeInfo_Value TakeFX_GetCount TakeIsMIDI time_precise TrackList_AdjustWindows Undo_BeginBlock2 Undo_EndBlock2 UpdateArrange UpdateItemInProject ValidatePtr ValidatePtr2",
  ["RapGrid"]="AddMediaItemToTrack atexit AudioAccessorUpdate ColorToNative CountMediaItems CountSelectedMediaItems CountTakeEnvelopes CountTakes CountTempoTimeSigMarkers CountTrackMediaItems CountTracks CreateTakeAudioAccessor CreateTrackSend defer DeleteTrack DestroyAudioAccessor EnumProjects ExecProcess file_exists genGuid GetActiveTake GetAudioAccessorSamples GetAudioAccessorStartTime GetCursorPosition GetExtState GetItemStateChunk GetMediaItem GetMediaItemInfo_Value GetMediaItemTake_Source GetMediaItemTakeInfo_Value GetMediaItemTrack GetMediaSourceNumChannels GetMediaTrackInfo_Value GetPlayPosition GetPlayPositionEx GetPlayState GetPlayStateEx GetResourcePath GetSelectedMediaItem GetSet_ArrangeView2 GetSet_LoopTimeRange2 GetSetMediaItemInfo_String GetSetMediaItemTakeInfo_String GetSetMediaTrackInfo_String GetSetRepeatEx GetTakeNumStretchMarkers GetTempoTimeSigMarker GetTrack GetTrackGUID GetTrackMediaItem GetUserInputs InsertTrackAtIndex Master_GetTempo new_array OnPlayButtonEx OnStopButtonEx PreventUIRefresh SelectAllMediaItems SetEditCurPos2 SetExtState SetItemStateChunk SetMediaItemInfo_Value SetMediaItemSelected SetMediaItemTakeInfo_Value SetMediaTrackInfo_Value SetTakeMarker SetTakeStretchMarker ShowConsoleMsg TakeIsMIDI time_precise TimeMap_GetMeasureInfo TimeMap2_QNToTime TimeMap2_timeToBeats TimeMap2_timeToQN TrackList_AdjustWindows Undo_BeginBlock2 Undo_DoUndo2 Undo_EndBlock2 UpdateArrange ValidatePtr2",
  ["msstclock"]="CountSelectedMediaItems GetSelectedMediaItem GetActiveTake GetMediaItemTake_Source GetMediaSourceFileName GetMediaItemInfo_Value GetMediaItemTakeInfo_Value GetTakeNumStretchMarkers GetTakeStretchMarker GetTakeStretchMarkerSlope GetSetMediaItemTakeInfo_String GetTakeName",
  ["reaper_madfades"]="EnumProjects CountSelectedMediaItems GetSelectedMediaItem GetItemFromPoint IsMediaItemSelected GetActiveTake GetMediaItemTrack GetMediaTrackInfo_Value TakeIsMIDI ValidatePtr2 SetMediaItemSelected GetMediaItemInfo_Value SetMediaItemInfo_Value Undo_BeginBlock2 Undo_EndBlock2 UpdateArrange PreventUIRefresh",
}
local r=reaper
local notes={r.GetAppVersion().." / "..r.GetOS().." / ".._VERSION}
local count,unique=0,{}
for k,v in pairs(groups) do
 local missing={}
 for api in v:gmatch("%S+") do
  if not unique[api] then count=count+1; unique[api]=true end
  if type(r[api])~='function' and not (r.APIExists and r.APIExists(api)) then
   if api=='InsertTrackInProject' and r.InsertTrackAtIndex then
    notes[#notes+1]='MSST 将使用旧版插轨接口，分离期间请保持原工程在前台。'
   elseif api=='SetTakeMarker' then
    notes[#notes+1]='RapGrid 将省略听感落点标记。'
   else missing[#missing+1]=api end
  end
 end
 notes[#notes+1]=k.."  "..(#missing==0 and "OK" or ("缺少 "..table.concat(missing,", ")))
end
notes[#notes+1]="共检查 "..count.." 个接口。未验证媒体、原生扩展加载或模型。"
if not (string.pack and string.unpack) then notes[#notes+1]="缺少 string.pack / unpack。" end
if r.GetOS()~='Win64' then notes[#notes+1]="本包的原生 DLL 只适配 Windows x64。" end
if r.NamedCommandLookup('_MAD_ALTERNATE_ITEMS')==0 or r.NamedCommandLookup('_MAD_COPY_FADES')==0 then
 notes[#notes+1]="隔选或淡化复制动作未注册。如未安装 reaper_madfades.dll 可忽略。"
elseif r.NamedCommandLookup('_MAD_LINK_FADES')~=0 then
 notes[#notes+1]="检测到旧版淡化联动动作。请检查 UserPlugins 是否还加载了旧版扩展。"
end
local msg=table.concat(notes,"\n")
if ...=="audit" then return msg end
r.MB(msg,"MAD Tools · 接口检查",0)
