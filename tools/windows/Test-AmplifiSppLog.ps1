[CmdletBinding()]
param(
    [string]$Path = '',
    [string]$JsonPath = '',
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'

function New-SppAuditResult([string[]]$Lines) {
    $frameLines = @($Lines | Where-Object { $_ -match '\[FRAME\]' })
    $validFrameLines = @($frameLines | Where-Object { $_ -match 'CRCs=OK' })
    $invalidFrameLines = $frameLines.Count - $validFrameLines.Count
    $rxLines = @($Lines | Where-Object { $_ -match '\[RX ' })
    # Deliberately exclude the separately tagged [TX SPP STOP] line.
    $txLines = @($Lines | Where-Object { $_ -match '\[TX SPP\]' })
    $stopLines = @($Lines | Where-Object { $_ -match '\[TX SPP STOP\]' })
    $crcErrorLines = @($Lines | Where-Object { $_ -match '(?i)CRC.*(FAIL|ERRO|INVALID)' })

    $closeIndex = -1
    for ($i = 0; $i -lt $Lines.Count; $i++) {
        if ($Lines[$i] -match '\[CLOSE\]') {
            $closeIndex = $i
            break
        }
    }

    $postCloseRx = 0
    if ($closeIndex -ge 0) {
        for ($i = $closeIndex + 1; $i -lt $Lines.Count; $i++) {
            if ($Lines[$i] -match '\[RX ') { $postCloseRx++ }
        }
    }

    $passed = (
        $validFrameLines.Count -gt 0 -and
        $invalidFrameLines -eq 0 -and
        $rxLines.Count -gt 0 -and
        $txLines.Count -gt 0 -and
        $stopLines.Count -eq 1 -and
        $crcErrorLines.Count -eq 0
    )

    return [pscustomobject]@{
        Verdict = $(if ($passed) { 'PASS' } else { 'FAIL' })
        ParsedFrames = $frameLines.Count
        FramesWithCrcOk = $validFrameLines.Count
        FramesWithoutCrcOk = $invalidFrameLines
        RxEvents = $rxLines.Count
        EmptyFrameTxEvents = $txLines.Count
        StopTransmissions = $stopLines.Count
        CrcErrorLines = $crcErrorLines.Count
        RxEventsAfterClose = $postCloseRx
        CloseLineFound = ($closeIndex -ge 0)
        Note = 'Transport/control-frame audit only; this does not validate application commands or preset writes.'
    }
}

function Assert-SppAudit([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "SPP log auditor self-test failed: $Name" }
}

if ($SelfTest) {
    $sample = @(
        '[RX 22:45:34.164] 55 55 00 00 00 08 00 00 00 00 03 6B',
        '[RX 22:45:34.179] 55 55 00 00 00 08 00 00 00 00 03 6B',
        '[FRAME] controle=0x00 TXseq=0 ACK=0 RX-window-end=8 payload=0 CRCs=OK',
        '[TX SPP] 55 55 00 00 00 08 00 00 00 00 03 6B',
        '[TX SPP STOP] 49 41 50 20 78 20 53 54 4F 50',
        '[CLOSE] Porta serial fechada.',
        '[RX 22:45:47.993] 55 55 00 00 00 08 00 00 00 00 03 6B'
    )
    $result = New-SppAuditResult $sample
    Assert-SppAudit ($result.Verdict -eq 'PASS') 'valid transport log returns PASS'
    Assert-SppAudit ($result.ParsedFrames -eq 1 -and $result.FramesWithCrcOk -eq 1) 'frame counters'
    Assert-SppAudit ($result.RxEvents -eq 3) 'RX events counted independently of parsed frames'
    Assert-SppAudit ($result.EmptyFrameTxEvents -eq 1 -and $result.StopTransmissions -eq 1) 'TX and STOP counters are distinct'
    Assert-SppAudit ($result.RxEventsAfterClose -eq 1) 'post-close buffered RX warning counter'

    $badSample = @(
        '[FRAME] controle=0x00 TXseq=0 ACK=0 RX-window-end=8 payload=0 CRCs=FAIL',
        '[CRC ERROR] header CRC invalid'
    )
    $badResult = New-SppAuditResult $badSample
    Assert-SppAudit ($badResult.Verdict -eq 'FAIL') 'CRC failure returns FAIL'
    Assert-SppAudit ($badResult.FramesWithoutCrcOk -eq 1 -and $badResult.CrcErrorLines -ge 1) 'bad frame counters'

    Write-Host 'SELF-TEST OK: valid/invalid logs, RX/TX/STOP counters and post-close RX accounting.'
    Write-Host 'Nenhuma porta COM foi aberta e nenhum byte foi enviado.'
    return
}

if ([string]::IsNullOrWhiteSpace($Path)) {
    throw 'Informe -Path com o arquivo de log SPP a auditar.'
}
if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
    throw "Arquivo de log não encontrado: $Path"
}

$lines = @(Get-Content -LiteralPath $Path)
$result = New-SppAuditResult $lines

Write-Host '===== AUDITORIA SPP =====' -ForegroundColor Cyan
Write-Host ("Resultado:                 {0}" -f $result.Verdict)
Write-Host ("Quadros identificados:     {0}" -f $result.ParsedFrames)
Write-Host ("Quadros CRC OK:            {0}" -f $result.FramesWithCrcOk)
Write-Host ("Quadros sem CRC OK:        {0}" -f $result.FramesWithoutCrcOk)
Write-Host ("Recepções RX:              {0}" -f $result.RxEvents)
Write-Host ("Transmissões TX vazias:    {0}" -f $result.EmptyFrameTxEvents)
Write-Host ("Comando STOP:              {0}" -f $result.StopTransmissions)
Write-Host ("Linhas de erro CRC:        {0}" -f $result.CrcErrorLines)
Write-Host ("RX após fechamento:        {0}" -f $result.RxEventsAfterClose)
Write-Host $result.Note

if (-not [string]::IsNullOrWhiteSpace($JsonPath)) {
    $json = $result | ConvertTo-Json -Depth 4
    [IO.File]::WriteAllText($JsonPath, $json, [Text.UTF8Encoding]::new($false))
    Write-Host "JSON salvo em: $JsonPath"
}

if ($result.Verdict -ne 'PASS') {
    throw 'Auditoria SPP reprovada; verifique o log antes de qualquer outra etapa.'
}
