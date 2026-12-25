# SPDX-License-Identifier: GPL-3.0-only
# Windows x64, PowerShell 7, .NET SDK 10 and .NET Framework 4.8
# Run .\Build.ps1 to produce the Windows package in bin.
[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $PSScriptRoot 'bin'),
    [string]$Cache = (Join-Path $PSScriptRoot '.packages')
)

$ErrorActionPreference = 'Stop'
$dest = [IO.Directory]::CreateDirectory($Destination).FullName
$packages = [IO.Directory]::CreateDirectory($Cache).FullName
$dotnet = (Get-Command -Name 'dotnet.exe' -CommandType Application -ErrorAction Stop).Source
$sdkRoot = Join-Path (Split-Path -LiteralPath $dotnet) 'sdk'
$sdk = Get-ChildItem -LiteralPath $sdkRoot -Directory |
    Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'Roslyn\bincore\csc.exe') } |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $sdk) { throw 'Install the .NET SDK with the Windows Roslyn compiler.' }
$csc = (Get-Command -Name (Join-Path $sdk.FullName 'Roslyn\bincore\csc.exe') -ErrorAction Stop).Source

function Get-VerifiedFile {
    param([string]$Name, [string]$Uri, [string]$Digest)
    $path = Join-Path $packages $Name
    if (-not (Test-Path -LiteralPath $path)) {
        $tmp = Join-Path $packages ([Guid]::NewGuid().ToString('N') + '.tmp')
        try {
            Invoke-WebRequest -Uri $Uri -OutFile $tmp -ErrorAction Stop
            if ((Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash -ne $Digest) {
                throw "Unexpected SHA-256 for $Name"
            }
            [IO.File]::Move($tmp, $path)
        } finally {
            if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp }
        }
    }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $Digest) {
        throw "Unexpected SHA-256 for cached $Name"
    }
    return $path
}

function Install-PackageEntry {
    param([string]$Archive, [string]$Entry, [string]$Name, [string]$Digest)
    $target = Join-Path $dest $Name
    if (Test-Path -LiteralPath $target) {
        if ((Get-FileHash -LiteralPath $target).Hash -eq $Digest) { return }
        throw "Unexpected $Name in the output folder. Choose an empty destination."
    }
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $file = $zip.GetEntry($Entry)
        if (-not $file) { throw "Missing $Entry in package" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($file, $target)
    } finally {
        $zip.Dispose()
    }
    if ((Get-FileHash -LiteralPath $target).Hash -ne $Digest) { throw "Unexpected $Name" }
}

$yaml = Get-VerifiedFile 'yamldotnet.16.3.0.nupkg' 'https://api.nuget.org/v3-flatcontainer/yamldotnet/16.3.0/yamldotnet.16.3.0.nupkg' 'e068bcc1243c46c8bfdfe2f27a026bfff03cde7c67d9f37c2cdd70bd24a9dfd4'
$core = Get-VerifiedFile 'mihomo-windows-amd64-v1-v1.19.35.zip' 'https://github.com/MetaCubeX/mihomo/releases/download/v1.19.35/mihomo-windows-amd64-v1-v1.19.35.zip' '41c6bb95874d4975a4438e7afbebbb148cfc3167bf81d421a7243ceb9a338962'
Install-PackageEntry $yaml 'lib/net47/YamlDotNet.dll' 'YamlDotNet.dll' '9172f0758ed76963e0ede3b5ca9a1fb5b82f64c7e7a92cb3a6de39efa933a668'
Install-PackageEntry $core 'mihomo-windows-amd64-v1.exe' 'mihomo.exe' '91252a65f22b21fe9185872f38b58e793c994bd2a3749df2327612c827eef292'

$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
$flags = @('/nologo','/nostdlib+','/noconfig','/utf8output','/codepage:65001','/langversion:latest','/optimize+','/deterministic+','/debug-')
foreach ($ref in 'mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Security','System.Xml','System.Net.Http','System.Configuration') {
    $flags += '/r:' + (Join-Path $framework "$ref.dll")
}
$lib = Join-Path $dest 'MihomoLite.Core.dll'
Push-Location -LiteralPath (Join-Path $PSScriptRoot 'src')
try {
    & $csc @flags '/platform:anycpu' '/target:library' "/out:$lib" ('/r:' + (Join-Path $dest 'YamlDotNet.dll')) 'Model.cs' 'Engine.cs' 'NodeOps.cs' 'Plans.cs' 'RuleSets.cs' 'Chains.cs' 'Startup.cs' 'Diagnostics.cs' 'Logon.cs'
    if ($LASTEXITCODE) { throw 'Core build failed' }
    $flags += "/r:$lib"
    & $csc @flags '/platform:anycpu' '/target:exe' ('/out:' + (Join-Path $dest 'mhctl.exe')) 'Cli.cs'
    if ($LASTEXITCODE) { throw 'CLI build failed' }
    & $csc @flags '/platform:x86' '/target:winexe' ('/out:' + (Join-Path $dest 'MihomoLite.exe')) '/win32icon:Lite.ico' '/win32manifest:app.manifest' 'Tray.cs' 'Theme.cs' 'Window.cs' 'Editors.cs' 'NodeForm.cs' 'PlanUI.cs' 'SetUI.cs' 'ChainUI.cs' 'Layout.cs'
    if ($LASTEXITCODE) { throw 'GUI build failed' }
} finally {
    Pop-Location
}
foreach ($item in 'LICENSE','NOTICE','licenses\YamlDotNet.txt') {
    $to = Join-Path $dest $item
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $item) -Destination $to -Force
}
