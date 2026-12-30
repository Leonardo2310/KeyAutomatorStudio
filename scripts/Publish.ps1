# Windows PowerShell 5.1 or newer. Archive only known release files.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
$root = Split-Path $PSScriptRoot
$ui = Join-Path $root 'src\KeyAutomatorStudio.UI'
$version = ([xml](Get-Content -Raw "$ui\KeyAutomatorStudio.UI.csproj")).Project.PropertyGroup.Version
$artifacts = New-Item -ItemType Directory -Force -Path "$root\artifacts\$version"
$hashes = @()

function Add-StudioFile($archive, $source, $entry) {
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $source, $entry,
        [IO.Compression.CompressionLevel]::Optimal) | Out-Null
}

foreach ($rid in 'win-x64','win-x86') {
    dotnet publish $ui -c Release "-p:PublishProfile=$rid" -p:DebugType=None -p:DebugSymbols=false
    if ($LASTEXITCODE) { throw "Error al publicar $rid" }
    $output = "$artifacts\$rid"
    $exe = Get-Item -LiteralPath "$output\KeyAutomatorStudio.exe"
    if ($exe.VersionInfo.ProductVersion -ne $version) { throw 'Versión inesperada' }
    $assets = Get-Content -Raw "$ui\obj\project.assets.json" | ConvertFrom-Json
    $packages = $assets.project.restore.packagesPath
    $deps = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
    $runtime = ($deps | Where-Object name -eq "Microsoft.NETCore.App.Runtime.$rid").version.TrimStart('[').Split(',')[0]
    $toolkit = ($assets.libraries.PSObject.Properties | Where-Object Name -like 'CommunityToolkit.Mvvm/*').Value.path
    if (!$runtime -or !$toolkit) {throw 'No se resolvieron las licencias de las dependencias'}
    $zipPath = "$artifacts\KeyAutomatorStudio-$version-$rid.zip"
    $temp = "$zipPath.$([Guid]::NewGuid()).tmp"
    $exeHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $exe.FullName).Hash
    "$exeHash  KeyAutomatorStudio.exe" | Set-Content "$output\SHA256SUMS.txt" -Encoding ascii
    try {
        $archive = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
        try {
            Add-StudioFile $archive $exe.FullName 'KeyAutomatorStudio.exe'
            Add-StudioFile $archive "$output\SHA256SUMS.txt" 'SHA256SUMS.txt'
            Add-StudioFile $archive "$root\README.md" 'README.md'
            Add-StudioFile $archive "$root\docs\INICIO.txt" 'INICIO.txt'
            foreach ($image in Get-ChildItem "$root\docs\screenshots" -File -Filter '*.png') {
                Add-StudioFile $archive $image.FullName "docs/screenshots/$($image.Name)"
            }
            Add-StudioFile $archive "$packages\$toolkit\License.md" 'licenses/CommunityToolkit.Mvvm.md'
            Add-StudioFile $archive "$packages\$toolkit\ThirdPartyNotices.txt" 'licenses/CommunityToolkit.Notices.txt'
            Add-StudioFile $archive "$packages\microsoft.netcore.app.runtime.$rid\$runtime\LICENSE.TXT" 'licenses/DotNet.txt'
            Add-StudioFile $archive "$packages\microsoft.netcore.app.runtime.$rid\$runtime\THIRD-PARTY-NOTICES.TXT" 'licenses/DotNet.Notices.txt'
            Add-StudioFile $archive "$packages\microsoft.windowsdesktop.app.runtime.$rid\$runtime\LICENSE" 'licenses/WindowsDesktop.txt'
        } finally { $archive.Dispose() }
        if (Test-Path -LiteralPath $zipPath) {
            $previous = "$temp.previous"
            [IO.File]::Replace($temp,$zipPath,$previous)
            Remove-Item -LiteralPath $previous
        }
        else { [IO.File]::Move($temp,$zipPath) }
    } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp } }
    $hashes += "$((Get-FileHash -Algorithm SHA256 -LiteralPath $zipPath).Hash)  $([IO.Path]::GetFileName($zipPath))"
    $hashes += "$exeHash  $rid/KeyAutomatorStudio.exe"
}
$hashes | Set-Content "$artifacts\SHA256SUMS.txt" -Encoding ascii
$hashes
