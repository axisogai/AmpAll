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

O conteúdo contém os identificadores `0x03ED` e `0x03EF`, que o código Android associa respectivamente aos serviços AUX Editor e AUX Librarian. Os demais campos/valores deste payload ainda não foram semanticamente decodificados. Não assumir que sejam endereços, tamanhos ou capacidades sem confirmação adicional.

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


## Correção da interpretação dos contadores

A revisão direta do Android `onRsmcFrame()` esclareceu que o ACK recebido do amplificador é armazenado como `peerAck`, mas **não** é copiado para o contador TX local. O Android mantém `txSeq=0` enquanto não envia payloads; os heartbeats repetem esse TX seq, atualizando ACK/NAK a partir de `rxSeq`.

Assim, a implementação Windows passiva deve:
- iniciar `txSeq=0` e mantê-lo em zero enquanto não transmitir payload de aplicação;
- sincronizar `rxSeq` com o `seq` do primeiro quadro válido recebido;
- enviar ACK=`rxSeq` e NAK=`rxSeq+8`;
- não interpretar o ACK remoto como o próprio TX sequence.

Esta correção foi aplicada ao overlay Windows em 2026-11-25. A compilação do overlay anterior foi bem-sucedida, mas não deve ser usada para teste de hardware porque a interpretação do TX sequence ainda estava incorreta. A nova compilação é a candidata para o próximo teste passivo.
