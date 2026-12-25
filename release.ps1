# Package the verified Git revision. No remote calls, signing or publishing.
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $root=git rev-parse --show-toplevel
    if ($LASTEXITCODE -ne 0 -or [IO.Path]::GetFullPath($root) -ne $PSScriptRoot) {
        throw 'Use the project root of a Git checkout.'
    }
    $commit=git rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) {throw 'No Git revision available.'}
    $changes=git status --porcelain --untracked-files=normal
    if ($LASTEXITCODE -ne 0 -or $changes) {throw 'Commit changes before packaging.'}

    # Extract the revision in isolation. Ignored files cannot become compiler inputs.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stage=New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot ('bin\pkg-'+[IO.Path]::GetRandomFileName()))
    $archive=Join-Path $stage.FullName 'VoxBridge-source.zip'
    git archive --format=zip --prefix=VoxBridge/ --output="$archive" $commit
    if ($LASTEXITCODE -ne 0) {throw 'Source archive failed.'}
    [IO.Compression.ZipFile]::ExtractToDirectory($archive,$stage.FullName)
    $checkout=Join-Path $stage.FullName 'VoxBridge'
    & (Join-Path $checkout 'verify.ps1')

    $app=Join-Path $checkout 'bin\VoxBridge.exe'
    $bundle=Join-Path $stage.FullName 'windows'
    New-Item -ItemType Directory -Path $bundle | Out-Null
    Copy-Item -LiteralPath $app -Destination $bundle
    foreach($name in 'LICENSE','VoxBridge.txt','README.md','README.uk.md','README.ru.md','CHANGELOG.md','docs','Legal') {
        Copy-Item -LiteralPath (Join-Path $checkout $name) -Destination $bundle -Recurse
    }
    $win=Join-Path $stage.FullName 'VoxBridge-Windows-x64.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($bundle,$win)
    $hashes=foreach($file in $app,$win,$archive) {
        $digest=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        $digest+'  '+[IO.Path]::GetFileName($file)
    }
    $sums=Join-Path $stage.FullName 'SHA256SUMS.txt'
    [IO.File]::WriteAllLines($sums,[string[]]$hashes,[Text.Encoding]::ASCII)
    $dist=New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'dist') -Force
    Copy-Item -LiteralPath $app,$win,$archive,$sums -Destination $dist.FullName -Force
    Write-Host "Packaged $commit into $($dist.FullName)"
    $hashes
} finally {Pop-Location}
