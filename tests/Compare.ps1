# Compare the same labeled or historical sample against two independently compiled source trees.
[CmdletBinding()]param([string]$Previous='', [switch]$Replay, [switch]$Ordinal, [string]$Until='', [switch]$Extra, [switch]$Sequence)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$opts=@('/nologo','/codepage:65001','/optimize+','/platform:anycpu','/r:System.Core.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Xaml.dll','/r:System.Security.dll','/r:System.IO.Compression.dll')
$opts+=@('WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes')|ForEach-Object{"/r:$fw\WPF\$_.dll"}
$versions=@()
if($Previous){$versions+=@( (Resolve-Path -LiteralPath $Previous).Path )}
$versions+=@($root)
$bench=@(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter 'QualityBench*.cs'|ForEach-Object {$_.FullName})
$build=Join-Path $root 'build-quality'
if(!(Test-Path -LiteralPath $build)){$null=New-Item -ItemType Directory -Path $build}
if((Get-Item -LiteralPath $build).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Invalid build directory'}
foreach($base in $versions){
    $v=if($root -eq $base){'44'}else{'43'}
    $cmd=@()
    if($v -eq '43'){$cmd+='/define:V43'}
    $src=@(Get-ChildItem -LiteralPath (Join-Path $base 'src') -File -Filter '*.cs'|ForEach-Object {$_.FullName})
    $exe=Join-Path $build ('Quality'+$v+'.exe')
    $entry=if($Sequence){'Lens.SequenceExam'}else{'Lens.QualityBench'}
    & "$fw\csc.exe" @opts @cmd /target:exe "/main:$entry" "/out:$exe" @src @bench
    if($LASTEXITCODE){throw 'Compilation failed'}
    $vars=@()
    if($Replay){$vars+='--quality-replay'}
    if($Ordinal){$vars+='--ordinal'}
    if($Until){$vars+="--until=$Until"}
    if($Extra){$vars+='--extra'}
    Write-Output "Bench v$v"
    & $exe @vars
    if($LASTEXITCODE){throw 'Evaluation failed'}
}
