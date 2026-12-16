# AmpAll IR Studio — arquitetura e plano de implementação

Status: DSP offline com FIR de referência, FFT particionada mono/estéreo e resampling windowed-sinc implementados; host WASAPI compartilhado e troca de IR ao vivo com aquecimento e crossfade de latência alinhada implementados; leitor, resolvedor fail-closed e armazenamento local atômico da associação preset/IR implementados. Validações offline cobertas por CI. A detecção offline de endpoints indisponíveis e a recuperação manual da rota foram implementadas; dispositivos reais e rota física ainda não foram validados. Interface de edição e integração com a seleção de presets do aplicativo principal ainda estão pendentes.
Escopo: Windows, processamento local em tempo real, sem depender de nuvem.

## 1. Objetivo

Adicionar ao ecossistema AmpAll um módulo Windows independente para carregar respostas ao impulso (IRs) de gabinetes/alto-falantes/microfones e processar áudio em tempo real. O módulo poderá associar uma IR e seus parâmetros a um preset local do AmpAll.

O motor IR não roda dentro do AMPLIFi 75 e não altera firmware, presets armazenados, parâmetros ou memória do amplificador.

## 2. Separação de responsabilidades

- **AmpAll Windows (.NET Framework 4.8):** continua responsável pela gestão local de presets, edição binária e comunicação de controle já existente.
- **AmpAll IR Studio (processo Windows independente):** responsável por dispositivos de áudio, captura/reprodução, DSP e biblioteca de IR.
- **Contrato de integração:** metadados JSON versionados para associar preset local, arquivo IR e parâmetros de processamento. Não compartilhar handles de áudio nem acoplar o DSP ao legado WinForms.
- **Android:** pode futuramente ler/exibir os metadados de associação, mas não executa o motor de áudio Windows.

## 3. Roteamento de áudio — hipótese a validar

Rota pretendida para o primeiro protótipo:
AMPLIFi USB Capture → input buffer → IR/DSP → output buffer → AMPLIFi USB Playback.

Os descritores USB conhecidos indicam áudio estéreo PCM 24-bit IN/OUT; a documentação do fabricante descreve USB como interface estéreo de gravação/reprodução. Isso não prova que a captura disponibilize um sinal de guitarra seco, pré-cabinet ou adequado para receber uma IR.

**Não assumir que a rota acima produzirá o resultado tonal correto.** Se a captura já contiver amp/cabinet/efeitos, aplicar uma IR poderá duplicar a simulação de gabinete. O primeiro teste físico deverá apenas identificar dispositivos, formatos e fluxo, com monitoramento em volume baixo e sem enviar comandos de controle. O teste de áudio só ocorrerá após autorização expressa do usuário.

Alternativa caso o USB da AMPLIFi não forneça o ponto de sinal necessário: interface de áudio externa com entrada de instrumento, usando a AMPLIFi apenas como destino de monitoração quando tecnicamente adequado.

## 4. Arquitetura proposta

### Camadas

1. **Audio I/O:** `AmpAll.Ir.Audio.Windows` usa NAudio 3.3.0 para enumerar endpoints ativos e abrir WASAPI compartilhado. IDs de captura e renderização são obrigatórios; o código não escolhe endpoints padrão automaticamente. ASIO poderá ser avaliado se o driver Line 6 e a latência justificarem.
2. **Realtime pipeline:** captura e renderização são desacopladas por `StereoFloatFrameRingBuffer` SPSC, lock-free e pré-alocado. A captura publica o índice de escrita por lotes de até 512 frames; o overflow descarta os frames excedentes do lote e o underflow gera silêncio. A capacidade padrão é 4.096 frames (aprox. 85 ms a 48 kHz), limitando o backlog máximo do ring buffer. `StereoFloatWaveProvider` começa em mute, drena a captura mesmo em mute e aplica DSP no callback de renderização.
3. **DSP chain:** ganho de entrada → filtros opcionais → convolução IR → ganho de saída/limiter de segurança. A ordem final poderá ser configurável, mas deve ser documentada por preset.
4. **IR loader:** leitura WAV fora do callback, validação de PCM/IEEE float, mono/estéreo, taxa de amostragem, número de frames e tamanho máximo; resampling offline ao carregar, se necessário.
5. **Preset metadata:** JSON local versionado; caminhos relativos dentro da biblioteca; hash SHA-256 da IR para detectar substituições; preservar arquivos de preset originais.
6. **UI:** seleção de dispositivo, medidor de entrada/saída, mute/bypass, nível, filtros low/high cut, seleção IR, latência/buffer e status de clipping.

### Bibliotecas e runtime

- Aplicação separada em .NET 10 para compatibilidade com o SDK Windows já disponível no ambiente de desenvolvimento.
- NAudio 3.3.0 está fixado no projeto Windows; o pacote usa licença MIT e a versão estável tem alvo net9.0, compatível com consumo em net10.0. A API moderna usa `WasapiRecorderBuilder`/`WasapiPlayerBuilder` e `IWaveProvider.Read(Span<byte>)`. Referências: [NuGet NAudio 3.3.0](https://www.nuget.org/packages/NAudio/3.3.0), [repositório e licença](https://github.com/naudio/NAudio).
- DSP de convolução isolado em biblioteca própria com interface independente do backend de áudio.
- Não introduzir dependência de DAW ou plugin VST como requisito para o modo standalone.

## 5. Convolução e desempenho

- Implementado: `FirConvolver` como referência FIR direta e `PartitionedFftConvolver` mono com FFT particionada uniforme e overlap-save.
- O convolver FFT aceita blocos de 32 a 2.048 amostras (potências de dois), IRs até 1.048.576 taps e declara latência fixa igual ao tamanho do bloco. O padrão inicial é 256 amostras (aprox. 5,8 ms a 44,1 kHz), sem incluir buffers do driver/dispositivo.
- Implementado: `StereoConvolutionSwitcher` prepara a nova convolução fora do callback, aquece o novo motor por um bloco de entrada, mantém latência fixa também no caminho dry e faz crossfade linear de quatro blocos por padrão. Isso alinha temporalmente os caminhos antigo/novo e evita trocar estados ou liberar buffers durante o callback.
- O bypass também passa pelo atraso fixo do bloco para manter a mesma latência da convolução; com bloco de 256 amostras, o custo DSP é aproximadamente 5,8 ms a 44,1 kHz ou 5,3 ms a 48 kHz. A UI também apresenta uma estimativa dinâmica do caminho de software: padding atual informado pelo WASAPI na captura + ocupação do ring buffer + latência DSP + padding atual de reprodução. Essa soma não inclui atrasos ocultos do driver, conversores ADC/DAC, USB ou propagação acústica e não deve ser chamada de latência ponta a ponta.
- Carregar/remover uma IR durante a execução solicita a transição sem parar o host. A interface preserva a IR anterior se a seleção de um novo WAV falhar. A confirmação auditiva de ausência de clique ainda depende de teste físico autorizado.

- `Process` usa buffers pré-alocados e não cria objetos/arrays por chamada; parsing WAV, validação SHA-256 e preparação das partições FFT ocorrem fora do processamento de áudio.
- `StereoPartitionedFftConvolver` mantém dois motores independentes, duplica IR mono para L/R ou separa canais de IR estéreo. Continua sendo dual-mono, não uma matriz 2x2 de crossfeed.
- `WaveResampler` converte IRs mono/estéreo entre 8 e 384 kHz por sinc com janela Hann (raio padrão de 24 amostras), somente no carregamento offline; limita a saída a 1.048.576 frames por canal, alinhado ao limite do convolver FFT, e valida amostras finitas.
- O índice JSON da biblioteca local é limitado a 8 MiB e 10.000 entradas; o leitor rejeita esses excessos antes de alocar estruturas proporcionais ao conteúdo. O esquema também declara o limite de 10.000 entradas e 1.048.576 frames por canal por IR.
- Troca de IR deve preparar o novo estado em thread de trabalho e efetuar a troca em fronteira segura de bloco; nunca liberar buffers ainda usados pelo callback.
- CI executa 59 testes DSP e 13 testes de áudio offline determinísticos, incluindo testes do leitor/resolvedor de associação preset/IR (versão, tamanho, propriedades desconhecidas, identidade do preset, biblioteca, IR, SHA-256 e validação exata do registro), teste concorrente produtor/consumidor SPSC com verificação da ordem dos frames e teste dos contadores de flags WASAPI (`DataDiscontinuity`/`TimestampError`), além da comparação da FFT particionada mono/estéreo com a FIR direta em IRs multi-partição e comprimentos de partição de fronteira, blocos irregulares, reset, ausência de alocações gerenciadas no `Process`, validação de índice, SHA-256, WAV e limites de recursos.
- Benchmark informativo no runner Windows do GitHub Actions (4.096 amostras, bloco 256): em uma execução recente, IR de 4.096 taps — FIR 63,175 ms / FFT 1,729 ms (36,53x). Os resultados para IRs menores variam bastante entre execuções (ruído de máquina compartilhada/JIT); não são um benchmark de produção nem certificam operação em tempo real.
- Os contadores `DataDiscontinuity` e `TimestampError` refletem flags explícitas por pacote fornecidas pelo WASAPI no callback de captura; não quantificam frames ausentes. O contador offline de starvation do ring buffer também não substitui métricas completas de xrun do backend. Medir comportamento do driver, latência real e estabilidade apenas no host e no PC/driver finais; não prometer latência baixa antes dessas medições.


### Limites de loopback e detecção de realimentação

O host atual enumera entradas com `DataFlow.Capture` e saídas com `DataFlow.Render`; ele não abre captura WASAPI em modo loopback. Portanto, não deve classificar automaticamente uma entrada e uma saída da mesma interface física como realimentação: interfaces full-duplex normalmente usam o mesmo dispositivo para captura e reprodução. Também não é possível inferir, apenas pelos IDs/nome dos endpoints, se existe monitoração direta, roteamento interno do driver ou realimentação acústica externa.

Até existir uma detecção confiável e validada, a proteção é operacional: iniciar em mute, exigir seleção explícita de entrada/saída, manter ganho inicial reduzido e permitir mute/parada imediatos. Qualquer alerta automático de loopback/feedback permanece pendente; não bloquear nem rotular rotas com base somente na coincidência do dispositivo.

### Host WASAPI inicial

O projeto `src/AmpAll.Ir.Studio.Windows` fornece a primeira interface WPF independente. Ela lista endpoints ativos sem selecionar nenhum, aceita IR WAV local, permite escolher 44,1/48 kHz, iniciar/parar e controlar mute/ganho; ao iniciar, força mute e só abre os IDs selecionados. O projeto `src/AmpAll.Ir.Audio.Windows` compila com NAudio 3.3.0. `AudioEndpointCatalog` lista endpoints ativos de captura e renderização; `WasapiAudioHost` exige os dois IDs explicitamente e só abre os dispositivos quando `Start()` é chamado. A interface monitora a presença dos IDs selecionados a cada dois segundos; se um endpoint desaparecer ou ficar inativo, silencia e encerra a rota, atualiza a lista sem selecionar dispositivos automaticamente e exige nova seleção/início manual. Também observa `RecordingStopped`/`PlaybackStopped` do NAudio 3.3.0: qualquer encerramento recebido enquanto o host ainda está ativo é tratado como inesperado, com ou sem exceção anexada pelo backend; a rota é silenciada e encerrada pela UI, com nova inicialização somente após ação manual. Paradas solicitadas pelo usuário não geram falso alarme porque os handlers são removidos antes da liberação dos streams. A liberação dos objetos WASAPI tenta encerrar todos os recursos mesmo se uma etapa de parada falhar e expõe aviso de limpeza. O host negocia PCM IEEE float estéreo em modo compartilhado, mantém mute inicial, ganho de saída linear inicial de 0,5 (-6 dB), teto digital de ±0,98 e uma estimativa dinâmica de latência de software baseada no padding atual de captura/reprodução e na ocupação do ring buffer, separada da latência algorítmica DSP. Essa estimativa exclui latências ocultas do driver e do hardware. Também mantém contadores de frames descartados na captura, frames de reprodução preenchidos com silêncio por falta de dados no ring buffer e pacotes inválidos. Também contabiliza, separadamente, pacotes de captura marcados pelo WASAPI com `DataDiscontinuity` e `TimestampError` (enum `AudioClientBufferFlags` do NAudio 3.3.0). Esses dois novos indicadores contam pacotes sinalizados, não frames perdidos nem latência medida; o contador de underrun mede starvation do ring buffer em frames. Nenhum desses contadores, isoladamente, deve ser apresentado como uma medição completa de xrun do driver ou de latência ponta a ponta. A IR é resampleada e o estado FFT é preparado antes do início do streaming.

O CI compila o host e a interface WPF e executa treze testes de áudio offline sem abrir dispositivos: ordem estéreo do ring buffer, overflow/underflow, wraparound e overflow em lote, teste concorrente produtor/consumidor SPSC com preservação da ordem, reset, rejeição de capacidades e frames incompletos, inicialização em mute e drenagem da entrada, liberação explícita do mute, ganho e limitação de picos, contagem de flags WASAPI de descontinuidade/erro de timestamp, validação do tamanho do bloco FFT mesmo em bypass, construção do host sem abrir dispositivos e descarte idempotente do host. Nenhum teste de CI acessa a AMPLIFi nem inicia streaming físico.

## 6. Formatos e limites iniciais

- Entrada: WAV PCM 16/24/32-bit ou IEEE float 32-bit.
- IR mono ou estéreo; mono poderá ser aplicado aos dois canais, com regra explícita de roteamento.
- Taxas de arquivo diferentes da taxa de áudio são convertidas durante o carregamento pelo `WaveResampler`; a qualidade e o custo devem ser medidos com as bibliotecas reais de IR.
- Limite de duração e tamanho do arquivo configurável e validado antes de alocar memória.
- Rejeitar arquivos truncados, formatos inconsistentes e conteúdo não finito.
- Biblioteca local organizada por fabricante/modelo de gabinete/microfone, com tags livres; não redistribuir IRs protegidas sem licença.

## 7. Contrato de metadados local (associação preset/IR)

O esquema `schemas/preset-ir-association-v1.schema.json` define a associação local versão 1. A identidade de arquivo é calculada por `LocalPresetIdentity.FromBytes`: `sha256-` + SHA-256 hexadecimal minúsculo dos bytes exatos. Cópias byte a byte iguais compartilham a identidade; qualquer alteração no arquivo gera uma identidade nova. Isso evita associação silenciosa entre versões diferentes do preset, mas não substitui a validação estrutural/proveniência do parser. Um ID persistente através de edições exigiria manifesto local explícito, não inferência por nome de arquivo ou slot. A especificação operacional está em [PRESET-IR-CONTRACT.md](PRESET-IR-CONTRACT.md). A associação referencia `presetId`, `irLibraryId`, `irId` e `irSha256`; não armazena caminhos de arquivos nem parâmetros DSP ainda não implementados.


### 7.1 Índice da biblioteca local

O arquivo `schemas/ir-library-v1.schema.json` define o índice de biblioteca versão 1. O leitor correspondente (`IrLibraryIndexReader`) valida versão, IDs exclusivos, nomes, metadados de áudio e campos opcionais.

Antes de disponibilizar uma IR para processamento, a validação:
- aceita apenas caminhos WAV relativos e normalizados dentro da raiz da biblioteca;
- rejeita caminhos absolutos, segmentos `.`/`..`, separadores invertidos e links simbólicos/reparse points na raiz e nos segmentos;
- limita o tamanho do arquivo antes de carregá-lo em memória;
- calcula SHA-256 e compara com o índice;
- abre o WAV com o leitor estrito e confere taxa, canais e frames;
- retorna estados explícitos (`Valid`, `MissingFile`, `UnsafePath`, `HashMismatch`, `InvalidAudio`, `MetadataMismatch`).

Qualquer estado diferente de `Valid` significa que a entrada deve permanecer em bypass. A validação é somente leitura: não altera nem regrava os arquivos da biblioteca. O índice e o esquema são metadados da biblioteca; não substituem o contrato separado de associação de IR a um preset local.

O exemplo não representa uma IR incluída. Caminhos devem ser relativos à biblioteca do usuário; nenhuma IR será baixada automaticamente. Ausência ou hash divergente deve resultar em aviso e bypass seguro, nunca em substituição silenciosa.

### 7.2 Associação local preset/IR

`PresetIrAssociationReader` faz parsing estrito do documento de associação (limite de 64 KiB, versão 1, propriedades permitidas, IDs e SHA-256). Seu resolvedor só retorna `Ready` quando o preset selecionado, a biblioteca, a entrada e o hash correspondem e existe exatamente um resultado `Valid` da validação da biblioteca para o mesmo registro. Associação desabilitada, preset divergente, biblioteca/IR ausente, hash divergente ou validação ausente/inconsistente permanecem inativos.

O resolvedor não acessa arquivos diretamente nem substitui a validação de `IrLibraryIndexReader`; usa apenas os resultados desta. `PresetIrAssociationStore` lê o catálogo local, rejeita arquivos malformados, links simbólicos, nomes não canônicos e IDs duplicados (sem distinção de maiúsculas/minúsculas), e grava cada associação por substituição atômica de arquivo temporário no mesmo diretório. Uma entrada inválida impede a leitura do catálogo inteiro; não há recuperação silenciosa. UI inicial de edição/associação implementada no IR Studio; integração direta com a seleção de presets do aplicativo principal ainda está pendente.

## 8. Segurança e experiência de uso

- Inicialização em mute/bypass até o usuário selecionar dispositivos e habilitar áudio.
- Nunca selecionar automaticamente um endpoint desconhecido.
- Proteção operacional atualmente implementada: iniciar em mute, exigir seleção explícita de endpoints, manter ganho inicial reduzido e permitir mute/parada imediatos. Não há detecção automática confiável de loopback ou realimentação.
- Exibir picos de entrada e saída; o teto digital atual limita a saída a ±0,98.
- Detecção/aviso automático de loopback e realimentação permanece como trabalho futuro; não inferir feedback pela coincidência de IDs ou nomes de dispositivos.
- Não abrir portas Bluetooth/SPP nem chamar comandos Editor/Librarian.
- Não carregar, salvar, renomear ou modificar presets no hardware.
- Nenhum teste físico automático em CI.

## 9. Plano de trabalho

### Fase A — especificação e testes offline
- Definir contrato de metadados e validação WAV.
- Criar biblioteca DSP sem dependência de hardware.
- Implementar convolução de referência e testes com sinais sintéticos.
- Testar mono/estéreo, canais, limites, IR inválida, hash e bypass.

### Fase B — host de áudio Windows
- Criar aplicação .NET 10 independente.
- Enumerar endpoints sem iniciar streaming.
- Implementar captura/reprodução com seleção manual, mute inicial e buffers.
- Adicionar testes de integração com dispositivos virtuais/loopback, sem AMPLIFi.

### Fase C — validação física assistida
- Somente com autorização expressa do usuário.
- Confirmar formato e direção de captura/reprodução.
- Determinar se a captura é dry, pré-cabinet ou já processada.
- Medir latência, estabilidade e comportamento de monitoramento.
- Não enviar comandos de controle nem alterar presets do amplificador.

### Fase D — integração AmpAll
- Adicionar associação IR a presets locais por metadados.
- Preservar compatibilidade com presets existentes e importação/exportação.
- Documentar claramente que a associação IR é executada pelo PC e não gravada no amplificador.

## 10. Critérios para considerar o protótipo pronto

- Testes offline DSP aprovados e reproduzíveis.
- WAV inválido ou excessivo é rejeitado sem crash.
- Troca de IR não bloqueia o callback nem causa acesso a memória liberada.
- Bypass/mute funciona imediatamente.
- O estado de áudio é visível e os dispositivos são escolhidos explicitamente.
- Nenhuma operação de controle ou gravação de preset no hardware faz parte do produto IR Studio.

## 11. Questões em aberto

1. O driver Line 6 publica endpoints WASAPI/ASIO adequados para captura e renderização simultâneas no mesmo dispositivo?
2. Qual sinal está presente na captura USB: seco, processado, ou mistura?
3. A monitoração pelo próprio AMPLIFi causa retorno/duplicação de áudio?
4. Qual tamanho de buffer entrega estabilidade aceitável no PC do usuário?
5. A primeira versão deve incluir apenas IR de gabinete ou também permitir IRs de sala/reverb?

Estas questões não bloqueiam os testes DSP offline, mas bloqueiam a promessa de uma rota USB final e a validação tonal.


### Main Windows preset editor handoff

The .NET Framework 4.8 preset editor launches the separate .NET 10 WPF IR Studio through a versioned command-line contract: `--preset-file "<absolute local path>"`. It asks the user to locate the IR Studio executable, refuses the handoff if the editor has unsaved in-memory changes, and never starts audio. IR Studio parses the argument before constructing its main window, reads the file within a 16 MiB bound, and displays the SHA-256 content identity. The context is identification-only: the IR Studio launch path does not claim the preset binary has passed the editor's structural/provenance validation.

The handoff is intentionally one-way and snapshot-based. Subsequent file changes are not synchronized into an already-open IR Studio window; relaunch from the editor to recompute identity. A live IPC protocol is deferred until a real need for bidirectional state updates exists.
