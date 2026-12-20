param([string]$OutputDirectory = 'bin',[switch]$IncludeTests)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$flags = @('/nologo','/codepage:65001','/optimize+','/platform:x64',
    '/r:System.Security.dll','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll')
$sources=Get-ChildItem -LiteralPath "$PSScriptRoot\src" -File -Filter '*.cs' |
    Where-Object { $IncludeTests -or $_.Name -ne 'Tests.cs' } | Sort-Object Name | Select-Object -ExpandProperty FullName
if($IncludeTests){ $flags+='/define:TESTS' }
& $compiler @flags "/win32icon:$PSScriptRoot\packaging\SecondMe.ico" /target:winexe "/out:$OutputDirectory\SecondMe.exe" /main:SecondMe.Program "/r:$framework\WPF\UIAutomationClient.dll" "/r:$framework\WPF\UIAutomationTypes.dll" "/r:$framework\WPF\WindowsBase.dll" @sources
if ($LASTEXITCODE) { throw 'Recorder compilation failed' }
Write-Host "Built $OutputDirectory\SecondMe.exe"
