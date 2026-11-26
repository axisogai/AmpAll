# AmpAll — resultado do inventário MIDI do Windows (AMPLIFi 75)

Data: 2026-11-26

## Resultado físico informado pelo usuário

O usuário executou `tools/windows/Inspect-AmplifiMidi.ps1` no Windows PowerShell 5.1, com o AMPLIFi 75 conectado e ligado. Saída integral:

```text
=== WINDOWS MIDI INVENTORY (READ ONLY) ===
MIDI input devices: 0
MIDI output devices: 1
OUT[0] Name=Microsoft GS Wavetable Synth MID=0x0001 PID=0x001B Driver=1.00 Technology=7 Voices=32 Notes=32 Channels=0xFFFF Support=0x00000001
No MIDI device was opened; no MIDI data was sent.
```

## Interpretação

- WinMM não enumera nenhum dispositivo MIDI de entrada.
- A única saída enumerada é `Microsoft GS Wavetable Synth`, sintetizador virtual/software do Windows. Não é um endpoint Line 6 nem uma porta de saída para o AMPLIFi.
- Portanto, nesta instalação/configuração, o AMPLIFi 75 não está exposto como porta MIDI WinMM utilizável por aplicativos Windows.
- O teste foi somente inventário: nenhuma porta foi aberta e nenhum dado MIDI foi enviado.

## Reconciliação com a análise estática do driver

A análise estática de `l6Amplifi.sys` continua válida: o binário contém pinos MIDI capture/render, IOCTLs internos de ativação/desativação/render/retrieve, dispatcher específico e decodificação de USB-MIDI Event Packets no callback Bulk.

O inventário físico negativo mostra, porém, que a presença dessas rotinas no driver não se traduz automaticamente em uma porta MIDI WinMM enumerada para este AMPLIFi 75. As rotinas podem ser infraestrutura genérica/reutilizada, depender de outro caminho de ativação/configuração, ou não estar habilitadas/expostas para este PID/firmware/instalação. Não há evidência suficiente para escolher entre essas explicações.

## Decisão para o AmpAll

1. Não implementar integração MIDI WinMM para AMPLIFi 75 com base apenas no driver estático.
2. Não enviar Note, CC, Program Change ou SysEx ao equipamento.
3. Não tratar `Microsoft GS Wavetable Synth` como dispositivo AMPLIFi.
4. Manter Bluetooth SPP como caminho primário de controle enquanto a investigação de protocolo prossegue.
5. Manter a hipótese USB separada: a consulta EP0 de versão ToneMatch funcionou, e o driver possui infraestrutura Bulk proprietária; isso não demonstra controle de presets via USB.
6. Uma eventual investigação MIDI adicional deverá ser estática (rastreamento de ativação/enumeração no driver e INF) ou baseada em captura passiva de software oficial. Não requer repetir o inventário WinMM, salvo se driver, instalação ou firmware forem alterados.

## Estado atualizado

- MIDI WinMM IN do AMPLIFi 75: **não enumerado (0 dispositivos)**.
- MIDI WinMM OUT do AMPLIFi 75: **não enumerado**; a única saída é o sintetizador Microsoft GS.
- Infraestrutura MIDI interna no binário Line 6: **confirmada estaticamente**.
- Aceitação de comandos MIDI/SysEx pelo firmware AMPLIFi 75: **não comprovada**.
- MIDI enviado ao amplificador nesta investigação: **nenhum**.
- Controle de presets/efeitos via USB/MIDI: **não implementado e não comprovado**.
