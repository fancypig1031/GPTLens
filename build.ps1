param([switch]$Test,[switch]$CompileTests,[switch]$CompileProbe,[string]$OutDir="build")
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if(!(Test-Path "$fw\csc.exe")){$fw="$env:WINDIR\Microsoft.NET\Framework\v4.0.30319"}
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
Add-Type -AssemblyName System.Drawing
$bmp=[Drawing.Bitmap]::new(64,64)
$g=[Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode='AntiAlias'
$path=[Drawing.Drawing2D.GraphicsPath]::new()
foreach($corner in @(@(1,1,180),@(31,1,270),@(31,31,0),@(1,31,90))){$path.AddArc($corner[0],$corner[1],32,32,$corner[2],90)}
$path.CloseFigure()
$g.FillPath([Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#65E6BE')),$path)
$pen=[Drawing.Pen]::new([Drawing.ColorTranslator]::FromHtml('#11272A'),5)
$pen.LineJoin='Round'
$pen.StartCap='Round'
$pen.EndCap='Round'
$g.DrawLines($pen,[Drawing.Point[]]@('10,33','20,33','26,16','36,48','43,30','54,30'))
$ico=[Drawing.Icon]::FromHandle($bmp.GetHicon())
$output=[IO.File]::Create((Join-Path (Resolve-Path $OutDir).Path 'Lens.ico'))
$ico.Save($output)
$output.Close()
$ico.Dispose()
$g.Dispose()
$bmp.Dispose()
$opts=@('/nologo','/codepage:65001','/optimize+','/platform:anycpu','/resource:src\Lens.xaml,Lens.xaml',"/win32icon:$OutDir\Lens.ico",'/r:System.Core.dll','/r:System.Web.Extensions.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Xaml.dll')
$opts+='/r:System.Security.dll'
$opts+='/r:System.IO.Compression.dll'
$opts+=@('WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes') | ForEach-Object {"/r:$fw\WPF\$_.dll"}
$files=@(Get-ChildItem 'src' -Filter '*.cs' | ForEach-Object {$_.FullName})
& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /platform:anycpu /target:winexe "/out:$OutDir\GPTLens.Capture.exe" /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Security.dll src\RequestJournal.cs capture\Program.cs
if($LASTEXITCODE){throw 'Request helper build failed'}
$opts+="/resource:$OutDir\GPTLens.Capture.exe,GPTLens.Capture.exe"
& "$fw\csc.exe" @opts /target:winexe "/out:$OutDir\GPTLens.exe" @files
if($LASTEXITCODE){throw 'Build failed'}
Copy-Item -LiteralPath 'extension' -Destination "$OutDir" -Recurse -Force
if(Test-Path 'README.md'){Copy-Item -LiteralPath 'README.md' -Destination "$OutDir" -Force}
if(Test-Path -LiteralPath 'local-only.flag'){Copy-Item -LiteralPath 'local-only.flag' -Destination "$OutDir" -Force}
if($CompileProbe){
  & "$fw\csc.exe" @opts /target:winexe /main:Lens.RenderProbe "/out:$OutDir\RenderProbe.exe" @files tests\RenderProbe.cs
  if($LASTEXITCODE){throw 'Probe build failed'}
  & "$fw\csc.exe" @opts /define:OPAQUE /target:winexe /main:Lens.RenderProbe "/out:$OutDir\SolidProbe.exe" @files tests\RenderProbe.cs
  if($LASTEXITCODE){throw 'Solid probe build failed'}
}
if($Test -or $CompileTests){
  $testSources=@('tests\AnswerTests.cs','tests\ModelTests.cs','tests\LocalReplay.cs','tests\LocalChallenge.cs')
  & "$fw\csc.exe" /nologo /define:FIXTURE /codepage:65001 /optimize+ /target:winexe "/out:$OutDir\CaptureFixture.exe" /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Security.dll src\RequestJournal.cs capture\Program.cs
  if($LASTEXITCODE){throw 'Capture fixture build failed'}
  & "$fw\csc.exe" @opts /target:exe /main:Lens.Tests "/out:$OutDir\LensTests.exe" @files @testSources tests\Tests.cs tests\Personal.cs tests\Evidence.cs tests\Realtime.cs tests\Requests.cs tests\Projects.cs tests\Quota.cs tests\Peers.cs tests\Binding.cs tests\ProjectArchiveTests.cs tests\AbilityTests.cs tests\Lightweight.cs tests\AuditTests.cs tests\AcceptanceCases.cs tests\ValidationCases.cs tests\UpgradeTests.cs tests\ReplayAudit.cs tests\SummaryTests.cs
  if($LASTEXITCODE){throw 'Test build failed'}
  if(!$Test){return}
  & ".\$OutDir\LensTests.exe"
  if($LASTEXITCODE){throw 'Tests failed'}
  node tests\checks.cjs
  if($LASTEXITCODE){throw 'JS tests failed'}
  node tests\metadata.cjs
  if($LASTEXITCODE){throw 'Metadata tests failed'}
}
