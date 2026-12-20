param([switch]$Windows,[switch]$BrowserTabs,[switch]$SkipFiles,
      [ValidateSet('msedge','chrome')][string[]]$Channels=@('msedge','chrome'))
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$root=Join-Path $env:TEMP ('SecondMeRates-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
Write-Host "Rate test output: $root"
$framework=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$exe=Join-Path $root 'Probe.exe'
& "$framework\csc.exe" /nologo '/define:TESTS;RATE_PROBE' /codepage:65001 /optimize+ /platform:x64 /target:exe "/out:$exe" /main:SecondMe.RateProbe /r:System.Security.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll "/r:$framework\WPF\UIAutomationClient.dll" "/r:$framework\WPF\UIAutomationTypes.dll" "/r:$framework\WPF\WindowsBase.dll" src\*.cs tests\RateProbe.cs
if($LASTEXITCODE){throw "Could not compile rate tests"}
function Invoke-RateTest([string]$mode){
    & $exe $mode | Tee-Object -FilePath (Join-Path $root "$mode.txt")
    if($LASTEXITCODE){throw "$mode failed"}
}
if(!$SkipFiles){ Invoke-RateTest files }
if($Windows){ Invoke-RateTest windows }
if($BrowserTabs){ foreach($channel in $Channels){ Invoke-RateTest $channel } }
