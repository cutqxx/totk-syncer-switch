# Puts TotkSync.exe, the font licence and update.json (what the launcher reads to find an update) into OutDir.
param(
    [Parameter(Mandatory)][string]$PublishDir,
    [Parameter(Mandatory)][string]$OutDir,
    [Parameter(Mandatory)][int]$BuildNumber,
    [Parameter(Mandatory)][string]$Commit
)

$ErrorActionPreference = 'Stop'
$exe = Get-Item (Join-Path $PublishDir 'TotkSync.exe')

# The version comes from the built file, so update.json can't disagree with what the launcher says about itself.
$version = $exe.VersionInfo.ProductVersion.Split('+')[0]
if ($version -notmatch "^\d+\.\d+\.$BuildNumber$") {
    throw "TotkSync.exe has version '$version', expected build number $BuildNumber"
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
Copy-Item $exe.FullName (Join-Path $OutDir 'TotkSync.exe')
Copy-Item (Join-Path $PublishDir 'Licenses\Cinzel-OFL.txt') $OutDir
[ordered]@{
    version = $version
    size    = $exe.Length
    sha256  = (Get-FileHash $exe.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    commit  = $Commit
} | ConvertTo-Json | Set-Content (Join-Path $OutDir 'update.json') -Encoding utf8NoBOM

if ($env:GITHUB_OUTPUT) { "version=$version" | Add-Content $env:GITHUB_OUTPUT }
Write-Output "Release files for $version are in $OutDir"
