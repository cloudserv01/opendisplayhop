# Removes OpenDisplayHop, its settings, its Start menu shortcut and its sign-in entry.
& {
    $app = Join-Path $env:LOCALAPPDATA 'OpenDisplayHop'
    $exe = Join-Path $app 'OpenDisplayHop.exe'
    if (Test-Path $exe) {
        Start-Process $exe 'stop' -Wait
        Start-Sleep 2
        Get-Process OpenDisplayHop -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
        Start-Sleep 1
    }
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' 'OpenDisplayHop' -ErrorAction SilentlyContinue
    Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'OpenDisplayHop.lnk') -ErrorAction SilentlyContinue
    foreach ($d in $app, (Join-Path $env:APPDATA 'OpenDisplayHop')) { if (Test-Path $d) { Remove-Item $d -Recurse -Force } }
    Write-Host 'OpenDisplayHop is removed.'
}
