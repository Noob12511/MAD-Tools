param([string]$VegasDir,[string]$NAudioDir)
$ErrorActionPreference='Stop'
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if(!(Test-Path -LiteralPath $compiler)){throw "Missing .NET Framework 4 x64 compiler"}
if(!$VegasDir){
 $found=@(Get-ChildItem "$env:ProgramFiles\VEGAS\*\ScriptPortal.Vegas.dll" -File -ErrorAction SilentlyContinue)
 if($found.Count -ne 1){$found.FullName;throw "Specify -VegasDir with the intended VEGAS program folder"}
 $VegasDir=$found[0].DirectoryName
}
$api=(Get-Item -LiteralPath (Join-Path $VegasDir 'ScriptPortal.Vegas.dll')).FullName
$version=[Reflection.AssemblyName]::GetAssemblyName($api).Version
if(!$NAudioDir -and (Test-Path "$PSScriptRoot\NAudio\NAudio.Core.dll")){$NAudioDir=Join-Path $PSScriptRoot 'NAudio'}
if(!$NAudioDir){
 $docs=[Environment]::GetFolderPath('MyDocuments')
 $NAudioDir=Join-Path $VegasDir 'Script Menu\DLL'
 foreach($p in @($env:MAD_NAUDIO,$NAudioDir,"$docs\Vegas Script Menu\DLL","$docs\OtmHelper\DLL","$docs\Vegas Application Extensions")){
  if($p -and (Test-Path -LiteralPath "$p\NAudio.Midi.dll") -and (Test-Path -LiteralPath "$p\NAudio.Core.dll")){$NAudioDir=$p;break}
 }
}
$src=Join-Path $PSScriptRoot 'Source'
$out=Join-Path $PSScriptRoot ("Build-"+$version+"-"+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -Path $out -ItemType Directory|Out-Null
$modules=[ordered]@{MultiEdit="MadMultiEdit";QuickReplace="QuickReplace";QuickNest="QuickNest";MotionPath="BezierMotionPath";OtmHelperTimeline="OtmHelperTimeline";QuickRoto="QuickRotoCommand"}
$report=@("Target API $version (compile check only)")
$failed=0
foreach($mod in $modules.Keys){
 $folder=Join-Path $src $mod
 $files=@(Get-ChildItem -LiteralPath $folder -File -Filter '*.cs'|ForEach-Object FullName)
 if(!$files.Count){throw "Missing source $mod"}
 $refs=@('/nologo','/optimize+','/target:library','/codepage:65001',"/r:$api")
 if($mod -eq 'OtmHelperTimeline'){
    $refs+='/r:System.Web.Extensions.dll'
    $refs+='/r:System.IO.Compression.dll'
    $ns=Join-Path (Split-Path $compiler) 'netstandard.dll'
    if(Test-Path $ns){$refs+="/r:$ns"}
    $deps=@('NAudio.Core.dll','NAudio.Midi.dll')|ForEach-Object {Join-Path $NAudioDir $_}
    if(@($deps|Where-Object {!(Test-Path -LiteralPath $_)}).Count){$report+="SKIP $mod - missing NAudio.Core/Midi";$failed++;continue}
    foreach($dep in $deps){$refs+="/r:$dep";$report+=([Reflection.AssemblyName]::GetAssemblyName($dep).FullName)}
 }
 if($mod -eq 'QuickRoto'){
    $file=Join-Path $folder "Quick Roto.cs"
    $scriptTest=Join-Path $out 'QuickRoto.script.check'
    $notes=& $compiler @refs "/out:$scriptTest" $file
    if($LASTEXITCODE -ne 0){$report+="FAIL Quick Roto.cs";$report+=$notes;$failed++;continue}
    $files=@(Join-Path $folder "QuickRotoCommand.cs")
 }
 $dest=Join-Path $out ($modules[$mod]+'.dll')
 $notes=& $compiler @refs "/out:$dest" @files
 if($LASTEXITCODE -ne 0){$report+="FAIL $mod";$report+=$notes;$failed++}else{$report+="OK $mod";$report+=$notes}
}
$report|Set-Content (Join-Path $out 'check.txt') -Encoding UTF8
$report
"Build output: $out"
if($failed){exit 1}
