# 拉取 protobuf-net v3.2.56 及其 .NET Standard 2.1 必需依赖至 Assets/Plugins/ProtobufNet/
$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectRoot = Split-Path -Parent $scriptDir
$outDir = Join-Path $projectRoot "Assets\Plugins\ProtobufNet"
$tmpDir = Join-Path $projectRoot "Temp\ProtobufNetDownload"

New-Item -ItemType Directory -Force -Path $outDir | Out-Null
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

$packages = @(
    @{ Id = "protobuf-net"; Version = "3.2.56"; Entry = "lib/netstandard2.1/protobuf-net.dll" },
    @{ Id = "protobuf-net.Core"; Version = "3.2.56"; Entry = "lib/netstandard2.1/protobuf-net.Core.dll" },
    @{ Id = "System.Collections.Immutable"; Version = "7.0.0"; Entry = "lib/netstandard2.0/System.Collections.Immutable.dll" },
    @{ Id = "System.Runtime.CompilerServices.Unsafe"; Version = "6.0.0"; Entry = "lib/netstandard2.0/System.Runtime.CompilerServices.Unsafe.dll" }
)

Add-Type -AssemblyName System.IO.Compression.FileSystem

foreach ($pkg in $packages) {
    $idLower = $pkg.Id.ToLowerInvariant()
    $ver = $pkg.Version
    $url = "https://api.nuget.org/v3-flatcontainer/$idLower/$ver/$idLower.$ver.nupkg"
    $nupkgPath = Join-Path $tmpDir "$idLower.$ver.nupkg"

    Write-Host "[protobuf-net] Downloading $($pkg.Id) $ver ..."
    Invoke-WebRequest -Uri $url -OutFile $nupkgPath -UseBasicParsing

    $zip = [System.IO.Compression.ZipFile]::OpenRead($nupkgPath)
    try {
        $entry = $zip.GetEntry($pkg.Entry)
        if ($null -eq $entry) {
            throw "Entry '$($pkg.Entry)' not found in $nupkgPath"
        }
        $dstFile = Join-Path $outDir ([System.IO.Path]::GetFileName($pkg.Entry))
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dstFile, $true)
        Write-Host "[protobuf-net] Extracted -> $dstFile"
    }
    finally {
        $zip.Dispose()
    }
}

Remove-Item -Recurse -Force $tmpDir
Write-Host "[protobuf-net] All DLLs are ready in $outDir"
