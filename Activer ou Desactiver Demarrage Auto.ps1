$RunKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$AppName = "SequoiaDock"
$ExePath = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) "SequoiaDock.exe"

$Current = Get-ItemProperty -Path $RunKey -Name $AppName -ErrorAction SilentlyContinue
if ($null -ne $Current) {
    Remove-ItemProperty -Path $RunKey -Name $AppName -ErrorAction SilentlyContinue
    Write-Host "[SequoiaDock] Demarrage automatique avec Windows DESACTIVE." -ForegroundColor Yellow
} else {
    Set-ItemProperty -Path $RunKey -Name $AppName -Value "`"$ExePath`""
    Write-Host "[SequoiaDock] Demarrage automatique avec Windows ACTIVE." -ForegroundColor Green
}
