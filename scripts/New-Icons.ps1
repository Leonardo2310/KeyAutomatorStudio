$ErrorActionPreference = 'Stop'
Add-Type -ReferencedAssemblies System.Drawing -Path "$PSScriptRoot\StudioIcons.cs"
$assets = New-Item -ItemType Directory -Force -Path "$PSScriptRoot\..\src\KeyAutomatorStudio.UI\Assets"
foreach ($state in 'Studio','Recording','Running','Error') { [StudioIcons]::Make($assets.FullName,$state) }
