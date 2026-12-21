# Writes THIRD-PARTY-NOTICES.txt next to the published host: the licences and notices of what the MSIX and the installer
# ship besides NexusWpp itself, taken from the very packages of this build (WebView2 SDK, .NET runtime, System.Management).
param([Parameter(Mandatory = $true)][string]$Destination)
$ErrorActionPreference = 'Stop'

$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$assets = Get-Content -LiteralPath (Join-Path $project 'obj\project.assets.json') -Raw | ConvertFrom-Json
# The user's package folder, then the fallback folders of Visual Studio.
$folders = @($assets.packageFolders.PSObject.Properties.Name)
function Find-Package([string]$path) {
    $found = $folders | ForEach-Object { Join-Path $_ $path } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (!$found) { throw "Package not found: $path" }
    $found
}
$runtime = Get-Content -LiteralPath (Join-Path $Destination 'nexuswpp.runtimeconfig.json') -Raw | ConvertFrom-Json

$components = @(
    foreach ($library in $assets.libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' }) {
        $name, $version = $library.Name -split '/'
        @{ Title = "$name $version"; Folder = Find-Package $library.Value.path }
    }
    foreach ($framework in $runtime.runtimeOptions.includedFrameworks) {
        @{ Title = "$($framework.name) $($framework.version)"; Folder = Find-Package "$($framework.name.ToLowerInvariant()).runtime.win-x64\$($framework.version)" }
    }
)

$text = New-Object System.Text.StringBuilder
[void]$text.AppendLine('NexusWpp is licensed under the AGPL-3.0 (LICENSE.txt; source: https://github.com/pironjulien/NexusWpp).')
[void]$text.AppendLine('It ships the components below, under their own licences.')
$seen = @{}
foreach ($component in $components) {
    $files = @(Get-ChildItem -LiteralPath $component.Folder -File | Where-Object { $_.Name -match '^(LICENSE|NOTICE|THIRD-PARTY-NOTICES)(\.txt)?$' } | Sort-Object Name)
    if (!$files) { throw "No licence or notice in $($component.Folder)." }
    foreach ($file in $files) {
        [void]$text.AppendLine().AppendLine('=' * 80).AppendLine("$($component.Title) - $($file.Name)").AppendLine('=' * 80).AppendLine()
        $content = [IO.File]::ReadAllText($file.FullName).Trim()
        # The same notices come with several .NET packages.
        if ($seen.ContainsKey($content)) { [void]$text.AppendLine("Same text as $($seen[$content]) above.") }
        else { $seen[$content] = "$($component.Title) - $($file.Name)"; [void]$text.AppendLine($content) }
    }
}
# The Windows SDK projection carries no licence file, only its address.
$sdk = @($assets.project.frameworks.PSObject.Properties.Value.downloadDependencies | Where-Object name -eq 'Microsoft.Windows.SDK.NET.Ref')[0]
if (Test-Path -LiteralPath (Join-Path $Destination 'Microsoft.Windows.SDK.NET.dll')) {
    if (!$sdk) { throw 'Microsoft.Windows.SDK.NET.dll is shipped but its package is unknown.' }
    [void]$text.AppendLine().AppendLine('=' * 80).AppendLine("$($sdk.name) $(($sdk.version -split '[\[\], ]+' | Where-Object { $_ })[0])").AppendLine('=' * 80).AppendLine()
    [void]$text.AppendLine('Copyright (c) Microsoft Corporation. Licensed under the Windows SDK licence: https://aka.ms/WinSDKLicenseURL')
}
[IO.File]::WriteAllText((Join-Path $Destination 'THIRD-PARTY-NOTICES.txt'), $text.ToString(), (New-Object System.Text.UTF8Encoding($false)))
Copy-Item -LiteralPath (Join-Path $project 'LICENSE') -Destination (Join-Path $Destination 'LICENSE.txt') -Force