# AMPLIFi 75 — captura SPP de diagnóstico (2026-11-25)

## Proveniência

- Arquivo recebido: `AmpAll_SPP_AMPLIFI75_2026-11-25.txt.txt`
- Equipamento selecionado no aplicativo Windows: AMPLIFi 75
- Firmware informado pelo perfil local: 2.60
- Porta serial: COM3, 115200, 8N1, sem controle de fluxo
- Sessão: 2026-11-25 15:15:47.612 até 15:18:52.046
- Duração aproximada: 184,4 s
- O próprio aplicativo declara que esta etapa envia somente `IAP x OK`, `IAP x START` e quadros de controle vazios; nenhum comando ToneMatch/preset.

## Contagens verificadas no arquivo integral

| Métrica | Contagem |
|---|---:|
| Linhas | 3.074 |
| Registros `[TX SPP]` | 887 |
| Registros `[FRAME]` válidos reconhecidos pelo parser Windows | 919 |
| Quadros recebidos com payload de 0 bytes | 735 |
| Quadros recebidos com payload de 32 bytes | 184 |
| CRCs de cabeçalho inválidos reportados | 0 |
| CRCs de payload inválidos reportados | 0 |
| Comprimentos inválidos reportados | 0 |
| Quadros descartados reportados | 0 |

As contagens acima descrevem o que o parser desta versão registrou; não constituem prova de que a camada de aplicação/stream foi estabelecida.

Reprocessamento independente dos bytes RX brutos (concatenando leituras fragmentadas e validando o CRC do cabeçalho) reproduziu 919 quadros RSMC válidos, sem candidatos com CRC de cabeçalho inválido. A distribuição dos cabeçalhos RX foi: 735 quadros com `seq=67`, 184 quadros com `seq=64`; todos com `ack=105`. Os 184 payloads de 32 bytes eram idênticos e continham os dois heartbeats BSP descritos abaixo.

## Bytes observados

### Inicialização IAP

O host enviou, em ASCII:

- `IAP x OK` — `49 41 50 20 78 20 4F 4B`
- `IAP x START` — `49 41 50 20 78 20 53 54 41 52 54`

Depois da inicialização, o host transmitiu quadros RobustSerial vazios repetidamente.

### Quadro de 32 bytes recebido

Payload idêntico observado repetidamente:

```
00 50 B1 3A C6 08 00 00 18 ED 03 02 20 00 A2 00
10 AC 06 00 00 08 00 00 18 EF 03 03 20 00 4E 00
10 9C 0B 00 00
```

No frame RSMC completo, os campos de cabeçalho observados incluem:
- `seq = 0x40` (64)
- `ack = 0x69` (105)
- `nak = 0x71` (113)
- `payload length = 0x0020` (32)

A análise byte a byte com as definições de `Bsp.unpackBspHeader()` e `Segment.parse()` em `AmplifiProtocol.kt` / `StreamLayer.kt` decodifica o payload de 32 bytes como **dois segmentos BSP tipo 1 de 16 bytes**, sem dados de stream:

| Campo | Segmento 1 | Segmento 2 |
|---|---:|---:|
| Tipo BSP | 1 | 1 |
| Flags BSP | 0x02 | 0x02 |
| dst (comprimento) | 8 | 8 |
| aux | 0x2002 | 0x2003 |
| src | 0x03ED | 0x03EF |
| Flags do envelope | 0x10 | 0x10 |
| ctr | 0xA2 (162) | 0x4E (78) |
| window | 1708 (0x06AC) | 2972 (0x0B9C) |
| Dados | 0 bytes | 0 bytes |

O código Android associa `aux=0x2002` a `SRC_EDITOR` e `aux=0x2003` a `SRC_LIBRARIAN`; o mapeamento AUX/serviço também é confirmado pelos identificadores `0x03ED` e `0x03EF`. Em `ServiceStream`, `type=1` é segmento de dados/ACK e `FLAG_HEARTBEAT=0x10` é a flag de heartbeat. Assim, os dois segmentos são heartbeats/ACKs de stream vazios, um por serviço. Não são CONNECT type=2 nem contêm records de aplicação.

Isso mostra que a primeira captura recebeu atividade de controle dos dois streams, mas não demonstra que uma sessão nova tenha executado com sucesso o handshake CONNECT: para isso seria necessário observar segmentos BSP tipo 2 e as respostas correspondentes.

### Quadro vazio recorrente

O amplificador também enviou quadros RSMC de payload vazio com cabeçalho observado:

```
55 55 00 43 69 71 00 00 00 00 82 62
```

Isto corresponde aos bytes de cabeçalho:
- `seq = 0x43` (67)
- `ack = 0x69` (105)
- `nak = 0x71` (113)
- `payload length = 0`

O host, por sua vez, enviou repetidamente:

```
55 55 00 00 00 08 00 00 00 00 03 6B
```

Isto corresponde a `seq=0`, `ack=0`, `nak=8`, payload vazio.

## Achado crítico: transporte ainda não validado ponta a ponta

A sessão de diagnóstico Windows usa `SppSessionStateMachine` com estado inicial de sequência/ACK igual a zero e janela 8. A captura real mostra o amplificador anunciando `ack=105`, `nak=113`, e quadros de dados com `seq=64`, enquanto o host continua anunciando `ack=0`, `nak=8`.

Portanto:
- A porta COM/RFCOMM abriu.
- O host e o amplificador trocaram bytes.
- O parser reconheceu quadros com CRC de cabeçalho válido.
- **Não está demonstrado que o host esteja participando corretamente da janela RSMC ou confirmando os dados recebidos.**
- A etiqueta visual “SPP ativo” significa apenas que a rotina de transmissão periódica foi iniciada; não deve ser apresentada como sessão de aplicação Editor/Librarian conectada.

A divergência de sequência/ACK precisa ser resolvida antes de enviar CONNECT BSP, abrir serviços, ou transmitir qualquer comando de aplicação. Não tentar corrigir por adivinhação inicializando ACK/seq com constantes extraídas desta única captura: é necessário reconstruir a máquina RSMC a partir do código Android e validar suas regras com vetores e capturas.

## Segurança e próximos passos

1. Manter o modo de diagnóstico sem comandos Editor/Librarian e sem operações de preset.
2. Comparar a implementação Windows de RSMC com `android/.../AmplifiProtocol.kt` e testes existentes.
3. Reproduzir os cabeçalhos observados em testes unitários, incluindo fragmentação de RX, quadros vazios e wrap de sequência.
4. Corrigir o estado inicial e o processamento de ACK/NAK/janela somente quando sustentados pelo código Android e por vetores.
5. Adicionar um estado de UI distinto para “porta SPP aberta”, “RSMC sincronizado” e “serviços BSP conectados”.
6. Só depois de testes automatizados, preparar uma nova sessão estritamente passiva. A leitura de presets continua bloqueada até validar a camada de stream e o handshake.

## Observação sobre erro de abertura

O log registra uma exceção `IOException: Não é possível alcançar o local da rede` às 15:12:58.356, antes da abertura bem-sucedida de COM3 às 15:13:11.716. Deve ser investigada separadamente; não atribuir a ela a divergência RSMC posterior.


## Regra de sincronização RSMC confirmada no Android

A leitura direta de `AmplifiBluetoothManager.kt` resolve a interpretação dos contadores:

- Durante a sincronização, `onRsmcFrame()` atualiza `rxSeq = frame.seq` e `peerAck = frame.ack`.
- O heartbeat de resposta enviado dentro de `onRsmcFrame()` ainda usa o `txSeq` atual.
- Quando `syncToPeer()` termina, executa explicitamente `txSeq = peerAck`.
- Depois da sincronização, heartbeats repetem `txSeq`; somente quadros com payload incrementam o contador TX.
- O cabeçalho do heartbeat usa ACK=`rxSeq` e NAK=`rxSeq+8`.

Portanto, após a sincronização, o Windows deve adotar o ACK remoto como seu TX sequence, e não mantê-lo permanentemente em zero. Para a primeira captura (peer `seq=67`, `ack=105`), o primeiro heartbeat **após a conclusão da sincronização** esperado é TX seq=105, ACK=67, NAK=75. O heartbeat de resposta intermediário, ainda durante a sincronização, pode continuar com o TX sequence anterior.

A implementação Windows deve distinguir a fase de sincronização da fase conectada. A segunda captura, na qual o peer anunciou `seq=0`, `ack=0`, é compatível com TX=0 tanto antes quanto depois da sincronização e, isoladamente, não diferencia essas duas fases.


## Implementação Windows — sincronização corrigida e compilada

Comparação direta com `AmplifiBluetoothManager.syncToPeer()` e `onRsmcFrame()` do Android confirmou a regra de sincronização:

- Antes da sincronização, o Android acompanha `rxSeq = frame.seq` e atualiza `peerAck = frame.ack`.
- Ao concluir a sincronização, define `txSeq = peerAck`.
- O heartbeat seguinte anuncia `seq=txSeq`, `ack=rxSeq` e `nak=rxSeq+8`.
- Heartbeats vazios não avançam o contador TX.

A implementação Windows em `windows/overlays/AMPLIFiRemoteTest/Core/SppSessionStateMachine.cs` foi alinhada a essa regra: na primeira resposta válida, adota `_rxSequence = frame.TxSequence` e `_txSequence = frame.CumulativeAck`; mantém o TX sem incremento porque o probe não envia payloads de aplicação. A sessão só é exposta como conectada depois que os contadores do peer foram adotados.

Para os valores vistos na captura (primeiro quadro observado com `seq=67`, `ack=105`), o primeiro heartbeat sincronizado esperado passa a usar:
- TX seq = 105
- ACK = 67
- NAK / receive-window-end = 75
- payload = vazio

Esse cabeçalho é uma expectativa derivada do algoritmo Android e da captura; ainda precisa ser confirmado em uma nova captura física com o executável atualizado.

### Build Windows

- GitHub Actions run: [Build Windows #9](https://github.com/axisogai/AmpAll/actions/runs/45689109665)
- Resultado: `success`
- Commit compilado: `c33f11300e4786c0a0984effa1e434afe1410673`
- Artefato: `ampall-windows-net48-release`
- SHA-256 do ZIP: `8944cbb7b7233d9c3066960011289cf3c74e243721e1ef02687712ac1453e060`

O build confirma compilação .NET Framework 4.8 e aplicação do overlay pelo workflow. Não confirma ainda o comportamento no amplificador físico; permanece necessário validar o próximo cabeçalho TX em uma sessão passiva. Nenhuma operação de leitura ou gravação de preset foi adicionada.


## Segunda captura física — sessão de 16:51:37 a 16:52:04

O usuário forneceu um segundo log de COM3, AMPLIFi 75 / firmware de perfil 2.60. Diferentemente da captura anterior (15:15–15:18), nesta sessão todos os quadros RSMC visíveis têm payload vazio e os contadores permanecem em zero.

### Sequência observada

1. COM3 abriu em 115200, 8N1, sem controle de fluxo.
2. O host enviou `IAP x OK` e `IAP x START`.
3. O amplificador respondeu com `55 55 00 00 00 08 00 00 00 00 03 6B`.
4. O host iniciou a transmissão periódica de quadros de controle vazios.
5. As respostas continuaram chegando durante o trecho fornecido, incluindo leituras fragmentadas em blocos de 2 a 11 bytes, que foram remontadas e reconhecidas como quadros completos.

### Cabeçalho constante observado

RX e TX repetiram:

```
55 55 00 00 00 08 00 00 00 00 03 6B
```

Campos:
- `seq=0`
- `ack=0`
- `nak / receive-window-end=8`
- `payload length=0`
- CRC do cabeçalho aceito pelo parser

Não há, no trecho fornecido, quadros com payload de aplicação, avanço de sequência ou negociação BSP. Portanto, esta sessão confirma a troca estável de heartbeats vazios, mas **não valida a recepção/dispatch de payloads nem o handshake dos serviços Editor/Librarian**.

### Confronto com o código Android

A leitura direta de `AmplifiBluetoothManager.kt` mostra:
- `syncToPeer()` termina com `txSeq = peerAck`;
- antes da sincronização, `onRsmcFrame()` acompanha `rxSeq = frame.seq` e atualiza `peerAck = frame.ack`;
- heartbeats vazios não incrementam `txSeq`;
- heartbeat envia `seq=txSeq`, `ack=rxSeq`, `nak=rxSeq+8`.

Na segunda captura, como o amplificador anuncia `seq=0` e `ack=0`, o cabeçalho de controle do host `seq=0, ack=0, nak=8` é consistente com essa regra. Isso não contradiz a primeira captura, que tinha estado remoto diferente (`seq=67, ack=105`) e exigia adotar os contadores daquela sessão.

### Resultado e limite

- Abertura COM3: observada.
- IAP OK/START: enviados.
- RX/TX de quadros RobustSerial vazios: observados repetidamente.
- Fragmentação de leitura serial: remontagem observada sem erro de CRC/comprimento no trecho fornecido.
- Payload de 32 bytes / anúncio de serviços: não observado nesta segunda captura.
- BSP, Editor, Librarian e comandos de preset: não testados e continuam bloqueados.

**Decisão:** não alterar os contadores RSMC com base nesta captura; os valores zero já correspondem ao estado anunciado pelo amplificador. Próxima etapa de engenharia deve ser análise offline dos quadros de payload de 32 bytes da primeira captura e dos métodos Android de negociação/abertura dos serviços, antes de qualquer novo teste ativo.
