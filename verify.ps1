# Windows-only checks. All network fixtures use loopback. No client installation required.
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $source=(Get-ChildItem Source -File | ForEach-Object {[IO.File]::ReadAllText($_.FullName)}) -join [Environment]::NewLine
    $keys=[regex]::Matches($source,'(?:L\.(?:Text|Key)\("|DynamicResource Loc\.)([A-Za-z0-9]+)') |
        ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique
    foreach($code in 'en','uk','ru') {
        $catalog=Get-Content -LiteralPath "Languages\$code.txt" -Encoding UTF8 | ForEach-Object {($_ -split '=',2)[0]}
        foreach($key in $keys) {
            if ($catalog -cnotcontains $key) {throw "Missing $code translation for $key"}
        }
        Write-Host "$code catalog - $($catalog.Count) entries"
    }
    & .\build.ps1
    & .\build.ps1 -Test

    function Invoke-VoxChecks([string[]]$Arguments) {
        $result=& .\bin\Checks.exe @Arguments
        if ($LASTEXITCODE -ne 0) {
            $result | Select-Object -Last 20 | Write-Host
            throw "Tests failed - $Arguments"
        }
        $summary=$result | Select-Object -Last 1
        if ($summary -notmatch '^Passed [0-9]+ tests\.$') {throw "Unexpected result - $Arguments"}
        Write-Host "$Arguments - $summary"
    }

    Invoke-VoxChecks -Arguments @('--package')
    foreach($code in 'ru','uk','en') {
        Invoke-VoxChecks -Arguments @('--flows',"--lang=$code")
        Invoke-VoxChecks -Arguments @('--interruptions',"--lang=$code")
        foreach($theme in '--dark','--light') {
            foreach($size in '--normal','--small') {
                Invoke-VoxChecks -Arguments @('--render',"--lang=$code",$theme,$size)
            }
        }
    }
} finally {Pop-Location}
