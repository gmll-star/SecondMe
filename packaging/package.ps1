param([string]$Compiler='ISCC.exe')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$compilerPath=(Get-Command $Compiler -CommandType Application).Source
& .\build.ps1 -OutputDirectory 'dist\app'
$exe=Get-Item -LiteralPath 'dist\app\SecondMe.exe'
$version=$exe.VersionInfo.ProductVersion
$fileVersion=$exe.VersionInfo.FileVersion
if(!$version -or !$fileVersion){ throw 'Missing executable version' }
$base="dist\SecondMe-$version-windows-x64"
& $compilerPath /Qp "/DVersion=$version" "/DFileVersion=$fileVersion" 'packaging\SecondMe.iss'
if($LASTEXITCODE){ throw 'Setup compilation failed' }
Compress-Archive -LiteralPath $exe.FullName,'PRIVACY.md' -DestinationPath "$base-portable.zip" -Force
$files=Get-Item -LiteralPath "$base-setup.exe","$base-portable.zip"
$files | ForEach-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()+'  '+$_.Name } |
    Set-Content -Encoding ascii -LiteralPath 'dist\SHA256SUMS.txt'
Get-Content -LiteralPath 'dist\SHA256SUMS.txt'
