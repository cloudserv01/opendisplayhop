# Builds dist\OpenDisplayHop.exe with the compiler that comes with Windows
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot; $out = Join-Path $here 'dist'; New-Item -ItemType Directory -Force $out | Out-Null
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$a = @('/nologo','/target:winexe','/platform:x64','/optimize+','/warn:3',"/out:$out\OpenDisplayHop.exe","/win32manifest:$here\src\app.manifest",'/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll')
if (Test-Path "$here\src\app.ico") { $a += "/win32icon:$here\src\app.ico" }
& $csc @a "$here\src\OpenDisplayHop.cs"
if ($LASTEXITCODE) { throw 'build failed' }
"built $out\OpenDisplayHop.exe ($([int]((Get-Item "$out\OpenDisplayHop.exe").Length/1KB)) KB)"
