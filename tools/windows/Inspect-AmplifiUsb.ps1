#requires -Version 5.1
<#
.SYNOPSIS
  Read-only inventory of USB devices relevant to an AMPLIFi 75.
.DESCRIPTION
  Does not open device interfaces, send USB transfers, change settings, or update firmware.
  Run from Windows PowerShell 5.1. The report is written to the Desktop.
#>
$ErrorActionPreference = 'Continue'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path ([Environment]::GetFolderPath('Desktop')) "AmpAll-USB-inventory-$stamp.txt"
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('AmpAll - USB inventory (read-only)')
$lines.Add(('Date: ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')))
$lines.Add(('Computer: ' + $env:COMPUTERNAME))
$lines.Add(('OS: ' + (Get-CimInstance Win32_OperatingSystem | Select-Object -ExpandProperty Caption)))
$lines.Add('')
$lines.Add('=== Relevant present PnP devices ===')
$devices = Get-PnpDevice -PresentOnly | Where-Object {
    $_.FriendlyName -match 'Line 6|AMPLIFi|USB Audio|USB Composite|Unknown USB' -or
    $_.InstanceId -match '^USB\\VID_'
} | Sort-Object Class, FriendlyName, InstanceId
foreach ($d in $devices) {
    $lines.Add('')
    $lines.Add(('Name: ' + $d.FriendlyName))
    $lines.Add(('Class: ' + $d.Class))
    $lines.Add(('Status: ' + $d.Status))
    $lines.Add(('InstanceId: ' + $d.InstanceId))
    foreach ($key in @('DEVPKEY_Device_Manufacturer','DEVPKEY_Device_BusReportedDeviceDesc','DEVPKEY_Device_HardwareIds','DEVPKEY_Device_CompatibleIds','DEVPKEY_Device_Parent','DEVPKEY_Device_Service','DEVPKEY_Device_ClassGuid')) {
        try {
            $p = Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName $key -ErrorAction Stop
            if ($null -ne $p.Data) {
                $value = ($p.Data | ForEach-Object { [string]$_ }) -join '; '
                $lines.Add(($key + ': ' + $value))
            }
        } catch {}
    }
}
$lines.Add('')
$lines.Add('=== Audio and audio-endpoint devices ===')
try {
    Get-PnpDevice -PresentOnly -Class Media,AudioEndpoint | Sort-Object Class,FriendlyName | ForEach-Object {
        $lines.Add(('{0} | {1} | {2} | {3}' -f $_.Class,$_.Status,$_.FriendlyName,$_.InstanceId))
    }
} catch { $lines.Add(('Audio enumeration note: ' + $_.Exception.Message)) }
$lines.Add('')
$lines.Add('=== USB controllers / hubs (context) ===')
try {
    Get-PnpDevice -PresentOnly | Where-Object { $_.Class -eq 'USB' -and $_.FriendlyName -match 'Host Controller|Root Hub|Generic USB Hub' } |
        Sort-Object FriendlyName | ForEach-Object { $lines.Add(($_.FriendlyName + ' | ' + $_.InstanceId)) }
} catch {}
$lines.Add('')
$lines.Add('Safety: inventory only. No USB endpoint was opened and no data was sent to the amplifier.')
$lines | Set-Content -LiteralPath $out -Encoding UTF8
Write-Host "Report saved: $out" -ForegroundColor Green
Write-Host 'No device settings or amplifier presets were changed.'