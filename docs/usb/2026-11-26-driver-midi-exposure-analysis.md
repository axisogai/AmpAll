# AmpAll — análise complementar da exposição MIDI no driver AMPLIFi

Data: 2026-11-26

## Objetivo

Explicar a diferença entre o código MIDI encontrado estaticamente em `l6Amplifi.sys` e o resultado físico do inventário WinMM no computador do usuário (zero entradas MIDI e nenhuma saída Line 6).

## 1. O que o INF realmente registra

No pacote fornecido pelo usuário, a seção `[l6Amplifi.NTamd64.Interfaces]` contém quatro registros `AddInterface`, todos relacionados às categorias Kernel Streaming de áudio:

- `KSCATEGORY_AUDIO` com interface `GLOBAL`;
- `KSCATEGORY_CAPTURE` com interface `GLOBAL`;
- `KSCATEGORY_AUDIO` com interface `AudioRender`;
- `KSCATEGORY_RENDER` com interface `AudioRender`.

Não há registro `AddInterface` para uma categoria MIDI.

A seção `[Avstream.AddReg]` inclui `AssociatedFilters=wdmaud,swmidi,redbook`, a subclasse `midi` e o registro de `wdmaud.drv` para `Drivers\midi`. Isso é configuração de associação com a infraestrutura multimídia WDM/WDMAudio. Não equivale, por si só, à criação de uma interface MIDI ou de um pin MIDI no dispositivo.

## 2. O filtro AVStream publica factories identificadas como áudio

No binário `l6Amplifi_AvsFilter.sys`, as strings de diagnóstico identificam duas chamadas de criação de filter factory:

- `KsCreateFilterFactory(Audio Capture)`;
- `KsCreateFilterFactory(Audio Render)`.

A inspeção de strings desse binário não encontrou factory MIDI. Isso é coerente com as interfaces Kernel Streaming de captura e renderização declaradas no INF.

Limite: strings de diagnóstico não são uma listagem formal de todos os objetos possíveis do driver. Ainda assim, em conjunto com o INF e o inventário WinMM, não há evidência de uma topologia MIDI publicada para o AMPLIFi 75 nessa instalação.

## 3. O driver principal contém um subsistema MIDI interno real

Em `l6Amplifi.sys`, a rotina em torno de `0x14000F340` compara códigos internos MIDI e encaminha os pedidos para handlers específicos:

| Código | Operação interna |
|---:|---|
| `0x80002400` | MIDI_ACTIVATE |
| `0x80002404` | MIDI_DEACTIVATE |
| `0x80002430` | MIDI_RENDER_STREAMPOINTER |
| `0x80002436` | MIDI_RETRIEVE |

Os handlers de render/retrieve recuperam cabeçalhos de entrada de 8 bytes e encaminham os pedidos a filas/streams internos. O callback de recepção em torno de `0x140011120` interpreta o nibble CIN dos dados recebidos e chama a tabela de decodificação de USB-MIDI Event Packets, que inclui SysEx, Note, Control Change, Program Change e Pitch Bend.

Portanto, não devemos apagar ou negar a evidência anterior: o binário tem efetivamente código de processamento MIDI. A descoberta nova é que isso não aparece como porta MIDI WinMM utilizável no teste real do usuário.

## 4. Resultado físico prevalece para a capacidade disponível ao AmpAll

Inventário executado em 2026-11-26:

- `midiInGetNumDevs()`: 0;
- `midiOutGetNumDevs()`: 1;
- único dispositivo de saída: `Microsoft GS Wavetable Synth`.

O sintetizador Microsoft é software do Windows e não é uma porta Line 6. Assim, no ambiente testado, não há dispositivo MIDI WinMM do AMPLIFi para o AmpAll abrir.

A hipótese mais conservadora é que as rotinas MIDI do driver principal sejam infraestrutura interna, compartilhada ou condicionada a outro caminho de ativação, enquanto o INF/filtro publicado para este produto expõe somente áudio. Não há dados suficientes para determinar por que a implementação interna não resulta em porta WinMM.

## 5. Relação com as interfaces USB Bulk

O AMPLIFi 75 tem dois pares de endpoints Bulk vendor-specific nos descritores: interface 0 (IN `0x81`, OUT `0x01`) e interface 1 (IN `0x82`, OUT `0x02`). O driver enumera interfaces/pipes e configura reader contínuo em pipe Bulk IN. O callback de recepção contém o parser USB-MIDI mencionado acima.

Isso demonstra que o driver tem infraestrutura para receber dados em Bulk e interpretar pacotes no formato USB-MIDI Event Packet. Ainda não identifica, de modo conclusivo, qual interface/endpoint específico alimenta esse callback, nem prova que o firmware stock aceite mensagens MIDI de controle de presets ou que o software oficial use esse caminho para editar tons.

O teste WinMM negativo não testa diretamente transferências Bulk nem a API privada do driver; apenas confirma que não há porta MIDI WinMM publicada para uso normal por aplicativos.

## 6. Decisão de engenharia

- Não criar um backend MIDI WinMM para o AMPLIFi 75 com base no código interno do driver.
- Não abrir pipes Bulk diretamente nem enviar USB-MIDI, SysEx ou mensagens SPP encapsuladas por USB.
- Não tratar o sintetizador Microsoft GS como dispositivo do amplificador.
- Manter USB EP0 apenas para consultas explicitamente identificadas e comprovadamente somente leitura, como a consulta ToneMatch já executada.
- Manter Bluetooth SPP como transporte primário de controle no AmpAll.
- Se houver necessidade futura de aprofundar USB, o próximo passo seguro é identificar estaticamente a relação entre interface/pipe, reader e writer e, idealmente, obter captura passiva de uma sessão oficial de aplicação (não de atualização de firmware).

## Conclusão

O driver Line 6 contém código MIDI e decodificação USB-MIDI, mas o INF/filtro AVStream analisado não demonstra publicação de interface MIDI, e o teste físico WinMM encontrou zero portas MIDI do AMPLIFi 75. Para o AmpAll, MIDI não é uma via de controle disponível comprovada. O fato de o driver possuir parser MIDI não autoriza enviar dados ao amplificador nem implica controle de presets.
