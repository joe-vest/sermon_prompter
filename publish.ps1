# Builds a single self-contained SermonPrompter.exe in .\publish. Nothing needs installing on the laptop.
$ErrorActionPreference = 'Stop'
$out = Join-Path $PSScriptRoot 'publish'
dotnet publish (Join-Path $PSScriptRoot 'src/SermonPrompter.App') -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -o $out
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$exe = Get-Item (Join-Path $out 'SermonPrompter.exe')
'{0} ({1:N0} MB)' -f $exe.FullName, ($exe.Length / 1MB)
