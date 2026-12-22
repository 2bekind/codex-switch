# The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
# Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
# The Original Code is Codex Switch.
# 
# The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

param([ValidateSet('x64','x86')][string]$Architecture = 'x64')
$ErrorActionPreference = 'Stop'
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('CodexSwitchUpdateTests-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($testRoot) | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common = @('/nologo', '/target:exe', ('/platform:' + $Architecture), '/codepage:65001', ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')), '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Net.Http.dll', '/reference:System.Web.Extensions.dll')
$source = @((Join-Path $PSScriptRoot 'UpdateCore.cs'), (Join-Path $PSScriptRoot 'UpdateInstaller.cs'), (Join-Path $PSScriptRoot 'Standalone.cs'))
foreach ($kind in @('old','new','crash')) {
    $flags = @()
    if ($kind -eq 'new') { $flags = @('/define:NEW_VERSION') }
    if ($kind -eq 'crash') { $flags = @('/define:NEW_VERSION;FAIL_NEW') }
    & $compiler @common /target:winexe @flags ('/out:' + (Join-Path $testRoot ($kind + '.exe'))) @source (Join-Path $PSScriptRoot 'UpdateFixture.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Update fixture build failed' }
}
& $compiler @common ('/out:' + (Join-Path $testRoot 'UpdateTests.exe')) @source (Join-Path $PSScriptRoot 'UpdateTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Update test build failed' }
& (Join-Path $testRoot 'UpdateTests.exe') $testRoot
if ($LASTEXITCODE -ne 0) { throw 'Update checks failed' }
Write-Output ('Update test files: ' + $testRoot)
