[CmdletBinding()]
param([Parameter(Mandatory)][ValidateSet('Dial','DualKey')][string]$Device,[string]$Port,[switch]$FactoryReset)
$ErrorActionPreference='Stop'
function Identify([string]$Name) {
    $serial=New-Object System.IO.Ports.SerialPort $Name,115200
    try {
        $serial.ReadTimeout=600
        $serial.Open()
        $serial.WriteLine('{"op":"hello"}')
        $until=[DateTime]::UtcNow.AddSeconds(3)
        while([DateTime]::UtcNow -lt $until) {
            try {$id=$serial.ReadLine() | ConvertFrom-Json; if($id.device){return $id}} catch {}
        }
    } catch { Write-Verbose "Handshake unavailable on $Name" }
    finally {$serial.Dispose()}
}
$ports=@([System.IO.Ports.SerialPort]::GetPortNames())
if(!$ports.Count){throw 'No serial ports found'}
if(!$Port){Write-Host ('Available ports: '+($ports -join ', '));$Port=Read-Host 'Target COM port'}
if($Port -notin $ports){throw 'Port is unavailable'}
$dir=Join-Path $PSScriptRoot $Device
$m=Get-Content (Join-Path $dir 'manifest.json') -Raw | ConvertFrom-Json
if($m.device -ne $Device -or $m.chip -ne 'esp32s3' -or $m.protocol -ne 1){throw 'Unexpected manifest'}
$id=Identify $Port
if($id -and $id.device -ne $Device){throw "Selected port identifies as $($id.device)"}
$current='unknown'
if($id){$current=$id.fw}else{Write-Host 'Factory/bootloader firmware: connect ONLY the chosen physical board and verify its printed model.'}
$tool=Join-Path $PSScriptRoot 'esptool.exe'
if(!(Test-Path $tool)){throw 'Extract the complete optional firmware kit, including esptool.exe'}
$cmdArgs=@('--chip','esp32s3','--port',$Port,'write-flash')
foreach($s in $m.segments){
    if([IO.Path]::GetFileName($s.file) -ne $s.file){throw 'Invalid image path'}
    $file=Join-Path $dir $s.file
    if((Get-FileHash $file -Algorithm SHA256).Hash -ne $s.sha256){throw "Checksum mismatch for $file"}
    $cmdArgs+=('0x{0:X}' -f [int]$s.address);$cmdArgs+=$file
}
Write-Host "$Device on $Port   $current -> $($m.version)   Factory erase: $FactoryReset"
if((Read-Host "Type $Device to confirm") -cne $Device){return}
if($FactoryReset){& $tool --chip esp32s3 --port $Port erase-flash;if($LASTEXITCODE){throw 'Erase failed'}}
& $tool @cmdArgs
if($LASTEXITCODE){throw 'Write failed'}
Start-Sleep -Seconds 2
$verified=Identify $Port
if(!$verified -or $verified.device -ne $Device -or $verified.fw -ne $m.version){throw 'Written, but post-reboot identity/version not verified. Check the re-enumerated port.'}
Write-Host "$Device firmware $($verified.fw) verified."

