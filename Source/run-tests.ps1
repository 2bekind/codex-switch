# The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
# Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
# The Original Code is Codex Switch.
# 
# The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

param([ValidateSet("x64", "x86")][string]$Architecture = "x64")
$ErrorActionPreference = 'Stop'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('CodexSwitchTests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
$testExe = Join-Path $testRoot 'Tests.exe'
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$arguments = @('/nologo', '/target:exe', ('/platform:' + $Architecture), '/codepage:65001')
$arguments += '/out:' + $testExe
foreach ($assembly in @('System.dll', 'System.Core.dll', 'System.Security.dll', 'System.Management.dll', 'System.Web.Extensions.dll', 'System.Net.Http.dll', 'System.Drawing.dll')) { $arguments += '/reference:' + $assembly }
$arguments += (Join-Path $PSScriptRoot 'AuthVerifier.cs'), (Join-Path $PSScriptRoot 'Language.cs'), (Join-Path $PSScriptRoot 'Core.cs'), (Join-Path $PSScriptRoot 'LiveSwitch.cs'), (Join-Path $PSScriptRoot 'ProfileService.cs'), (Join-Path $PSScriptRoot 'AutoSwitch.cs'), (Join-Path $PSScriptRoot 'Preferences.cs'), (Join-Path $PSScriptRoot 'WindowsNotifications.cs'), (Join-Path $PSScriptRoot 'Tests.cs')
& $compilerPath @arguments
if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
& $testExe (Join-Path $testRoot 'data')
if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
$fixtureRoot = Join-Path $testRoot 'processes'
New-Item -ItemType Directory -Path $fixtureRoot | Out-Null
& $compilerPath /nologo /target:exe /platform:x64 ('/out:' + (Join-Path $fixtureRoot 'ChatGPT.exe')) (Join-Path $PSScriptRoot 'ProcessFixture.cs')
if ($LASTEXITCODE -ne 0) { throw 'Process fixture build failed' }
foreach ($name in @('codex.exe', 'survivor.exe')) { Copy-Item -LiteralPath (Join-Path $fixtureRoot 'ChatGPT.exe') -Destination (Join-Path $fixtureRoot $name) }
$regressionExe = Join-Path $testRoot 'ProcessRegression.exe'
$regressionArgs = @('/nologo', '/target:exe', ('/platform:' + $Architecture), '/codepage:65001')
$regressionArgs += '/out:' + $regressionExe
foreach ($assembly in @('System.dll', 'System.Core.dll', 'System.Security.dll', 'System.Management.dll', 'System.Web.Extensions.dll')) { $regressionArgs += '/reference:' + $assembly }
$regressionArgs += (Join-Path $PSScriptRoot 'Standalone.cs'), (Join-Path $PSScriptRoot 'AuthVerifier.cs'), (Join-Path $PSScriptRoot 'Language.cs'), (Join-Path $PSScriptRoot 'Core.cs'), (Join-Path $PSScriptRoot 'LiveSwitch.cs'), (Join-Path $PSScriptRoot 'ProcessRegression.cs')
& $compilerPath @regressionArgs
if ($LASTEXITCODE -ne 0) { throw 'Process regression build failed' }
& $regressionExe $fixtureRoot
if ($LASTEXITCODE -ne 0) { throw 'Process regression failed' }
$authFixture = Join-Path $testRoot 'AuthFixture.exe'
& $compilerPath /nologo /target:exe ('/platform:' + $Architecture) ('/out:' + $authFixture) /reference:System.Web.Extensions.dll (Join-Path $PSScriptRoot 'AuthFixture.cs')
if ($LASTEXITCODE -ne 0) { throw 'Auth fixture build failed' }
$protocolArgs = @('/nologo', '/target:exe', ('/platform:' + $Architecture), '/codepage:65001', ('/out:' + (Join-Path $testRoot 'AuthProtocolTests.exe')))
foreach ($assembly in @('System.dll', 'System.Core.dll', 'System.Security.dll', 'System.Management.dll', 'System.Web.Extensions.dll')) { $protocolArgs += '/reference:' + $assembly }
$protocolArgs += (Join-Path $PSScriptRoot 'AuthVerifier.cs'), (Join-Path $PSScriptRoot 'Language.cs'), (Join-Path $PSScriptRoot 'Core.cs'), (Join-Path $PSScriptRoot 'LiveSwitch.cs'), (Join-Path $PSScriptRoot 'AuthProtocolTests.cs')
& $compilerPath @protocolArgs
if ($LASTEXITCODE -ne 0) { throw 'Auth protocol build failed' }
& (Join-Path $testRoot 'AuthProtocolTests.exe') $testRoot
if ($LASTEXITCODE -ne 0) { throw 'Auth protocol checks failed' }
Write-Output ('Test files: ' + $testRoot)

$monitorRoot = Join-Path $testRoot 'monitor'
& (Join-Path $PSScriptRoot 'build.ps1') -MonitorTests -OutputDirectory $monitorRoot -Architecture $Architecture
& (Join-Path $monitorRoot 'Codex Switch.exe') (Join-Path $monitorRoot 'data')
if ($LASTEXITCODE -ne 0) { throw 'Monitor checks failed' }
