# Optional H.264 support for Flow Deck Desktop. Run from the extracted Windows package.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$url = 'https://files.pythonhosted.org/packages/d9/07/73b19acba7237928a8199c5526d9370b842bf51db457c4cbe835d7d2b9cd/imageio_ffmpeg-0.8.2-py3-none-win_amd64.whl'
$packageHash = 'c5d528e1daa9c17c71d7a600c31e1a0983ca739a20dd014159b2b7431b0b1ea7'
$binaryHash = '3256173f3f8bffd7df12227c68adf68025edb1832273a9530688a7bb1ed8edec'
$target = Join-Path $PSScriptRoot 'ffmpeg.exe'
if (Test-Path -LiteralPath $target) {
    if ((Get-FileHash -LiteralPath $target).Hash -eq $binaryHash) { Write-Output 'FFmpeg is already installed.'; return }
    throw 'Another ffmpeg.exe exists. Move it before installing this version.'
}
$archive = [IO.Path]::GetTempFileName()
$download = Join-Path $PSScriptRoot ([IO.Path]::GetRandomFileName())
try {
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $archive
    if ((Get-FileHash -LiteralPath $archive).Hash -ne $packageHash) { throw 'Unexpected package digest.' }
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        $entry = $zip.GetEntry('imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v9.0.2.exe')
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $download)
    } finally { $zip.Dispose() }
    if ((Get-FileHash -LiteralPath $download).Hash -ne $binaryHash) { throw 'Unexpected executable digest.' }
    [IO.File]::Move($download, $target)
    Write-Output 'FFmpeg installed. Restart Flow Deck Desktop.'
} finally {
    [IO.File]::Delete($archive)
    [IO.File]::Delete($download)
}
