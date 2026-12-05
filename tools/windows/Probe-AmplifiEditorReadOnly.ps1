[CmdletBinding()]
param(
    [string]$Port = 'COM3',
    [string]$LogPath = '',
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'

function Get-Crc16([byte[]]$Data) {
    $crc = 0xFFFF
    foreach ($b in $Data) {
        $crc = $crc -bxor (($b -band 0xFF) -shl 8)
        for ($i = 0; $i -lt 8; $i++) {
            if (($crc -band 0x8000) -ne 0) { $crc = (($crc -shl 1) -bxor 0x1021) -band 0xFFFF }
            else { $crc = ($crc -shl 1) -band 0xFFFF }
        }
    }
    return [int]($crc -band 0xFFFF)
}

function Get-U32([byte[]]$Bytes, [int]$Offset) {
    return [BitConverter]::ToUInt32($Bytes, $Offset)
}

function Set-U32([byte[]]$Bytes, [int]$Offset, [uint32]$Value) {
    $v = [BitConverter]::GetBytes($Value)
    [Array]::Copy($v, 0, $Bytes, $Offset, 4)
}

function Get-Hex([byte[]]$Bytes) {
    return [BitConverter]::ToString($Bytes).Replace('-', '')
}

function Build-Rsmc([int]$Seq, [int]$Ack, [int]$Nak, [byte[]]$Payload) {
    $b = New-Object byte[] (12 + $Payload.Length)
    $b[0] = 0x55; $b[1] = 0x55; $b[2] = 0
    $b[3] = [byte]$Seq; $b[4] = [byte]$Ack; $b[5] = [byte]$Nak
    [BitConverter]::GetBytes([uint16]$Payload.Length).CopyTo($b, 6)
    $pcrc = 0
    if ($Payload.Length -gt 0) { $pcrc = Get-Crc16 $Payload }
    [BitConverter]::GetBytes([uint16]$pcrc).CopyTo($b, 8)
    $header = New-Object byte[] 12
    [Array]::Copy($b, 0, $header, 0, 12)
    $hcrc = Get-Crc16 $header
    [BitConverter]::GetBytes([uint16]$hcrc).CopyTo($b, 10)
    if ($Payload.Length -gt 0) { [Array]::Copy($Payload, 0, $b, 12, $Payload.Length) }
    return ,$b
}

function Pad-To4([byte[]]$Payload) {
    $n = ($Payload.Length + 3) -band 0xFFFFFFFC
    if ($n -eq $Payload.Length) { return ,$Payload }
    $b = New-Object byte[] $n
    [Array]::Copy($Payload, 0, $b, 0, $Payload.Length)
    return ,$b
}

function Build-ConnectSegment($Service) {
    $Service.Connected = $false
    $Service.TxCtr = 1; $Service.TxSent = 0; $Service.RxConsumed = 0
    $Service.PeerEdge = 512; $Service.PeerMtu = 228
    $Service.LastRxCtr = -1; $Service.LastAdvertised = 4096; $Service.Broken = $false; $Service.GapRun = 0; $Service.LastGapCtr = -1; $Service.GapCtrs = [System.Collections.Generic.HashSet[int]]::new()
    $b = New-Object byte[] 20
    Set-U32 $b 0 ([uint32]((2 -shl 28) -bor (2 -shl 26) -bor 12))
    Set-U32 $b 4 ([uint32](($Service.Address -shl 16) -bor $Service.LocalId))
    Set-U32 $b 8 ([uint32](228 -shl 16))
    Set-U32 $b 12 ([uint32]((0x21 -shl 24) -bor (1 -shl 8)))
    Set-U32 $b 16 4096
    return ,$b
}

function New-ServiceState([string]$Name, [int]$Address, [int]$LocalId) {
    return @{
        Name=$Name; Address=$Address; LocalId=$LocalId; Connected=$false
        TxCtr=1; TxSent=[long]0; PeerEdge=[long]512; PeerMtu=228
        RxConsumed=[long]0; LastRxCtr=-1; LastAdvertised=4096; Broken=$false; GapRun=0; LastGapCtr=-1
        GapCtrs=[System.Collections.Generic.HashSet[int]]::new()
        Skip=$(if ($Name -eq 'Librarian') { 4 } else { 0 })
        RecordBuffer=(New-Object 'System.Collections.Generic.List[byte]')
        Responses=(New-Object 'System.Collections.Generic.Queue[object]')
    }
}

function Build-StreamSegment($Service, [byte[]]$Payload, [int]$Flags) {
    $Service.TxCtr = ($Service.TxCtr + 1) -band 0xFF
    $window = [long](4096 + $Service.RxConsumed)
    if ($window -ne $Service.LastAdvertised) { $Flags = $Flags -bor 0x08 }
    $Service.LastAdvertised = $window
    $b = New-Object byte[] (16 + $Payload.Length)
    Set-U32 $b 0 ([uint32]((1 -shl 28) -bor (2 -shl 26) -bor ($Payload.Length + 8)))
    Set-U32 $b 4 ([uint32](($Service.Address -shl 16) -bor $Service.LocalId))
    Set-U32 $b 8 ([uint32](($Flags -shl 24) -bor ($Service.TxCtr -shl 8)))
    Set-U32 $b 12 ([uint32]$window)
    if ($Payload.Length -gt 0) { [Array]::Copy($Payload, 0, $b, 16, $Payload.Length) }
    return ,$b
}

function Build-DataSegment($Service, [byte[]]$Payload, [int]$Offset, [int]$Count) {
    $part = New-Object byte[] $Count
    [Array]::Copy($Payload, $Offset, $part, 0, $Count)
    $b = Build-StreamSegment $Service $part 0x04
    $Service.TxSent += $Count
    return ,$b
}

function Grow-PeerEdge($Service, [uint32]$NewEdge) {
    $old = [uint64]($Service.PeerEdge -band 0xFFFFFFFFL)
    $delta = ([uint64]$NewEdge - $old) -band 0xFFFFFFFFL
    if ($delta -ge 1 -and $delta -le 0x7FFFFFFF) { $Service.PeerEdge += [long]$delta }
}

function Process-RecordBytes($Service, [byte[]]$Data) {
    if ($Service.Broken) { return }
    if ($Service.Skip -gt 0) {
        $n = [Math]::Min($Service.Skip, $Data.Length)
        if ($n -gt 0) {
            if ($n -ge $Data.Length) { $Data = [byte[]]@() }
            else { $Data = $Data[$n..($Data.Length - 1)] }
            $Service.Skip -= $n
        }
        elseif ($Data.Length -eq 0) { return }
    }
    if ($Data.Length -gt 0) { $Service.RecordBuffer.AddRange($Data) }
    while ($Service.RecordBuffer.Count -ge 8) {
        $all = $Service.RecordBuffer.ToArray()
        $type = [BitConverter]::ToInt32($all, 0)
        $length = [BitConverter]::ToInt32($all, 4)
        if ($length -lt 0 -or $length -gt 600000) {
            $Service.Broken = $true
            $Service.RecordBuffer.Clear()
            Write-Host "[STREAM ERROR] $($Service.Name): tamanho de registro inválido $length"
            return
        }
        if ($Service.RecordBuffer.Count -lt (8 + $length)) { return }
        $recordData = New-Object byte[] $length
        if ($length -gt 0) { [Array]::Copy($all, 8, $recordData, 0, $length) }
        $Service.RecordBuffer.RemoveRange(0, 8 + $length)
        $Service.Responses.Enqueue(@{ Type=$type; Data=$recordData })
        $preview = if ($recordData.Length -le 64) { Get-Hex $recordData } else { (Get-Hex ([byte[]]$recordData[0..63])) + '...' }
        Write-Host "[RX RECORD] $($Service.Name) type=$type len=$length data=$preview"
    }
}

function Process-BspFrame([byte[]]$Frame) {
    if ($Frame.Length -lt 8) { return }
    $w0 = Get-U32 $Frame 0
    $w1 = Get-U32 $Frame 4
    $type = [int]($w0 -shr 28)
    $dst = [int]($w0 -band 0xFFFF)
    $aux = [int](($w1 -shr 16) -band 0xFFFF)
    $src = [int]($w1 -band 0xFFFF)
    $Service = $null
    if ($aux -eq 0x2002) { $Service = $script:Editor }
    elseif ($aux -eq 0x2003) { $Service = $script:Librarian }
    if ($null -eq $Service -or $src -ne $Service.Address -or $Service.Broken) { return }

    if ($type -eq 2) {
        if ($Frame.Length -lt 20) { return }
        $wBody0 = Get-U32 $Frame 8
        $wBody1 = Get-U32 $Frame 12
        $Service.PeerMtu = [int](($wBody0 -shr 16) -band 0xFFFF)
        if ($Service.PeerMtu -lt 64 -or $Service.PeerMtu -gt 1024) { $Service.PeerMtu = 228 }
        $Service.LastRxCtr = [int](($wBody1 -shr 8) -band 0xFF)
        $Service.GapRun = 0
        $Service.LastGapCtr = -1
        $Service.GapCtrs.Clear()
        $Service.RxConsumed = 0
        Grow-PeerEdge $Service (Get-U32 $Frame 16)
        $Service.Connected = $true
        Write-Host "[RX CONNECT] $($Service.Name): MTU=$($Service.PeerMtu), peerWindow=$($Service.PeerEdge), src=0x$('{0:X4}' -f $src), aux=0x$('{0:X4}' -f $aux)"
        return
    }

    if ($type -ne 1 -or $Frame.Length -lt 16) { return }
    $env = Get-U32 $Frame 8
    $ctr = [int](($env -shr 8) -band 0xFF)
    $window = Get-U32 $Frame 12
    Grow-PeerEdge $Service $window
    $inOrder = ($Service.LastRxCtr -lt 0) -or ($ctr -eq (($Service.LastRxCtr + 1) -band 0xFF))
    if (-not $inOrder) {
        # Match the independently tested Android stream rule: duplicates are harmless;
        # three distinct ahead-of-order sequence counters break only this service,
        # because the byte stream cannot be safely resynchronised.
        $ahead = ($ctr - $Service.LastRxCtr) -band 0xFF
        if ($ahead -ge 2 -and $ahead -le 127) {
            # Track every distinct ahead-of-order counter until the stream advances.
            # A retransmission remains a duplicate even if other counters arrived between copies.
            if ($Service.GapCtrs.Add($ctr)) {
                $Service.GapRun = $Service.GapCtrs.Count
            }
            if ($Service.GapRun -ge 3) {
                $Service.Broken = $true
                $Service.RecordBuffer.Clear()
                Write-Host "[STREAM ERROR] $($Service.Name): três contadores distintos fora de ordem; serviço interrompido."
            }
        }
        return
    }
    $Service.GapRun = 0
    $Service.LastGapCtr = -1
    $Service.GapCtrs.Clear()
    $Service.LastRxCtr = $ctr
    $payloadLength = $Frame.Length - 16
    if ($payloadLength -gt 0) {
        $payload = New-Object byte[] $payloadLength
        [Array]::Copy($Frame, 16, $payload, 0, $payloadLength)
        $Service.RxConsumed += $payloadLength
        Process-RecordBytes $Service $payload
    }
    $newWindow = 4096 + $Service.RxConsumed
    if ($newWindow -ne $Service.LastAdvertised) {
        $ack = Build-StreamSegment $Service ([byte[]]@()) 0x08
        Send-RsmcPayload $ack
    }
}

function Dispatch-BspPayload([byte[]]$Payload) {
    $offset = 0
    while (($offset + 8) -le $Payload.Length) {
        $w0 = Get-U32 $Payload $offset
        $dst = [int]($w0 -band 0xFFFF)
        $total = $dst + 8
        if ($total -lt 8 -or ($offset + $total) -gt $Payload.Length) { break }
        $frame = New-Object byte[] $total
        [Array]::Copy($Payload, $offset, $frame, 0, $total)
        Process-BspFrame $frame
        $offset += (($total + 3) -band 0xFFFFFFFC)
    }
}

function Send-RsmcHeartbeat {
    if ($null -eq $script:PortObj -or -not $script:PortObj.IsOpen) { return }
    $frame = Build-Rsmc $script:TxSeq $script:RxSeq (($script:RxSeq + 8) -band 0xFF) ([byte[]]@())
    $script:PortObj.Write($frame, 0, $frame.Length)
    $script:LastRsmcTx = $script:Clock.ElapsedMilliseconds
}

function Send-RsmcPayload([byte[]]$Payload) {
    if (-not $script:Synced) { throw 'RSMC não sincronizado' }
    if ((($script:TxSeq - $script:PeerAck) -band 0xFF) -ge 7) { throw 'Janela RSMC sem crédito; probe abortado sem retransmissão' }
    $padded = Pad-To4 $Payload
    $script:TxSeq = ($script:TxSeq + 1) -band 0xFF
    $frame = Build-Rsmc $script:TxSeq $script:RxSeq (($script:RxSeq + 8) -band 0xFF) $padded
    $script:PortObj.Write($frame, 0, $frame.Length)
    $script:LastRsmcTx = $script:Clock.ElapsedMilliseconds
    Write-Host "[TX RSMC] seq=$($script:TxSeq) ack=$($script:RxSeq) payload=$($padded.Length) bytes: $(Get-Hex $frame)"
}

function Process-RsmcFrame($Frame) {
    $rxHex = if ($Frame.Payload.Length -le 64) { Get-Hex $Frame.Payload } else { (Get-Hex ([byte[]]$Frame.Payload[0..63])) + '...' }
    Write-Host "[RX RSMC] seq=$($Frame.Seq) ack=$($Frame.Ack) nak=$($Frame.Nak) payload=$($Frame.Payload.Length) bytes: $rxHex"
    $script:PeerAck = [int]$Frame.Ack
    if (-not $script:Synced) {
        $script:RxSeq = [int]$Frame.Seq
        $script:HeardFrame = $true
    }
    elseif ($Frame.Payload.Length -gt 0) {
        $expected = ($script:RxSeq + 1) -band 0xFF
        if ([int]$Frame.Seq -eq $expected) {
            $script:RxSeq = [int]$Frame.Seq
            Dispatch-BspPayload $Frame.Payload
        }
    }
    Send-RsmcHeartbeat
}

function Process-RsmcBuffer {
    while ($true) {
        $sync = -1
        for ($i = 0; $i + 1 -lt $script:RxBuffer.Count; $i++) {
            if ($script:RxBuffer[$i] -eq 0x55 -and $script:RxBuffer[$i + 1] -eq 0x55) { $sync = $i; break }
        }
        if ($sync -lt 0) {
            $keep = ($script:RxBuffer.Count -gt 0 -and $script:RxBuffer[$script:RxBuffer.Count - 1] -eq 0x55)
            $remove = $script:RxBuffer.Count - $(if ($keep) { 1 } else { 0 })
            if ($remove -gt 0) { $script:RxBuffer.RemoveRange(0, $remove) }
            break
        }
        if ($sync -gt 0) { $script:RxBuffer.RemoveRange(0, $sync) }
        if ($script:RxBuffer.Count -lt 12) { break }
        $header = $script:RxBuffer.GetRange(0, 12).ToArray()
        $storedHeader = [BitConverter]::ToUInt16($header, 10)
        $header[10] = 0; $header[11] = 0
        if ((Get-Crc16 $header) -ne $storedHeader) {
            $script:BadHeader++
            $script:RxBuffer.RemoveAt(0)
            continue
        }
        $length = [BitConverter]::ToUInt16($header, 6)
        if ($length -gt 4096) {
            $script:BadLength++
            $script:RxBuffer.RemoveAt(0)
            continue
        }
        if ($script:RxBuffer.Count -lt (12 + $length)) { break }
        $payload = $script:RxBuffer.GetRange(12, $length).ToArray()
        $storedPayload = [BitConverter]::ToUInt16($script:RxBuffer.ToArray(), 8)
        if ($length -gt 0 -and (Get-Crc16 $payload) -ne $storedPayload) {
            $script:BadPayload++
            $script:RxBuffer.RemoveRange(0, 12 + $length)
            continue
        }
        $frame = @{
            Seq=[int]$header[3]; Ack=[int]$header[4]; Nak=[int]$header[5]; Payload=$payload
        }
        $script:RxBuffer.RemoveRange(0, 12 + $length)
        $script:ValidFrames++
        Process-RsmcFrame $frame
    }
}

function Pump([int]$Milliseconds) {
    $end = $script:Clock.ElapsedMilliseconds + $Milliseconds
    while ($script:Clock.ElapsedMilliseconds -lt $end) {
        $available = 0
        try { $available = $script:PortObj.BytesToRead } catch {}
        if ($available -gt 0) {
            $read = New-Object byte[] ([Math]::Min($available, 4096))
            $n = $script:PortObj.Read($read, 0, $read.Length)
            for ($i = 0; $i -lt $n; $i++) { $script:RxBuffer.Add($read[$i]) }
            Process-RsmcBuffer
        }
        $now = $script:Clock.ElapsedMilliseconds
        if ($script:Synced -and ($now - $script:LastRsmcTx) -ge 200) { Send-RsmcHeartbeat }
        if ($script:Synced -and ($now - $script:LastStreamTx) -ge 1000) {
            foreach ($svc in @($script:Editor, $script:Librarian)) {
                if ($svc.Connected -and -not $svc.Broken) {
                    $hb = Build-StreamSegment $svc ([byte[]]@()) 0x10
                    Send-RsmcPayload $hb
                }
            }
            $script:LastStreamTx = $now
        }
        if ($available -le 0) { Start-Sleep -Milliseconds 5 }
    }
}

function Send-Iap([string]$Message, [int]$WaitMs) {
    $b = [Text.Encoding]::ASCII.GetBytes($Message)
    $script:PortObj.Write($b, 0, $b.Length)
    Write-Host "[TX IAP] $Message"
    Pump $WaitMs
}

function Sync-Peer {
    $deadline = $script:Clock.ElapsedMilliseconds + 6000
    $nextProbe = 0
    while ($script:Clock.ElapsedMilliseconds -lt $deadline -and -not $script:HeardFrame) {
        if ($script:Clock.ElapsedMilliseconds -ge $nextProbe) {
            Send-RsmcHeartbeat
            $nextProbe = $script:Clock.ElapsedMilliseconds + 200
        }
        Pump 20
    }
    if (-not $script:HeardFrame) { return $false }
    $script:TxSeq = $script:PeerAck
    $script:Synced = $true
    Send-RsmcHeartbeat
    Write-Host "[RSMC] Sincronizado: TXseq=$($script:TxSeq) RXseq=$($script:RxSeq) peerACK=$($script:PeerAck)"
    return $true
}

function Send-ServiceBytes($Service, [byte[]]$Data) {
    if ($null -eq $Service -or -not $Service.Connected -or $Service.Broken) {
        throw 'Serviço BSP desconectado/quebrado; payload de aplicação não transmitido.'
    }
    if ($null -eq $Data -or $Data.Length -eq 0) {
        throw 'Payload de aplicação vazio/inválido; transmissão bloqueada.'
    }

    # Enforce the command allowlist at the transport boundary as well as in
    # Send-Command, so no future direct caller can bypass read-only policy.
    $isLibrarianHello = ($Service.Name -eq 'Librarian' -and
        $Service.Address -eq 0x03EF -and $Service.LocalId -eq 0x2003 -and
        $Data.Length -eq 4 -and (Get-Hex $Data) -eq '01000000')
    if (-not $isLibrarianHello) {
        if ($Data.Length -lt 8) {
            throw 'Registro de aplicação incompleto; transmissão bloqueada.'
        }
        $commandId = [BitConverter]::ToInt32($Data, 0)
        $argumentLength = [BitConverter]::ToUInt32($Data, 4)
        if ($argumentLength -gt 600000 -or $Data.Length -ne (8L + [long]$argumentLength)) {
            throw 'Comprimento do registro de aplicação inválido; transmissão bloqueada.'
        }
        $arguments = [byte[]]@()
        if ($argumentLength -gt 0) {
            $arguments = New-Object byte[] ([int]$argumentLength)
            [Array]::Copy($Data, 8, $arguments, 0, [int]$argumentLength)
        }
        Assert-ReadOnlyCommand $Service $commandId $arguments
    }

    $offset = 0
    $deadline = $script:Clock.ElapsedMilliseconds + 5000
    while ($offset -lt $Data.Length) {
        $credit = [int][Math]::Max(0, [Math]::Min([long]::MaxValue, $Service.PeerEdge - $Service.TxSent))
        $count = [Math]::Min($Data.Length - $offset, [Math]::Min($credit, $Service.PeerMtu - 16))
        if ($count -le 0) {
            if ($script:Clock.ElapsedMilliseconds -ge $deadline) { throw "$($Service.Name) sem crédito de stream; abortando sem repetir" }
            Pump 20
            continue
        }
        $segment = Build-DataSegment $Service $Data $offset $count
        Send-RsmcPayload $segment
        $offset += $count
    }
}

function Build-CommandRecord([int]$CommandId, [byte[]]$CommandArguments) {
    if ($null -eq $CommandArguments) { $CommandArguments = [byte[]]@() }
    $cmd = New-Object byte[] (8 + $CommandArguments.Length)
    Set-U32 $cmd 0 ([uint32]$CommandId)
    Set-U32 $cmd 4 ([uint32]$CommandArguments.Length)
    if ($CommandArguments.Length -gt 0) { [Array]::Copy($CommandArguments, 0, $cmd, 8, $CommandArguments.Length) }
    return ,$cmd
}

function Assert-ReadOnlyCommand($Service, [int]$CommandId, [byte[]]$CommandArguments) {
    if ($null -eq $Service -or $Service.Name -notin @('Editor','Librarian')) {
        throw 'Serviço inválido: comando de aplicação bloqueado.'
    }
    if (($Service.Name -eq 'Editor' -and ($Service.Address -ne 0x03ED -or $Service.LocalId -ne 0x2002)) -or
        ($Service.Name -eq 'Librarian' -and ($Service.Address -ne 0x03EF -or $Service.LocalId -ne 0x2003))) {
        throw 'Identidade do serviço divergente: comando de aplicação bloqueado.'
    }
    if ($null -eq $CommandArguments) { $CommandArguments = [byte[]]@() }
    $allowed = $false
    if ($Service.Name -eq 'Librarian') {
        switch ($CommandId) {
            1 { $allowed = ($CommandArguments.Length -eq 0) }       # GET_VERSION
            2 { $allowed = ($CommandArguments.Length -eq 0) }       # GET_SYMBOL_TABLE_SIZE
            3 { $allowed = ($CommandArguments.Length -eq 0) }       # GET_SYMBOL_TABLE
            4 { $allowed = ($CommandArguments.Length -eq 4) }       # symbol-table handshake
            5 { $allowed = ($CommandArguments.Length -eq 0) }       # GET_NUM_PRESETS (count only)
            11 {
                $allowed = ($CommandArguments.Length -eq 4 -and
                    [BitConverter]::ToInt32($CommandArguments,0) -eq -1) # GET_PRESET_FILE(-1), live only
            }
        }
    } elseif ($Service.Name -eq 'Editor') {
        switch ($CommandId) {
            1  { $allowed = ($CommandArguments.Length -eq 0) }      # GET_VERSION
            4  { $allowed = ($CommandArguments.Length -eq 4) }      # symbol-table handshake
            15 { $allowed = ($CommandArguments.Length -eq 0) }      # GET_DIRTY_STATE
            16 { $allowed = ($CommandArguments.Length -eq 0) }      # GET_FBV_STATUS
        }
    }
    if (-not $allowed) {
        throw ("Comando bloqueado pela política somente leitura: serviço={0}, id=0x{1:X2}, argumentos={2} bytes." -f $Service.Name,$CommandId,$CommandArguments.Length)
    }
}

function Send-Command($Service, [int]$CommandId, [byte[]]$CommandArguments, [int]$TimeoutMs) {
    if ($TimeoutMs -lt 1 -or $TimeoutMs -gt 60000) { throw 'Timeout de comando fora do limite permitido.' }
    if (-not $Service.Connected -or $Service.Broken) {
        throw "Serviço $($Service.Name) não está saudável/conectado; comando não transmitido."
    }
    Assert-ReadOnlyCommand $Service $CommandId $CommandArguments
    $cmd = Build-CommandRecord $CommandId $CommandArguments
    Send-ServiceBytes $Service $cmd
    $deadline = $script:Clock.ElapsedMilliseconds + $TimeoutMs
    while ($script:Clock.ElapsedMilliseconds -lt $deadline) {
        if ($Service.Responses.Count -gt 0) {
            while ($Service.Responses.Count -gt 0) {
                $r = $Service.Responses.Dequeue()
                if ($r.Type -eq 1) { return $r }
                Write-Host "[$($Service.Name)] Evento type=$($r.Type) len=$($r.Data.Length)"
            }
        }
        Pump 20
    }
    return $null
}

function Show-Query($Service, [int]$CommandId, [string]$Label, [int]$TimeoutMs = 4000) {
    $r = Send-Command $Service $CommandId ([byte[]]@()) $TimeoutMs
    if ($null -eq $r) {
        Write-Host "[QUERY TIMEOUT] $Label; sem repetição."
        return $null
    }
    Write-Host "[QUERY] $Label dataLen=$($r.Data.Length) data=$(Get-Hex $r.Data)"
    if ($r.Data.Length -ge 4) {
        $first = [BitConverter]::ToInt32($r.Data, 0)
        $tail = if ($r.Data.Length -gt 4) { Get-Hex ($r.Data[4..($r.Data.Length - 1)]) } else { '' }
        Write-Host "[QUERY] $Label primeiroI32=$first (0x$('{0:X8}' -f [uint32]$first)) restante=$tail"
    }
    return $r
}

function Get-Crc32([byte[]]$Data) {
    [long]$crc = 0xFFFFFFFFL
    foreach ($b in $Data) {
        $crc = $crc -bxor [long]$b
        for ($i = 0; $i -lt 8; $i++) {
            if (($crc -band 1) -ne 0) { $crc = (($crc -shr 1) -bxor 0xEDB88320L) }
            else { $crc = $crc -shr 1 }
        }
    }
    return [uint32](($crc -band 0xFFFFFFFFL) -bxor 0xFFFFFFFFL)
}


function Get-FirmwareVersion($Record, [string]$Label) {
    if ($null -eq $Record -or $null -eq $Record.Data -or $Record.Data.Length -lt 4) {
        throw "$Label GET_VERSION não retornou os quatro bytes da versão."
    }
    return [BitConverter]::ToUInt32($Record.Data, 0)
}

function Get-Sha256Hex([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Arquivo da captura ausente: $Path" }
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function New-CaptureManifest(
    [string]$Folder,
    [string]$PortName,
    [uint32]$LibrarianVersion,
    [uint32]$EditorVersion,
    [int]$SymbolCount,
    [uint32]$SymbolCrc32,
    [string]$SymbolRawPath,
    [string]$SymbolTextPath,
    $PresetInfo
) {
    if ($LibrarianVersion -ne $EditorVersion) {
        throw ("Firmware divergente entre serviços: Librarian=0x{0:X8}; Editor=0x{1:X8}. Manifesto não criado." -f $LibrarianVersion,$EditorVersion)
    }
    if ($SymbolCount -lt 1) { throw 'Contagem de símbolos inválida para o manifesto.' }
    if ($null -eq $PresetInfo -or [string]::IsNullOrWhiteSpace($PresetInfo.RawPath)) {
        throw 'Metadados do preset ativo ausentes; manifesto não criado.'
    }

    $root = [IO.Path]::GetFullPath($Folder).TrimEnd([IO.Path]::DirectorySeparatorChar)
    foreach ($path in @($SymbolRawPath,$SymbolTextPath,$PresetInfo.RawPath)) {
        if (-not [String]::Equals([IO.Path]::GetFullPath((Split-Path -Parent $path)).TrimEnd([IO.Path]::DirectorySeparatorChar),
                $root,[StringComparison]::OrdinalIgnoreCase)) {
            throw 'Todos os arquivos vinculados pelo manifesto devem estar na mesma pasta.'
        }
    }

    $stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
    $manifestPath = Join-Path $root ("AmpAll_CaptureManifest_{0}.txt" -f $stamp)
    $symbolRaw = Get-Item -LiteralPath $SymbolRawPath
    $symbolText = Get-Item -LiteralPath $SymbolTextPath
    $preset = Get-Item -LiteralPath $PresetInfo.RawPath
    $lines = @(
        'SchemaVersion=1'
        "CaptureUtc=$([DateTime]::UtcNow.ToString('o',[Globalization.CultureInfo]::InvariantCulture))"
        "ComPort=$PortName"
        'ActivePresetIndex=-1'
        ("LibrarianFirmware=0x{0:X8}" -f $LibrarianVersion)
        ("EditorFirmware=0x{0:X8}" -f $EditorVersion)
        "FirmwareVersionUInt32=$LibrarianVersion"
        "SymbolCount=$SymbolCount"
        ("SymbolTableCrc32=0x{0:X8}" -f $SymbolCrc32)
        "PresetFile=$($preset.Name)"
        "PresetLength=$($preset.Length)"
        "PresetSha256=$(Get-Sha256Hex $PresetInfo.RawPath)"
        "SymbolTableRawFile=$($symbolRaw.Name)"
        "SymbolTableRawLength=$($symbolRaw.Length)"
        "SymbolTableRawSha256=$(Get-Sha256Hex $SymbolRawPath)"
        "SymbolIndexFile=$($symbolText.Name)"
        "SymbolIndexLength=$($symbolText.Length)"
        "SymbolIndexSha256=$(Get-Sha256Hex $SymbolTextPath)"
    )
    $content = $lines -join [Environment]::NewLine
    $stream = [IO.File]::Open($manifestPath,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
        $bytes = [Text.UTF8Encoding]::new($true).GetBytes($content + [Environment]::NewLine)
        $stream.Write($bytes,0,$bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }

    return [pscustomobject]@{ Path=$manifestPath; FirmwareVersion=$LibrarianVersion; PresetSha256=(Get-Sha256Hex $PresetInfo.RawPath) }
}

function Get-PresetDecodeReport([byte[]]$Body, [string[]]$SymbolNames) {
    $lines = New-Object 'System.Collections.Generic.List[string]'
    $offset = 0; $recordCount = 0; $hasSection = $false; $hasMagic = $false; $hasSectionEnd = $false
    $lines.Add("Tamanho bruto: $($Body.Length) bytes")
    while (($offset + 6) -le $Body.Length) {
        $start = $offset; $key = [BitConverter]::ToInt32($Body,$offset); $type = [BitConverter]::ToUInt16($Body,$offset+4); $offset += 6
        $raw = [byte[]]@(); $value = ''
        switch ($type) {
            0 { $value = '(sem payload)' }
            { $_ -in 1,2,3,7 } {
                if (($offset+4) -gt $Body.Length) { $offset=$start; break }
                $raw=$Body[$offset..($offset+3)]; $offset+=4
                if ($type -eq 3) { $value=[BitConverter]::ToSingle($raw,0).ToString('R',[Globalization.CultureInfo]::InvariantCulture) }
                else { $value=[BitConverter]::ToInt32($raw,0).ToString() }
            }
            4 {
                if (($offset+4) -gt $Body.Length) { $offset=$start; break }
                $len=[BitConverter]::ToInt32($Body,$offset); $offset+=4
                if ($len -lt 0 -or ($offset+$len) -gt $Body.Length) { $offset=$start; break }
                if ($len -gt 0) { $raw=$Body[$offset..($offset+$len-1)] }
                $offset+=$len; $value=[Text.Encoding]::ASCII.GetString($raw).TrimEnd([char]0)
            }
            default { $offset=$start; break }
        }
        if ($offset -eq $start) { break }
        $recordCount++
        $keyName = switch ($key) {
            -2147483648 { $hasSection=$true; 'SECTION' }
            -2147483647 { $hasMagic=$true; 'MAGIC' }
            -2147483646 { $hasSectionEnd=$true; 'SECTION_END' }
            -2147483645 { 'BLOCK' }
            -2147483643 { 'FLOW' }
            -2147483642 { 'PARAM_COUNT' }
            default {
                if ($key -ge 0 -and $key -lt $SymbolNames.Length) { "SYM:$($SymbolNames[$key])" }
                else {
                    # Preserve the exact 32-bit bit pattern for reserved/unknown
                    # negative markers without a signed-to-UInt32 cast (PS 5.1 rejects it).
                    $keyBytes = [BitConverter]::GetBytes([int32]$key)
                    $keyHex = [BitConverter]::ToUInt32($keyBytes,0).ToString('X8')
                    "KEY:0x$keyHex"
                }
            }
        }
        # BLOCK and FLOW payloads are symbol-table indices, not model names or
        # arbitrary numeric IDs. Resolve them against the exact table downloaded
        # from this amplifier/firmware for this session.
        if (($keyName -eq 'BLOCK' -or $keyName -eq 'FLOW') -and $raw.Length -eq 4) {
            $symbolId = [BitConverter]::ToInt32($raw,0)
            if ($symbolId -ge 0 -and $symbolId -lt $SymbolNames.Length) {
                $value = "$symbolId ($($SymbolNames[$symbolId]))"
            } else {
                $value = "$symbolId (símbolo fora da tabela)"
            }
        }
        if ($type -eq 4 -and $key -eq -2147483647 -and $value -notin @('PSRP','TRTG')) { $lines.Add("AVISO: magic inesperado '$value'") }
        $lines.Add(('{0:D4} offset={1} key={2} type={3} value={4}' -f $recordCount,$start,$keyName,$type,$value))
    }
    $tail = $Body.Length-$offset
    if ($tail -gt 0) { $lines.Add("Cauda não decodificada: $tail bytes (preservada no arquivo bruto).") }
    $valid = ($recordCount -ge 3 -and $hasSection -and $hasMagic -and $hasSectionEnd)
    $lines.Insert(1,"Registros reconhecidos: $recordCount")
    $lines.Insert(2,"Estrutura básica: $(if ($valid) {'válida'} else {'NÃO VALIDADA'})")
    return [pscustomobject]@{IsValid=$valid;RecordCount=$recordCount;TailBytes=$tail;Text=($lines -join [Environment]::NewLine)}
}

function Save-LivePreset($Response, [string[]]$SymbolNames) {
    if ($null -eq $Response) { throw 'GET_PRESET_FILE (-1) expirou; nenhuma repetição será feita.' }
    if ($Response.Type -ne 1) { throw "Tipo de registro inesperado: $($Response.Type)" }
    if ($Response.Data.Length -lt 5) { throw "Resposta curta demais: $($Response.Data.Length) bytes." }
    $result=[BitConverter]::ToInt32($Response.Data,0)
    if ($result -ne 0) { throw "GET_PRESET_FILE (-1) retornou erro: $result" }
    $body=New-Object byte[] ($Response.Data.Length-4)
    [Array]::Copy($Response.Data,4,$body,0,$body.Length)
    if ($body.Length -lt 32 -or $body.Length -gt 4096) { throw "Tamanho do timbre fora do limite seguro (32..4096): $($body.Length)." }
    # Preserve the exact bytes before attempting semantic decoding, even if a new
    # firmware variant contains records this decoder does not yet understand.
    $folder=Split-Path -Parent $script:LogPath
    $stamp=Get-Date -Format 'yyyyMMdd_HHmmss'
    $rawPath=Join-Path $folder ("AmpAll_LivePreset_{0}.bin" -f $stamp)
    $reportPath=Join-Path $folder ("AmpAll_LivePreset_{0}_decoded.txt" -f $stamp)
    [IO.File]::WriteAllBytes($rawPath,$body)
    $decoded=Get-PresetDecodeReport $body $SymbolNames
    $report=@(
        'AmpAll — leitura somente do timbre ativo'
        "Data: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
        'Comando: Librarian GET_PRESET_FILE (0x0B)'
        'Índice solicitado: -1 (0xFFFFFFFF)'
        "Código de resultado: $result"
        "Bytes recebidos: $($body.Length)"
        "SHA256: $((Get-FileHash -LiteralPath $rawPath -Algorithm SHA256).Hash)"
        ''
        $decoded.Text
        ''
        "Arquivo bruto: $rawPath"
    ) -join [Environment]::NewLine
    # UTF-8 with BOM keeps Portuguese accents readable in Windows PowerShell/Notepad.
    [IO.File]::WriteAllText($reportPath,$report,[Text.UTF8Encoding]::new($true))
    if (-not $decoded.IsValid) { throw "Bytes brutos preservados em $rawPath; estrutura ainda não validada. Consulte $reportPath." }
    $sha256 = (Get-FileHash -LiteralPath $rawPath -Algorithm SHA256).Hash.ToUpperInvariant()
    Write-Host "[LIVE PRESET] $($body.Length) bytes; $($decoded.RecordCount) registros; cauda=$($decoded.TailBytes)."
    Write-Host "[LIVE PRESET RAW] $rawPath"
    Write-Host "[LIVE PRESET REPORT] $reportPath"
    return [pscustomobject]@{ RawPath=$rawPath; ReportPath=$reportPath; Length=$body.Length; Sha256=$sha256 }
}

function Run-Probe {
    $script:Editor = New-ServiceState 'Editor' 0x03ED 0x2002
    $script:Librarian = New-ServiceState 'Librarian' 0x03EF 0x2003
    $script:PortObj = New-Object System.IO.Ports.SerialPort
    $script:PortObj.PortName = $Port
    $script:PortObj.BaudRate = 115200
    $script:PortObj.Parity = [System.IO.Ports.Parity]::None
    $script:PortObj.DataBits = 8
    $script:PortObj.StopBits = [System.IO.Ports.StopBits]::One
    $script:PortObj.Handshake = [System.IO.Ports.Handshake]::None
    $script:PortObj.ReadTimeout = 100
    $script:PortObj.WriteTimeout = 1000
    $script:PortObj.DtrEnable = $false
    $script:PortObj.RtsEnable = $false
    $script:RxBuffer = New-Object 'System.Collections.Generic.List[byte]'
    $script:Clock = [Diagnostics.Stopwatch]::StartNew()
    $script:TxSeq = 0; $script:RxSeq = 0; $script:PeerAck = 0
    $script:Synced = $false; $script:HeardFrame = $false
    $script:LastRsmcTx = 0; $script:LastStreamTx = 0
    $script:ValidFrames = 0; $script:BadHeader = 0; $script:BadPayload = 0; $script:BadLength = 0

    try {
        $script:PortObj.Open()
        Write-Host "[OPEN] $Port aberto em 115200 8N1."
        Write-Host "Consultas somente leitura: inicialização, tabela de símbolos e timbre ATIVO (-1)."
        Write-Host "Nenhum slot salvo (0..99) será consultado; nenhum preset será carregado, gravado ou alterado."
        Send-Iap 'IAP x STOP' 500
        Send-Iap 'IAP x OK' 300
        Send-Iap 'IAP x START' 600
        if (-not (Sync-Peer)) { throw 'Sem resposta RSMC válida; nenhum CONNECT foi enviado.' }

        Send-RsmcPayload (Build-ConnectSegment $script:Editor)
        Send-RsmcPayload (Build-ConnectSegment $script:Librarian)
        Write-Host '[TX] CONNECT Editor + Librarian enviados.'
        # The physical capture showed valid CONNECT replies arriving just
        # after the former 5-second deadline, during orderly shutdown. Allow
        # a bounded 15-second response window before declaring failure.
        $connectStarted = $script:Clock.ElapsedMilliseconds
        $deadline = $connectStarted + 15000
        while ($script:Clock.ElapsedMilliseconds -lt $deadline -and (-not $script:Editor.Connected -or -not $script:Librarian.Connected)) { Pump 20 }
        $connectElapsed = $script:Clock.ElapsedMilliseconds - $connectStarted
        Write-Host "[CONNECT] Editor=$($script:Editor.Connected); Librarian=$($script:Librarian.Connected); elapsed=$($connectElapsed)ms"
        if (-not $script:Editor.Connected -or -not $script:Librarian.Connected) {
            throw 'CONNECT não confirmado nos dois serviços em 15 s; encerrando sem novas tentativas.'
        }

        $hello = [byte[]](1,0,0,0)
        Send-ServiceBytes $script:Librarian $hello
        Write-Host '[TX] Librarian hello 01 00 00 00 enviado.'
        $deadline = $script:Clock.ElapsedMilliseconds + 3000
        while ($script:Clock.ElapsedMilliseconds -lt $deadline -and $script:Librarian.Skip -gt 0) { Pump 20 }
        if ($script:Librarian.Skip -gt 0) {
            throw 'Hello Librarian não confirmado; abortando antes de comandos de serviço.'
        }

        Write-Host '[LIBRARIAN HELLO] recebido.'
        $librarianVersionRecord = Show-Query $script:Librarian 1 'Librarian GET_VERSION'
        $librarianVersion = Get-FirmwareVersion $librarianVersionRecord 'Librarian'
        Show-Query $script:Librarian 5 'Librarian GET_NUM_PRESETS' | Out-Null

        $sizeRecord = Show-Query $script:Librarian 2 'Librarian GET_SYMBOL_TABLE_SIZE'
        if ($null -eq $sizeRecord -or $sizeRecord.Data.Length -lt 4) { throw 'Tamanho da tabela de símbolos não recebido.' }
        $expectedSize = [BitConverter]::ToUInt32($sizeRecord.Data, 0)
        if ($expectedSize -lt 64 -or $expectedSize -gt 500000) { throw "Tamanho de tabela fora do limite: $expectedSize" }
        Write-Host "[SYMBOLS] Baixando tabela de símbolos ($expectedSize bytes), somente leitura."
        $tableRecord = Send-Command $script:Librarian 3 ([byte[]]@()) 60000
        if ($null -eq $tableRecord) { throw 'Download da tabela de símbolos expirou; nenhuma repetição será tentada.' }
        if ($tableRecord.Data.Length -eq ($expectedSize + 4)) {
            if ([BitConverter]::ToInt32($tableRecord.Data, 0) -ne 0) { throw 'Resposta de download da tabela trouxe código de erro.' }
            $symbolTable = $tableRecord.Data[4..($tableRecord.Data.Length - 1)]
        } elseif ($tableRecord.Data.Length -eq $expectedSize) {
            $symbolTable = $tableRecord.Data
        } else {
            throw "Tamanho retornado da tabela não confere: esperado=$expectedSize recebido=$($tableRecord.Data.Length)"
        }
        if ($symbolTable.Length -lt 8) { throw 'Tabela de símbolos menor que o cabeçalho mínimo.' }
        $symbolCount = [BitConverter]::ToInt32($symbolTable, 0)
        $declaredSize = [BitConverter]::ToInt32($symbolTable, 4)
        $nameOffset64 = 8L + ([long]$symbolCount * 12L)
        if ($symbolCount -lt 1 -or $symbolCount -gt 100000 -or $declaredSize -ne $symbolTable.Length -or $nameOffset64 -ge $symbolTable.Length) {
            throw "Cabeçalho de tabela inválido: count=$symbolCount total=$declaredSize bytes=$($symbolTable.Length)"
        }
        $nameOffset = [int]$nameOffset64
        $nameBlob = [Text.Encoding]::ASCII.GetString($symbolTable, $nameOffset, $symbolTable.Length - $nameOffset)
        $names = $nameBlob.Split([char]0)
        if ($names.Length -gt 0 -and $names[$names.Length - 1] -eq '') {
            if ($names.Length -eq 1) { $names = [string[]]@() }
            else { $names = $names[0..($names.Length - 2)] }
        }
        if ($names.Length -ne $symbolCount) { throw "Quantidade de nomes não confere: header=$symbolCount nomes=$($names.Length)" }
        # Keep a local copy of the exact amp/firmware dictionary so future
        # offline decoding never depends on another hardware query.
        $symbolStamp = Get-Date -Format 'yyyyMMdd_HHmmss'
        $symbolFolder = Split-Path -Parent $script:LogPath
        $symbolRawPath = Join-Path $symbolFolder ("AmpAll_SymbolTable_{0}.bin" -f $symbolStamp)
        $symbolTextPath = Join-Path $symbolFolder ("AmpAll_SymbolTable_{0}.txt" -f $symbolStamp)
        [IO.File]::WriteAllBytes($symbolRawPath,$symbolTable)
        $symbolLines = New-Object 'System.Collections.Generic.List[string]'
        for ($symbolId=0; $symbolId -lt $names.Length; $symbolId++) {
            $symbolLines.Add(('{0:D4};{1}' -f $symbolId,$names[$symbolId]))
        }
        [IO.File]::WriteAllText($symbolTextPath,($symbolLines -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
        Write-Host "[SYMBOLS FILE] Binário: $symbolRawPath"
        Write-Host "[SYMBOLS FILE] Índice: $symbolTextPath"
        $crc = Get-Crc32 $symbolTable
        $crcArgs = [BitConverter]::GetBytes([uint32]$crc)
        Write-Host "[SYMBOLS] Tabela validada: $($symbolTable.Length) bytes, $symbolCount símbolos; CRC32=0x$('{0:X8}' -f $crc)."

        $libHandshake = Send-Command $script:Librarian 4 $crcArgs 4000
        if ($null -eq $libHandshake) {
            Write-Host '[HANDSHAKE] Librarian: timeout sem resposta.'
            throw 'Librarian não respondeu ao handshake da tabela de símbolos.'
        }
        $libResult = if ($libHandshake.Data.Length -ge 4) { [BitConverter]::ToInt32($libHandshake.Data, 0) } else { $null }
        Write-Host "[HANDSHAKE RX] Librarian dataLen=$($libHandshake.Data.Length) data=$(Get-Hex $libHandshake.Data) result=$libResult"
        if ($libHandshake.Data.Length -lt 4 -or $libResult -ne 0) {
            throw "Librarian retornou resultado de handshake diferente de zero/inválido: result=$libResult data=$(Get-Hex $libHandshake.Data)"
        }
        Write-Host '[HANDSHAKE] Librarian aceitou a tabela de símbolos.'

        $editorVersionRecord = Show-Query $script:Editor 1 'Editor GET_VERSION'
        $editorVersion = Get-FirmwareVersion $editorVersionRecord 'Editor'
        if ($editorVersion -ne $librarianVersion) {
            throw ("Firmware divergente entre serviços: Librarian=0x{0:X8}; Editor=0x{1:X8}. Captura abortada." -f $librarianVersion,$editorVersion)
        }
        $editorHandshake = Send-Command $script:Editor 4 $crcArgs 4000
        if ($null -eq $editorHandshake) {
            Write-Host '[HANDSHAKE] Editor: timeout sem resposta.'
            throw 'Editor não respondeu ao handshake da tabela de símbolos.'
        }
        $editorResult = if ($editorHandshake.Data.Length -ge 4) { [BitConverter]::ToInt32($editorHandshake.Data, 0) } else { $null }
        Write-Host "[HANDSHAKE RX] Editor dataLen=$($editorHandshake.Data.Length) data=$(Get-Hex $editorHandshake.Data) result=$editorResult"
        if ($editorHandshake.Data.Length -lt 4 -or $editorResult -ne 0) {
            throw "Editor retornou resultado de handshake diferente de zero/inválido: result=$editorResult data=$(Get-Hex $editorHandshake.Data)"
        }
        Write-Host '[HANDSHAKE] Editor aceitou a tabela de símbolos.'
        Show-Query $script:Editor 0x0F 'Editor GET_DIRTY_STATE' | Out-Null
        Show-Query $script:Editor 0x10 'Editor GET_FBV_STATUS' | Out-Null

        # Android original: GET_PRESET_FILE (0x0B), exclusively LIVE_PRESET (-1).
        # No size query, no saved-slot scan, and no write/load/save command.
        $liveIndex=[BitConverter]::GetBytes([int32]-1)
    Assert-ReadOnlyCommand $script:Librarian 0x0B $liveIndex
        if ((Get-Hex $liveIndex) -ne 'FFFFFFFF') { throw 'Codificação LIVE_PRESET inesperada.' }
        $liveCommand=Get-Hex (Build-CommandRecord 0x0B $liveIndex)
        if ($liveCommand -ne '0B00000004000000FFFFFFFF') { throw "Vetor GET_PRESET_FILE(-1) inesperado: $liveCommand" }
        Write-Host "[LIVE PRESET TX] GET_PRESET_FILE 0x0B, índice -1; $liveCommand"
        $liveRecord=Send-Command $script:Librarian 0x0B $liveIndex 15000
        $presetInfo = Save-LivePreset $liveRecord $names
        $manifest = New-CaptureManifest $symbolFolder $Port $librarianVersion $editorVersion $symbolCount $crc $symbolRawPath $symbolTextPath $presetInfo
        Write-Host "[CAPTURE MANIFEST] $($manifest.Path)"
        Write-Host "[CAPTURE MANIFEST] Preset SHA256=$($manifest.PresetSha256); firmware=0x$('{0:X8}' -f $manifest.FirmwareVersion); índice e preset vinculados por hashes da mesma sessão."
        Write-Host '[LIMIT] Timbre ativo lido e validado. Nenhum slot salvo foi consultado; nada foi carregado/gravado; nenhum parâmetro foi alterado.'
    }
    finally {
        try {
            if ($script:PortObj.IsOpen) {
                $stop = [Text.Encoding]::ASCII.GetBytes('IAP x STOP')
                $script:PortObj.Write($stop, 0, $stop.Length)
                Write-Host '[TX] IAP x STOP enviado para encerrar a sessão.'
                Pump 250
            }
        } catch { Write-Host "[CLOSE WARNING] $($_.Exception.Message)" }
        try { if ($script:PortObj.IsOpen) { $script:PortObj.Close() } } catch {}
        Write-Host "[CLOSE] Porta fechada. RSMC válidos=$script:ValidFrames; CRC header inválido=$script:BadHeader; CRC payload inválido=$script:BadPayload; comprimento inválido=$script:BadLength."
    }
}

if ($SelfTest) {
    if ((Get-Crc16 ([Text.Encoding]::ASCII.GetBytes('123456789'))) -ne 0x29B1) { throw 'CRC16 self-test falhou' }
    $crc32Test = Get-Crc32 ([Text.Encoding]::ASCII.GetBytes('123456789'))
    if ([uint64]$crc32Test -ne 3421780262L) { throw ("CRC32 self-test falhou: recebido 0x{0:X8}" -f $crc32Test) }
    $handshakeVector = Get-Hex (Build-CommandRecord 4 ([byte[]](0x1E,0x29,0x8B,0xB6)))
    if ($handshakeVector -ne '04000000040000001E298BB6') { throw "Handshake command vector falhou: $handshakeVector" }
    $edState = New-ServiceState 'Editor' 0x03ED 0x2002
    $libState = New-ServiceState 'Librarian' 0x03EF 0x2003
    $ed = Get-Hex (Build-ConnectSegment $edState)
    $lib = Get-Hex (Build-ConnectSegment $libState)
    if ($ed -ne '0C0000280220ED030000E4000001002100100000') { throw "Editor CONNECT vector falhou: $ed" }
    if ($lib -ne '0C0000280320EF030000E4000001002100100000') { throw "Librarian CONNECT vector falhou: $lib" }
    $svc = New-ServiceState 'Librarian' 0x03EF 0x2003
    $hello = Get-Hex (Build-DataSegment $svc ([byte[]](1,0,0,0)) 0 4)
    if ($hello -ne '0C0000180320EF03000200040010000001000000') { throw "Librarian hello vector falhou: $hello" }
    $cmd = New-Object byte[] 8; Set-U32 $cmd 0 1; Set-U32 $cmd 4 0
    if ((Get-Hex $cmd) -ne '0100000000000000') { throw 'GET_VERSION vector falhou' }
    $wrapped = Get-Hex (Build-Rsmc 106 67 75 (Build-ConnectSegment (New-ServiceState 'Editor' 0x03ED 0x2002)))
    if ($wrapped -ne '5555006A434B140057E327860C0000280220ED030000E4000001002100100000') { throw "RSMC wrapper vector falhou: $wrapped" }

    # Exercise the exact inbound CONNECT decoding/state transition seen in the
    # physical capture. This catches a parser that logs CONNECT but fails to
    # retain the connected state used by the next phase.
    $script:Editor = New-ServiceState 'Editor' 0x03ED 0x2002
    $script:Librarian = New-ServiceState 'Librarian' 0x03EF 0x2003
    $rxEditor = [byte[]](0x0C,0x00,0x00,0x28,0xED,0x03,0x02,0x20,0x00,0x00,0xE4,0x00,0x01,0x00,0x01,0x00,0x02,0x00,0x00,0x00)
    $rxLibrarian = [byte[]](0x0C,0x00,0x00,0x28,0xEF,0x03,0x03,0x20,0x00,0x00,0xE4,0x00,0x01,0x00,0x01,0x00,0x02,0x00,0x00,0x00)
    Process-BspFrame $rxEditor
    Process-BspFrame $rxLibrarian
    if (-not $script:Editor.Connected -or -not $script:Librarian.Connected) {
        throw "Inbound CONNECT state self-test falhou: Editor=$($script:Editor.Connected), Librarian=$($script:Librarian.Connected)"
    }
    $liveIndex=[BitConverter]::GetBytes([int32]-1)
    $liveVector=Get-Hex (Build-CommandRecord 0x0B $liveIndex)
    $allowTests = @(
        @{ Service=$script:Librarian; Id=1; Args=[byte[]]@(); Allow=$true; Name='Librarian GET_VERSION' },
        @{ Service=$script:Librarian; Id=5; Args=[byte[]]@(); Allow=$true; Name='Librarian GET_NUM_PRESETS count only' },
        @{ Service=$script:Librarian; Id=0x0B; Args=$liveIndex; Allow=$true; Name='Librarian GET_PRESET_FILE(-1)' },
        @{ Service=$script:Editor; Id=0x0F; Args=[byte[]]@(); Allow=$true; Name='Editor GET_DIRTY_STATE' },
        @{ Service=$script:Librarian; Id=0x0B; Args=[BitConverter]::GetBytes([int32]0); Allow=$false; Name='saved preset index 0 blocked' },
        @{ Service=$script:Librarian; Id=0x0C; Args=[byte[]]@(); Allow=$false; Name='SET_PRESET_FILE blocked' },
        @{ Service=$script:Editor; Id=0x0A; Args=[byte[]]@(); Allow=$false; Name='SET_DSP_MODEL_PARAM blocked' },
        @{ Service=$script:Editor; Id=0x08; Args=[byte[]]@(); Allow=$false; Name='LOAD_DSP_MODEL blocked' }
    )
    foreach ($case in $allowTests) {
        $accepted = $true
        try { Assert-ReadOnlyCommand $case.Service $case.Id $case.Args } catch { $accepted = $false }
        if ($accepted -ne $case.Allow) { throw "Read-only command policy self-test falhou: $($case.Name)" }
    }
    Write-Host '[SELFTEST] Política de comandos somente leitura: permitidos validados; escrita e slots salvos bloqueados.'

    # Exercise the transport-boundary guard directly. The service is synthetic,
    # and the blocked record must throw before any serial/RSMC send is attempted.
    $transportGuardService = New-ServiceState 'Librarian' 0x03EF 0x2003
    $transportGuardService.Connected = $true
    $transportGuardService.PeerEdge = 4096
    $blockedRawCommand = Build-CommandRecord 0x0C ([byte[]]@())
    $rawWriteRejected = $false
    try { Send-ServiceBytes $transportGuardService $blockedRawCommand } catch { $rawWriteRejected = $true }
    if (-not $rawWriteRejected -or $transportGuardService.TxSent -ne 0) {
        throw 'Transport boundary allowed a raw write command or consumed stream credit.'
    }
    $malformedRawCommand = [byte[]](1,0,0,0,4,0,0,0,1)
    $malformedRejected = $false
    try { Send-ServiceBytes $transportGuardService $malformedRawCommand } catch { $malformedRejected = $true }
    if (-not $malformedRejected -or $transportGuardService.TxSent -ne 0) {
        throw 'Transport boundary accepted a malformed application record.'
    }
    $wrongIdentityHelloService = New-ServiceState 'Librarian' 0x03ED 0x2002
    $wrongIdentityHelloService.Connected = $true
    $wrongIdentityRejected = $false
    try { Send-ServiceBytes $wrongIdentityHelloService ([byte[]](1,0,0,0)) } catch { $wrongIdentityRejected = $true }
    if (-not $wrongIdentityRejected -or $wrongIdentityHelloService.TxSent -ne 0) {
        throw 'Transport boundary accepted Librarian hello on a mismatched service identity.'
    }
    Write-Host '[SELFTEST] Limite inferior do transporte bloqueia escrita, registros malformados e hello com identidade divergente.'

    if ($liveVector -ne '0B00000004000000FFFFFFFF') { throw "GET_PRESET_FILE(-1) vector falhou: $liveVector" }

    # Three distinct ahead-of-order BSP sequence numbers break only their own service.
    # Repeated copies of the same future segment are retransmissions, not additional gaps.
    $script:Librarian.LastRxCtr=10
    $script:Librarian.GapRun=0
    $script:Librarian.LastGapCtr=-1
    $gapFrame=New-Object byte[] 16
    Set-U32 $gapFrame 0 ([uint32]((1 -shl 28) -bor (2 -shl 26) -bor 8))
    Set-U32 $gapFrame 4 ([uint32]((0x2003 -shl 16) -bor 0x03EF))
    Set-U32 $gapFrame 8 ([uint32](10 -shl 8))
    Set-U32 $gapFrame 12 4096
    Process-BspFrame $gapFrame
    if ($script:Librarian.GapRun -ne 0 -or $script:Librarian.Broken) { throw 'BSP duplicate incorrectly counted as a sequence gap.' }
    foreach ($ctr in @(12,13,12)) {
        Set-U32 $gapFrame 8 ([uint32]($ctr -shl 8))
        Process-BspFrame $gapFrame
    }
    if ($script:Librarian.GapRun -ne 2 -or $script:Librarian.Broken) {
        throw 'Interleaved retransmission of an ahead-of-order BSP segment was counted twice.'
    }
    $ctr=14
    Set-U32 $gapFrame 8 ([uint32]($ctr -shl 8))
    Process-BspFrame $gapFrame
    if (-not $script:Librarian.Broken) { throw 'BSP gap self-test failed to break the Librarian stream after three distinct future segments.' }
    if ($script:Editor.Broken) { throw 'BSP gap in Librarian incorrectly broke Editor stream.' }

    $parserSvc=New-ServiceState 'Librarian' 0x03EF 0x2003
    $parserSvc.Skip=0 # Hello is already consumed in this isolated parser test.
    $recordBytes=New-Object byte[] 12
    Set-U32 $recordBytes 0 1; Set-U32 $recordBytes 4 4; Set-U32 $recordBytes 8 0
    Process-RecordBytes $parserSvc ([byte[]]$recordBytes[0..5])
    if ($parserSvc.Responses.Count -ne 0) { throw 'Parser aceitou registro incompleto.' }
    Process-RecordBytes $parserSvc ([byte[]]$recordBytes[6..11])
    if ($parserSvc.Responses.Count -ne 1) { throw 'Parser não remontou resposta fragmentada.' }
    $parsed=$parserSvc.Responses.Dequeue()
    if ($parsed.Type -ne 1 -or $parsed.Data.Length -ne 4 -or [BitConverter]::ToInt32($parsed.Data,0) -ne 0) { throw 'Resposta fragmentada incorreta.' }
    # Decode a minimal synthetic preset envelope and reject a truncated record.
    $synthetic=New-Object 'System.Collections.Generic.List[byte]'
    $part=New-Object byte[] 10
    [BitConverter]::GetBytes([int32]::MinValue).CopyTo($part,0); [BitConverter]::GetBytes([uint16]2).CopyTo($part,4); Set-U32 $part 6 1
    $synthetic.AddRange($part)
    $magic=New-Object byte[] 14
    [BitConverter]::GetBytes([int32]([int32]::MinValue+1)).CopyTo($magic,0); [BitConverter]::GetBytes([uint16]4).CopyTo($magic,4); Set-U32 $magic 6 4
    [Text.Encoding]::ASCII.GetBytes('PSRP').CopyTo($magic,10)
    $synthetic.AddRange($magic)
    $blockMarker=New-Object byte[] 10
    [BitConverter]::GetBytes([int32]([int32]::MinValue+3)).CopyTo($blockMarker,0)
    [BitConverter]::GetBytes([uint16]2).CopyTo($blockMarker,4)
    Set-U32 $blockMarker 6 1
    $synthetic.AddRange($blockMarker)
    $flowMarker=New-Object byte[] 10
    [BitConverter]::GetBytes([int32]([int32]::MinValue+5)).CopyTo($flowMarker,0)
    [BitConverter]::GetBytes([uint16]2).CopyTo($flowMarker,4)
    Set-U32 $flowMarker 6 2
    $synthetic.AddRange($flowMarker)
    $end=New-Object byte[] 6
    [BitConverter]::GetBytes([int32]([int32]::MinValue+2)).CopyTo($end,0); [BitConverter]::GetBytes([uint16]0).CopyTo($end,4)
    $synthetic.AddRange($end)
    # Unknown reserved negative keys must render as their unsigned 32-bit hex,
    # not throw under Windows PowerShell 5.1.
    $unknown=New-Object byte[] 10
    [BitConverter]::GetBytes([int32]([int32]::MinValue+4)).CopyTo($unknown,0)
    [BitConverter]::GetBytes([uint16]2).CopyTo($unknown,4)
    Set-U32 $unknown 6 1
    $synthetic.AddRange($unknown)
    $decodeTest=Get-PresetDecodeReport ($synthetic.ToArray()) ([string[]]@('Unused','GuitarProc','Screamer'))
    if (-not $decodeTest.IsValid -or $decodeTest.RecordCount -ne 6 -or
        $decodeTest.Text -notmatch 'key=BLOCK type=2 value=1 \(GuitarProc\)' -or
        $decodeTest.Text -notmatch 'key=FLOW type=2 value=2 \(Screamer\)' -or
        $decodeTest.Text -notmatch 'KEY:0x80000004') {
        throw 'Preset decode self-test falhou para resolução de BLOCK/FLOW ou marcador reservado negativo.'
    }
    $truncated=[byte[]](0,0,0,128,2,0,1,0)
    $decodeBad=Get-PresetDecodeReport $truncated ([string[]]@())
    if ($decodeBad.IsValid) { throw 'Decoder aceitou preset truncado.' }

    $badSvc=New-ServiceState 'Librarian' 0x03EF 0x2003
    $badSvc.Skip=0
    $badHeader=New-Object byte[] 8; Set-U32 $badHeader 0 1; Set-U32 $badHeader 4 600001
    Process-RecordBytes $badSvc $badHeader
    if (-not $badSvc.Broken) { throw 'Parser não rejeitou tamanho de registro excessivo.' }

    # Synthetic manifest round-trip: no serial port, no hardware, and no live files.
    $manifestTestFolder = Join-Path ([IO.Path]::GetTempPath()) ("AmpAllManifestSelfTest_" + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($manifestTestFolder)
    try {
        $testPreset = Join-Path $manifestTestFolder 'preset.bin'
        $testSymbolsRaw = Join-Path $manifestTestFolder 'symbols.bin'
        $testSymbolsText = Join-Path $manifestTestFolder 'symbols.txt'
        [IO.File]::WriteAllBytes($testPreset,[byte[]](1,2,3,4,5))
        [IO.File]::WriteAllBytes($testSymbolsRaw,[byte[]](9,8,7,6))
        [IO.File]::WriteAllText($testSymbolsText,("0000;Gain" + [Environment]::NewLine + "0001;Drive"),[Text.UTF8Encoding]::new($true))
        $testPresetInfo = [pscustomobject]@{ RawPath=$testPreset; ReportPath=''; Length=5; Sha256=(Get-Sha256Hex $testPreset) }
        $testManifest = New-CaptureManifest $manifestTestFolder 'COM_TEST' ([uint32]0x02600000) ([uint32]0x02600000) 2 ([uint32]0x12345678) $testSymbolsRaw $testSymbolsText $testPresetInfo
        $manifestText = [IO.File]::ReadAllText($testManifest.Path,[Text.Encoding]::UTF8)
        $manifestMap = ConvertFrom-StringData $manifestText
        if ($manifestMap.SchemaVersion -ne '1' -or $manifestMap.ActivePresetIndex -ne '-1' -or
            $manifestMap.PresetFile -ne 'preset.bin' -or $manifestMap.SymbolIndexFile -ne 'symbols.txt' -or
            $manifestMap.PresetSha256 -ne (Get-Sha256Hex $testPreset) -or
            $manifestMap.SymbolIndexSha256 -ne (Get-Sha256Hex $testSymbolsText) -or
            $manifestMap.SymbolTableRawSha256 -ne (Get-Sha256Hex $testSymbolsRaw) -or
            $manifestMap.LibrarianFirmware -ne '0x02600000' -or
            $manifestMap.EditorFirmware -ne '0x02600000') {
            throw 'Capture manifest self-test failed: fields or SHA256 bindings do not match.'
        }
        $mismatchRejected = $false
        try {
            New-CaptureManifest $manifestTestFolder 'COM_TEST' ([uint32]0x02600000) ([uint32]0x02600001) 2 ([uint32]0x12345678) $testSymbolsRaw $testSymbolsText $testPresetInfo | Out-Null
        } catch { $mismatchRejected = $true }
        if (-not $mismatchRejected) { throw 'Capture manifest accepted mismatched service firmware versions.' }
    } finally {
        Remove-Item -LiteralPath $manifestTestFolder -Recurse -Force
    }

    Write-Host 'Nenhuma porta COM foi aberta e nenhum byte foi enviado.'
    return
}

if ([string]::IsNullOrWhiteSpace($LogPath)) {
    $LogPath = Join-Path $PSScriptRoot ("AmpAll_EditorProbe_{0}.txt" -f (Get-Date -Format 'yyyyMMdd_HHmmss'))
}
 $script:LogPath = $LogPath
Write-Host "Relatório: $LogPath"
Start-Transcript -Path $LogPath -Force | Out-Null
try {
    Run-Probe
}
finally {
    Stop-Transcript | Out-Null
}
