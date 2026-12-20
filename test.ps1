param([switch]$BrowserTabs,[string]$ElectronWindow)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$testRoot = Join-Path $env:TEMP ('SecondMeTest-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
& "$PSScriptRoot\build.ps1" -OutputDirectory $testRoot -IncludeTests
$priorTabs=$env:SECONDME_TAB_TEST
$priorTitle=$env:SECONDME_TEST_TITLE
function Invoke-RecorderTest([string]$Name,[string]$Channel) {
    $env:SECONDME_TAB_TEST=$Channel
    $report=Join-Path $testRoot "$Name.txt"
    $p=Start-Process -FilePath "$testRoot\SecondMe.exe" -ArgumentList ('--test "'+$report+'"') -WindowStyle Hidden -PassThru
    if (!$p.WaitForExit(90000)) { $p.Kill(); throw "$Name timed out" }
    Get-Content -LiteralPath $report -Encoding UTF8
    if ($p.ExitCode) { throw "$Name failed. See $testRoot" }
}
Write-Host "Test output: $testRoot"
$cross = $null
try {
    if ([IO.Path]::GetPathRoot($testRoot) -ne [IO.Path]::GetPathRoot($PSScriptRoot)) {
        $cross = Join-Path $PSScriptRoot ('.test-drive-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $cross | Out-Null
    }
    $env:SECONDME_TEST_DRIVE = $cross
    Invoke-RecorderTest 'report' ''
    if ($ElectronWindow) {
        $env:SECONDME_TEST_TITLE=$ElectronWindow
        Write-Host 'Running foreground Electron test'
        Invoke-RecorderTest 'electron-report' 'electron'
    }
    if ($BrowserTabs) {
        Write-Host 'Running foreground browser tests'
        Invoke-RecorderTest 'msedge-report' 'msedge'
        Invoke-RecorderTest 'chrome-report' 'chrome'
    }
} finally {
    $env:SECONDME_TAB_TEST=$priorTabs
    $env:SECONDME_TEST_TITLE=$priorTitle
    $env:SECONDME_TEST_DRIVE = $null
    if ($cross) {
        Get-ChildItem -LiteralPath $cross -File -Filter '*.md' | Remove-Item
        [IO.Directory]::Delete($cross)
    }
}
