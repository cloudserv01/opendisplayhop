# Installs for the current user only. No administrator rights needed.
# Works from a downloaded copy, or in one line:
#   irm https://raw.githubusercontent.com/cloudserv01/opendisplayhop/main/install.ps1 | iex
& {
    $ErrorActionPreference = 'Stop'
    $src = $PSScriptRoot
    $tmp = $null
    if (-not $src -or -not (Test-Path (Join-Path $src 'src\OpenDisplayHop.cs'))) {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $tmp = Join-Path $env:TEMP ('opendisplayhop-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory $tmp | Out-Null
        Invoke-WebRequest 'https://github.com/cloudserv01/opendisplayhop/archive/refs/heads/main.zip' -OutFile "$tmp\src.zip" -UseBasicParsing
        Expand-Archive "$tmp\src.zip" $tmp
        $src = Join-Path $tmp 'opendisplayhop-main'
    }
    try {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $src 'build.ps1')
        if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

        $app = Join-Path $env:LOCALAPPDATA 'OpenDisplayHop'
        $exe = Join-Path $app 'OpenDisplayHop.exe'
        if (Test-Path $exe) { Start-Process $exe 'stop' -Wait; Start-Sleep 2 }
        New-Item -ItemType Directory -Force $app | Out-Null
        Copy-Item (Join-Path $src 'dist\OpenDisplayHop.exe') $app -Force
        Copy-Item (Join-Path $src 'uninstall.ps1') $app -Force

        $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'OpenDisplayHop.lnk'))
        $lnk.TargetPath = $exe
        $lnk.Save()
        Start-Process $exe 'autostart' -Wait
        Start-Process $exe
        Write-Host 'Installed and running. Right-click the switch for the menu.'
    }
    finally { if ($tmp) { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue } }
}
