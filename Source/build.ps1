# The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
# Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
# The Original Code is Codex Switch.
# 
# The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

param([switch]$Diagnostics, [switch]$MonitorTests, [string]$OutputDirectory, [ValidateSet("x64", "x86")][string]$Architecture = "x64")
$ErrorActionPreference = 'Stop'
$sourceRoot = $PSScriptRoot
$outputRoot = Split-Path -Parent $sourceRoot
if ($OutputDirectory) { $outputRoot = [IO.Path]::GetFullPath($OutputDirectory); [IO.Directory]::CreateDirectory($outputRoot) | Out-Null }
$frameworkRoot = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compilerPath = Join-Path $frameworkRoot 'csc.exe'
$wpfRoot = Join-Path $frameworkRoot 'WPF'
$arguments = @('/nologo', '/target:winexe', ('/platform:' + $Architecture), '/optimize+', '/codepage:65001')
if ($MonitorTests) { $arguments[1] = '/target:exe'; $arguments += '/main:CodexSwitch.Controller' }
if ($Diagnostics) { $arguments += '/define:DIAGNOSTICS' }
$arguments += '/out:' + (Join-Path $outputRoot 'Codex Switch.exe')
$arguments += '/win32manifest:' + (Join-Path $sourceRoot 'app.manifest')
if (Test-Path -LiteralPath (Join-Path $sourceRoot 'app.ico')) { $arguments += '/win32icon:' + (Join-Path $sourceRoot 'app.ico') }
$zstd = Join-Path $env:LOCALAPPDATA 'CodexSwitchBuild\ZstdNet-1.5.7'
if (!(Test-Path "$zstd\runtimes\win-$Architecture\native\libzstd.dll")) {
    New-Item -ItemType Directory -Force $zstd | Out-Null
    Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/zstdnet/1.5.7/zstdnet.1.5.7.nupkg' -OutFile "$zstd.zip"
    if ((Get-FileHash "$zstd.zip").Hash -ne 'AB7BFBEBD1BD50081BC8BE6A881EE2A3FD949F035E98845A2F00C4C7D1BE5442') { throw 'Zstd checksum' }
    Expand-Archive "$zstd.zip" $zstd -Force
}
$arguments += "/resource:$zstd\runtimes\win-$Architecture\native\libzstd.dll,libzstd.dll", "/resource:$zstd\runtimes\LICENSE,Zstandard.LICENSE", "/resource:$zstd\LICENSE,ZstdNet.LICENSE"
$sdk = Join-Path $env:LOCALAPPDATA 'CodexSwitchBuild\WebView2-1.0.3537.50'
if (!(Test-Path "$sdk\lib\net462\Microsoft.Web.WebView2.Wpf.dll")) {
    $zip = "$sdk.zip"
    New-Item -ItemType Directory -Force $sdk | Out-Null
    Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.3537.50/microsoft.web.webview2.1.0.3537.50.nupkg' -OutFile $zip
    if ((Get-FileHash $zip).Hash -ne '5EA526BBD728ADDA0DA4D31219267E96460494A427E4894C4E09D9F320F4B9AA') { throw 'WebView2 checksum' }
    Expand-Archive $zip $sdk -Force
}
foreach ($kind in 'Core','Wpf') {
    $dll = "Microsoft.Web.WebView2.$kind.dll"
    $arguments += "/reference:$sdk\lib\net462\$dll", "/resource:$sdk\lib\net462\$dll,$dll"
}
$arguments += "/resource:$sdk\runtimes\win-$Architecture\native\WebView2Loader.dll,WebView2Loader.dll", "/resource:$sdk\NOTICE.txt,WebView2.NOTICE.txt", "/resource:$sdk\LICENSE.txt,WebView2.LICENSE.txt"
$arguments += "/resource:$sourceRoot\Mind.html,Mind.html", "$sourceRoot\Mind.cs"
$arguments += "/resource:$sourceRoot\Mind.bin,Mind.bin", "/resource:$sourceRoot\MindAtlas.txt,MindAtlas.txt"
$arguments += '/resource:' + (Join-Path $sourceRoot 'Main.xaml') + ',Main.xaml'
$arguments += '/resource:' + (Join-Path $sourceRoot 'app.png') + ',AppIcon.png'
$arguments += '/resource:' + (Join-Path $sourceRoot 'app.ico') + ',AppIcon.ico'
foreach ($assembly in @('System.dll', 'System.Xml.dll', 'System.Core.dll', 'System.Security.dll', 'System.Management.dll', 'System.Web.Extensions.dll', 'System.Xaml.dll', 'System.Drawing.dll', 'System.Net.Http.dll', 'System.Windows.Forms.dll')) { $arguments += '/reference:' + $assembly }
foreach ($assembly in @('WindowsBase.dll', 'PresentationCore.dll', 'PresentationFramework.dll')) { $arguments += '/reference:' + (Join-Path $wpfRoot $assembly) }
$arguments += (Join-Path $sourceRoot 'UpdateCore.cs'), (Join-Path $sourceRoot 'UpdateInstaller.cs'), (Join-Path $sourceRoot 'UpdatePrompt.cs'), (Join-Path $sourceRoot 'AuthVerifier.cs'), (Join-Path $sourceRoot 'FrostedBackdrop.cs'), (Join-Path $sourceRoot 'Preferences.cs'), (Join-Path $sourceRoot 'SettingsView.cs'), (Join-Path $sourceRoot 'Standalone.cs'), (Join-Path $sourceRoot 'SmoothScroll.cs'), (Join-Path $sourceRoot 'Theme.cs'), (Join-Path $sourceRoot 'Language.cs'), (Join-Path $sourceRoot 'Core.cs'), (Join-Path $sourceRoot 'App.cs'), (Join-Path $sourceRoot 'ActivityHistory.cs'), (Join-Path $sourceRoot 'ActivityRates.cs'), (Join-Path $sourceRoot 'ActivityOptions.cs'), (Join-Path $sourceRoot 'ActivityDrawer.cs'), (Join-Path $sourceRoot 'Controls.cs'), (Join-Path $sourceRoot 'ProfileService.cs'), (Join-Path $sourceRoot 'ResetAnnouncement.cs'), (Join-Path $sourceRoot 'AutoSwitch.cs'), (Join-Path $sourceRoot 'WindowsNotifications.cs'), (Join-Path $sourceRoot 'TrayHost.cs'), (Join-Path $sourceRoot 'AvatarViewer.cs'), (Join-Path $sourceRoot 'CoolIcon.cs'), (Join-Path $sourceRoot 'Localizer.cs')
if ($MonitorTests) {
    if (!$OutputDirectory) { throw 'Monitor tests require an isolated output directory' }
    $arguments += (Join-Path $sourceRoot 'Tests.cs'), (Join-Path $sourceRoot 'MonitorTests.cs')
}
$arguments += (Join-Path $sourceRoot 'Feedback.cs'), (Join-Path $sourceRoot 'LiveSwitch.cs')
if ($MonitorTests) { $arguments += '/define:MONITOR' }
& $compilerPath @arguments
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Write-Output (Get-Item -LiteralPath (Join-Path $outputRoot 'Codex Switch.exe') | Select-Object Name,Length)
