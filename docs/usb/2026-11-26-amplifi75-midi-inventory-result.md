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

A análise estática de `l6Amplifi.sys` continua válida: o binário contém nomes de pinos MIDI capture/render, IOCTLs internos de ativação/desativação/render/retrieve, um dispatcher específico e decodificação de USB-MIDI Event Packets no callback Bulk.

A revisão complementar do INF e do filtro AVStream ajuda a explicar por que esse código interno não resultou em portas WinMM:

- Na seção `[l6Amplifi.NTamd64.Interfaces]`, o INF registra interfaces Kernel Streaming para `KSCATEGORY_AUDIO`, `KSCATEGORY_CAPTURE` e `KSCATEGORY_RENDER`; não há `AddInterface` para MIDI.
- A seção `[Avstream.AddReg]` registra `wave,midi,mixer,aux` e aponta os drivers WDMAudio correspondentes. Isso configura a integração genérica com o subsistema multimídia, mas, isoladamente, não cria uma porta MIDI nem prova que o dispositivo forneça um pin MIDI.
- O binário `l6Amplifi_AvsFilter.sys` contém as identificações de criação de filter factory “Audio Capture” e “Audio Render”. A inspeção de strings não encontrou factory identificada como MIDI nesse filtro.
- Os nomes `AVSM_MIDI_CAPTURE_PIN` e `AVSM_MIDI_RENDER_PIN` estão no driver principal `l6Amplifi.sys`, não no filtro AVStream. A presença desses nomes e handlers internos não basta para demonstrar que exista uma topologia KS MIDI publicada para o dispositivo.

A leitura mais conservadora é que o pacote inclui infraestrutura MIDI interna ou reutilizada, mas a configuração INF/AVStream observada não demonstra que ela seja exposta como endpoint MIDI para o AMPLIFi 75. O inventário WinMM negativo confirma o resultado prático no computador testado. Não podemos concluir que todo caminho MIDI interno seja impossível; apenas que não há porta MIDI WinMM disponível nesta configuração.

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
- Exposição de topologia MIDI pelo INF/AVStream fornecido: **não demonstrada**; o INF registra somente interfaces KS de áudio.
- Aceitação de comandos MIDI/SysEx pelo firmware AMPLIFi 75: **não comprovada**.
- MIDI enviado ao amplificador nesta investigação: **nenhum**.
- Controle de presets/efeitos via USB/MIDI: **não implementado e não comprovado**.
