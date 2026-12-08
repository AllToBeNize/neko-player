param(
    [Parameter(Mandatory)]
    [ValidatePattern('^v?[0-9]+\.[0-9]+\.[0-9]+$')]
    [string]$Version,
    [string]$MediaCache = (Join-Path $PSScriptRoot 'runtime/release-media')
)

$ErrorActionPreference = 'Stop'
$versionNumber = $Version.TrimStart('v')
$tag = "v$versionNumber"
$project = Join-Path $PSScriptRoot 'NekoPlayer.csproj'
$xml = [xml](Get-Content -LiteralPath $project -Raw)
if ($xml.Project.PropertyGroup.Version -ne $versionNumber) {
    throw '发布版本必须与 NekoPlayer.csproj 的 Version 一致。'
}

$dist = Join-Path $PSScriptRoot 'dist'
$destination = Join-Path $dist $tag
if (Test-Path -LiteralPath $destination) {
    throw "已经存在 $tag 的发布包，请移走旧包后再打包。"
}
$work = Join-Path $dist ('.build-' + [Guid]::NewGuid().ToString('N'))
$publish = Join-Path $work 'app'
$packages = Join-Path $work 'packages'
[IO.Directory]::CreateDirectory($MediaCache) | Out-Null
[IO.Directory]::CreateDirectory($publish) | Out-Null

function Get-VerifiedArchive([string]$Name, [string]$Url, [string]$Sha256) {
    $archive = Join-Path $MediaCache $Name
    if (Test-Path -LiteralPath $archive) {
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -eq $Sha256) { return $archive }
        throw "$Name 的 SHA-256 不匹配，请移走损坏的缓存。"
    }
    $download = Join-Path $work $Name
    Invoke-WebRequest -Uri $Url -OutFile $download -TimeoutSec 300
    if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $Sha256) {
        throw "$Name 的 SHA-256 校验失败。"
    }
    Move-Item -LiteralPath $download -Destination $archive
    return $archive
}

Push-Location $PSScriptRoot
try {
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw '无法恢复打包工具。' }
    $build = @('publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-o', $publish, '--nologo', '-p:DebugType=None', '-p:DebugSymbols=false',
        '-p:ContinuousIntegrationBuild=true', "-p:PathMap=$PSScriptRoot=/_/neko-player")
    dotnet @build
    if ($LASTEXITCODE -ne 0) { throw '构建失败。' }
    $localRoots = @($PSScriptRoot, $env:USERPROFILE) | Where-Object { $_ }
    foreach ($appFile in (Get-ChildItem -LiteralPath $publish -File -Filter 'NekoPlayer.*')) {
        $bytes = [IO.File]::ReadAllBytes($appFile.FullName)
        foreach ($encoding in [Text.Encoding]::UTF8, [Text.Encoding]::Unicode) {
            $content = $encoding.GetString($bytes)
            foreach ($root in $localRoots) {
                if ($content.Contains($root, [StringComparison]::OrdinalIgnoreCase) -or
                    $content.Contains($root.Replace('\', '/'), [StringComparison]::OrdinalIgnoreCase)) {
                    throw "$($appFile.Name) 含有构建机路径，已停止打包。"
                }
            }
        }
    }

    $mpvName = 'libmpv-v0.42.0-x86_64-w64-mingw32-lgpl.zip'
    $mpv = Get-VerifiedArchive $mpvName "https://github.com/mpv-player/mpv/releases/download/v0.42.0/$mpvName" '8e5f77430efc53ef175804ba6618527e3af0448a0dcabf04d3cc72659d1a6fce'
    $ffmpegName = 'ffmpeg-n8.1.4-4-g49be4137df-win64-lgpl-shared-8.1.zip'
    $ffmpeg = Get-VerifiedArchive $ffmpegName "https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/autobuild-2026-12-07-13-42/$ffmpegName" '3bdd93b78ae63c8a03a9d1c8196d134b6755d1aa24e128309443080a9d690d73'
    $mpvFolder = Join-Path $work 'mpv'
    $ffmpegFolder = Join-Path $work 'ffmpeg'
    Expand-Archive -LiteralPath $mpv -DestinationPath $mpvFolder
    Expand-Archive -LiteralPath $ffmpeg -DestinationPath $ffmpegFolder

    $mpvDll = Get-ChildItem -LiteralPath $mpvFolder -Recurse -File -Filter 'libmpv-2.dll' | Select-Object -First 1
    $ffmpegExe = Get-ChildItem -LiteralPath $ffmpegFolder -Recurse -File -Filter 'ffmpeg.exe' | Select-Object -First 1
    if (-not $mpvDll -or -not $ffmpegExe) { throw '发布依赖缺少运行文件。' }
    Copy-Item -LiteralPath $mpvDll.FullName -Destination $publish
    Get-ChildItem -LiteralPath $ffmpegExe.DirectoryName -File | Where-Object {
        $_.Extension -eq '.dll' -or $_.Name -in 'ffmpeg.exe', 'ffprobe.exe'
    } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $publish }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'THIRD_PARTY_NOTICES.md') -Destination $publish
    foreach ($component in @(@{ Name = 'mpv'; Folder = $mpvFolder }, @{ Name = 'ffmpeg'; Folder = $ffmpegFolder })) {
        $noticeDir = Join-Path $publish ('licenses/' + $component.Name)
        [IO.Directory]::CreateDirectory($noticeDir) | Out-Null
        Get-ChildItem -LiteralPath $component.Folder -Recurse -File | Where-Object {
            $_.Name -match '^(LICENSE|COPYING|NOTICE)(\.[^.]+)?$'
        } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $noticeDir $_.Name) }
    }
    foreach ($utility in 'ffmpeg.exe', 'ffprobe.exe') {
        & (Join-Path $publish $utility) -version | Select-Object -First 1
        if ($LASTEXITCODE -ne 0) { throw "$utility 无法在发布目录运行。" }
    }

    $pack = @('pack', '--packId', 'NekoPlayer', '--packTitle', 'Neko Player', '--packVersion', $versionNumber,
        '--packDir', $publish, '--mainExe', 'NekoPlayer.exe', '--icon', (Join-Path $PSScriptRoot 'assets/neko-player.ico'),
        '--runtime', 'win-x64', '--channel', 'win', '--outputDir', $packages)
    $notes = Join-Path $PSScriptRoot "releases/$tag.md"
    if (Test-Path -LiteralPath $notes) { $pack += @('--releaseNotes', $notes) }
    dotnet tool run vpk @pack
    if ($LASTEXITCODE -ne 0) { throw '生成安装包和更新包失败。' }

    $assets = @(Get-ChildItem -LiteralPath $packages -File | Where-Object {
        $_.Name -eq 'releases.win.json' -or $_.Name -match '(-Setup\.exe|-Portable\.zip|-full\.nupkg)$'
    })
    if ($assets.Count -ne 4) { throw '发布包缺少安装程序、便携包、完整更新包或更新索引。' }
    $final = Join-Path $work 'verified'
    [IO.Directory]::CreateDirectory($final) | Out-Null
    $checksums = foreach ($asset in $assets | Sort-Object Name) {
        Copy-Item -LiteralPath $asset.FullName -Destination $final
        '{0}  {1}' -f (Get-FileHash -LiteralPath $asset.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $asset.Name
    }
    Set-Content -LiteralPath (Join-Path $final 'SHA256SUMS.txt') -Value $checksums -Encoding utf8NoBOM
    Move-Item -LiteralPath $final -Destination $destination
    Write-Host "发布文件已生成于 dist/$tag"
}
finally {
    Pop-Location
}
