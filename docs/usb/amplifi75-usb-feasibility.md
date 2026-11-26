# AmpAll — viabilidade de conexão USB com AMPLIFi 75

Data da análise: 2026-11-25

## Conclusão executiva

A conexão USB é suportada pelo hardware AMPLIFi 75, mas a documentação oficial consultada descreve explicitamente duas funções USB:

1. Interface de áudio estéreo USB de entrada/saída para gravação e reprodução.
2. Conexão recomendada para atualização do firmware pelo Line 6 Updater.

A documentação consultada **não descreve USB como transporte de controle equivalente ao Bluetooth SPP**, nem documenta comandos de Editor/Librarian, leitura de presets ou alteração de parâmetros pelo USB. Portanto, não se deve assumir que o protocolo SPP/RSMC/BSP possa ser simplesmente transportado pelo cabo USB.

## Evidências do fabricante

- O guia oficial AMPLIFi 30/75/150, seção “USB Input”, descreve o USB do AMPLIFi 75 como interface de áudio estéreo in/out e recomenda o USB para atualizações de firmware: https://line6.com/data/6/0a020a3d73c35841adf80a266/application/pdf/AMPLIFi%20Pilot
- As notas oficiais de firmware registram USB 2.0 recording para Mac OS X e Windows a partir do firmware 2.10; para Windows, é necessário o driver AMPLIFi: https://kb.line6.com/amplifi-firmware-update-release-notes
- O procedimento oficial de atualização conecta o equipamento ao computador com cabo USB A/B e usa o Line 6 Updater: https://kb.line6.com/how-to-update-amplifi-30-75-150-fx100-tt-with-windows-or-osx

Essas fontes confirmam que há funções USB utilizáveis, mas não provam que exista uma interface USB pública para controle de presets.


## Evidência adicional: enumeração e driver no Windows (2026-11-25)

O usuário conectou e ligou fisicamente o AMPLIFi 75 ao computador Windows. O Windows enumerou:

- Nome: `Line 6 AMPLIFi`
- VID/PID: `USB\\VID_0E41&PID_5061`
- Revisão USB reportada no INF: `REV_0200`
- Fabricante: `Line 6`
- Serviço PnP: `l6Amplifi`
- Classe PnP: `MEDIA`
- Status PnP: `OK`

O INF instalado foi encontrado em `C:\\Windows\\System32\\DriverStore\\FileRepository\\l6amplifi.inf_amd64_4d127707ddb92ede\\l6Amplifi.inf`. A seção Models associa o PID `5061` a “Line 6 AMPLIFi”; o mesmo INF também lista PID `5062` (AMPLIFi FX100), `5064` (AMPLIFi TT) e `5066` (AMPLIFi 30).

Para o PID 5061, o INF declara interfaces Kernel Streaming de áudio:
- `KS_CATEGORY_AUDIO` e `KS_CATEGORY_CAPTURE` para captura;
- `KS_CATEGORY_AUDIO` e `KS_CATEGORY_RENDER` para reprodução/renderização;
- interfaces denominadas `GLOBAL` e `AudioRender`.

O INF instala `l6Amplifi.sys` como driver kernel sob demanda e `l6Amplifi_AvsFilter.sys` como filtro AVStream. As categorias de driver registradas incluem `wave,midi,mixer,aux`, associadas à infraestrutura WDM/WDMAudio do Windows. **Essa declaração genérica de categoria MIDI não comprova uma interface MIDI USB independente nem um protocolo MIDI para controle de presets.**

O arquivo `l6Amplifi.sys` instalado reportou versão `1.99.0.1` (descrição `Line 6 KMDF Driver 2_5`), com assinatura digital verificada e assinante `Microsoft Windows Hardware Compatibility Publisher`. O serviço `l6Amplifi` é do tipo `KERNEL_DRIVER`, configurado como `DEMAND_START`; uma consulta CIM mostrou `Stopped`, o que isoladamente não indica falha.

A consulta PnP inicial filtrada por VID 0E41 mostrou somente o dispositivo `MEDIA Line 6 AMPLIFi`; isso não revelou toda a configuração USB. Uma inspeção posterior dos descritores USB completos, fornecida pelo usuário em 2026-11-25, identificou cinco interfaces, incluindo duas interfaces vendor-specific (interfaces 0 e 1).

### Interpretação

A evidência do INF é forte para a função de áudio USB (captura e reprodução), mas não revela uma interface de controle documentada. O serviço do driver aparecer como `Stopped` na consulta CIM não demonstra defeito nem ausência de funcionalidade, pois o serviço está configurado como `DEMAND_START`.

Não enviar comandos arbitrários, URBs, control transfers ou mensagens MIDI ao dispositivo. Para avançar na hipótese de controle USB, seria necessário examinar descritores USB de forma independente e passiva, ou analisar o driver binário e o software oficial, sem executar atualizador de firmware.

## O que isso significa para o AmpAll

### Windows

É tecnicamente viável adicionar detecção USB e uma camada de áudio usando os dispositivos/interfaces de áudio que o Windows enumerar. Isso pode permitir selecionar o AMPLIFi como entrada/saída de áudio, sujeito ao driver e às capacidades do firmware.

Para controle do amplificador (presets, parâmetros, efeitos e tuner), ainda é necessário descobrir se o dispositivo expõe uma interface USB adicional, por exemplo uma interface vendor-specific/HID/MIDI ou outro endpoint de dados. Não há evidência suficiente para implementar isso com segurança agora.

### Android

A conexão direta exigiria que o AMPLIFi se apresentasse como dispositivo USB compatível com o modo USB host/OTG do Android e que a interface de controle desejada estivesse acessível. A interface de áudio USB, se enumerada como USB Audio Class compatível, poderia ser utilizável para áudio; isso não implica acesso ao protocolo de controle do amplificador. A compatibilidade real depende dos descritores USB, do driver e do dispositivo Android.

### Reutilização do protocolo Bluetooth

A camada de aplicação Editor/Librarian hoje analisada depende de transporte SPP e de enquadramento RobustSerial/RSMC seguido por BSP/streams. Não há prova de que esses mesmos quadros sejam aceitos pela porta USB. A implementação USB deve ser uma abstração de transporte independente, e só poderá reutilizar as camadas superiores se uma captura demonstrar que os bytes/protocolo são os mesmos.

## Plano seguro de implementação

1. **Não alterar a conexão Bluetooth existente.** Ela permanece o caminho primário de controle e continuará sendo desenvolvida separadamente.
2. Criar uma abstração de transporte comum, sem presumir equivalência de protocolos: `IAmplifiTransport` com ciclo de vida, leitura, escrita, estado e capacidades.
3. Implementar primeiro a detecção/enumeração USB no Windows, em modo somente leitura de descritores e interfaces. Não enviar comandos desconhecidos ao amplificador.
4. Separar capacidades: `UsbAudio` (áudio) e `UsbControl` (controle). A presença da primeira nunca deve habilitar automaticamente a segunda.
5. Só implementar `UsbControlTransport` após identificar uma interface de controle e documentar seus endpoints, protocolo, framing e handshake.
6. Se não existir interface de controle, manter USB para áudio e firmware externo (Line 6 Updater), e Bluetooth para controle AmpAll.
7. No Android, avaliar USB Host/OTG depois de confirmar os descritores e a compatibilidade física no Windows.

## Teste físico necessário — ainda não solicitado

Quando a enumeração offline e o suporte de detecção estiverem preparados, será necessário um único teste de identificação, sem gravação nem alteração de presets:

- conectar o AMPLIFi 75 ao PC com cabo USB A/B;
- deixar o amplificador ligado;
- coletar no Windows os dispositivos USB/interfaces enumerados e os IDs de hardware;
- não executar atualização de firmware nem enviar comandos de controle.

Esse teste permitirá decidir se há somente áudio/firmware ou também uma interface de controle. Até lá, USB não deve ser anunciado como controle de presets funcional.

## Ferramenta de inventário preparada

Foi adicionado `tools/windows/Inspect-AmplifiUsb.ps1`. Ele usa somente consultas de inventário PnP do Windows para registrar nomes, classes, IDs de hardware/compatíveis, fabricante, serviço e dispositivos de áudio. Não abre endpoints USB nem envia bytes ao amplificador. Quando chegar a hora do teste, basta executar o script no Windows PowerShell 5.1; ele salvará um relatório na Área de Trabalho.

## Estado

- USB áudio: documentado pelo fabricante.
- USB atualização de firmware: documentado pelo fabricante.
- USB controle de presets/efeitos pelo AmpAll: não comprovado.
- Bluetooth SPP: caminho de controle em investigação, preservado.
- Nenhum comando USB de escrita foi enviado; nenhum preset foi alterado.

## Evidência decisiva: descritores USB completos (2026-11-25)

O usuário forneceu a saída detalhada de uma ferramenta de inspeção USB do Windows, com o AMPLIFi 75 ligado e conectado. A enumeração reportou:

- VID/PID: `0E41:5061` (Line 6 AMPLIFi).
- USB 2.0 High-Speed (480 Mbit/s), configuração 1.
- `bNumInterfaces = 5`.
- `bDeviceClass = 0xEF` (Miscellaneous), subclass 0x02, protocolo 0x01 (IAD).
- Driver associado: `l6Amplifi.sys` 1.99.0.1; serviço `l6Amplifi`; filtro AVStream `l6Amplifi_AvsFilter`.
- Dispositivo autoalimentado; consumo declarado de 100 mA.

### Interfaces 0 e 1: Vendor Specific

Ambas têm classe `0xFF`, subclass/protocolo `0x00/0x00`, dois endpoints Bulk bidirecionais e tamanho máximo de pacote de 512 bytes:

| Interface | Endpoint IN | Endpoint OUT | Tipo |
|---|---:|---:|---|
| 0 | `0x81` | `0x01` | Bulk |
| 1 | `0x82` | `0x02` | Bulk |

Os descritores apontam strings de interface 4 e 5, mas a ferramenta não conseguiu recuperar esses descritores de string. Os endpoints aparecem também na informação de conexão USB como quatro pipes Bulk abertos pelo driver/dispositivo.

**Interpretação:** isto confirma que o dispositivo expõe duas interfaces USB proprietárias além do conjunto de áudio. É uma evidência forte de que existe um canal USB genérico bidirecional da Line 6 que merece investigação como possível transporte de controle/dados. Contudo, classe `0xFF` e endpoints Bulk, por si só, não revelam o protocolo nem a finalidade. Não é possível afirmar ainda que sejam usados para presets, parâmetros, tuner ou comandos do editor; podem também atender funções internas, diagnóstico ou atualização.

### Interfaces 2, 3 e 4: USB Audio Class 2.0

A IAD associa três interfaces (2–4) à classe Audio, protocolo AF 2.0:

- Interface 2: Audio Control, categoria I/O box, clock source e terminais estéreo.
- Interface 3: Audio Streaming, PCM estéreo, 24 bits, endpoint isócrono OUT `0x03`.
- Interface 4: Audio Streaming, PCM estéreo, 24 bits, endpoint isócrono IN `0x83` com implicit feedback.
- O driver Kernel Streaming reporta suporte de áudio de 44,1 a 48 kHz, 16 a 24 bits, 2 canais.

Isso confirma a função de áudio USB em ambos os sentidos. A direção dos endpoints USB é relativa ao host: OUT envia áudio do computador ao amplificador e IN recebe áudio do amplificador no computador.

### O que ainda não sabemos

1. Se as interfaces vendor-specific 0 e 1 são de controle do amplificador ou de outra função.
2. Qual interface/endpoint corresponde a cada serviço, e se ambas precisam ser abertas.
3. Se o protocolo é semelhante ao SPP/RSMC/BSP ou totalmente diferente.
4. Qual handshake, framing, comandos, créditos/fluxo e tratamento de desconexão são exigidos.
5. Se Android USB Host/OTG consegue acessar essas interfaces sem driver proprietário.

### Próxima investigação segura

A próxima etapa será estática e somente leitura: examinar o INF e o binário do driver `l6Amplifi.sys`, além de referências no aplicativo oficial/SDK já disponíveis no material do projeto, procurando GUIDs de interface, nomes de endpoints, IOCTLs e padrões de acesso. Não abrir pipes Bulk nem enviar transferências USB desconhecidas nesta etapa. Se a análise estática não revelar o protocolo, a captura USB passiva de uma sessão legítima do aplicativo oficial poderá ser considerada; não executar Line 6 Updater nem iniciar atualização de firmware.

### Estado atualizado

- USB Audio Class 2.0 estéreo IN/OUT: **confirmado pelos descritores**.
- Duas interfaces vendor-specific Bulk bidirecionais: **confirmadas pelos descritores**.
- Uso dessas interfaces para controle de presets/efeitos: **hipótese promissora, ainda não comprovada**.
- Envio de comandos USB pelo AmpAll: **não realizado**.


## Evidência histórica do protocolo USB proprietário (pesquisa externa, 2026-11-25)

Foi localizada uma discussão técnica da comunidade Line 6, iniciada em 2015, sobre o utilitário USBUpdater para AMPLIFi FX100. O participante relata a saída do próprio utilitário:

- `Communication pipe to device vid 0xe41, pid 0x5062 opened`
- `Device vid 0xe41, pid 0x5062 supports USB control packet interface`
- `UUE IOStream opened, fwVersion = 1.00.0 (0x01000000)`

Fonte: https://line6.com/support/topic/14129-update-workarounds-long-story/

Isso é evidência direta de que pelo menos um dispositivo da família AMPLIFi (FX100, PID 5062) expõe uma interface proprietária de pacotes de controle USB usada pelo utilitário oficial para consultar a versão do firmware. Não é apenas uma inferência baseada na classe USB.

**Limites da evidência:** o relato é de FX100, não AMPLIFi 75; a operação descrita é a consulta de versão pelo utilitário de firmware, não edição de presets. Não demonstra que o protocolo de controle de presets esteja disponível por USB, nem que seja idêntico entre todos os modelos.

A coincidência é tecnicamente forte: o AMPLIFi 75 (PID 5061) também enumera interfaces vendor-specific com pares Bulk IN/OUT. Assim, a hipótese prioritária passa a ser que uma dessas interfaces é compatível com o canal de pacotes de controle usado pela família AMPLIFi. Isso ainda precisa ser confirmado por análise estática do driver/utilitário ou por captura passiva de uma consulta de versão legítima.

Outra fonte oficial da Line 6 descreve o USB como áudio estéreo e caminho de atualização; não anuncia editor USB de presets. Portanto, a documentação oficial continua sem confirmar edição de presets via USB:
https://line6.com/data/6/0a020a3d73c35841adf80a266/application/pdf/AMPLIFi%20Pilot

### Prioridade técnica revisada

1. Identificar, por análise estática dos binários oficiais já disponíveis, a API/IOCTL e o mapeamento da interface USB control-packet para endpoints.
2. Comparar PID 5061 (AMPLIFi 75) com PID 5062 (FX100) no INF e nas tabelas de dispositivos do driver.
3. Procurar se o utilitário oficial expõe apenas comandos de bootloader/versão ou também um canal de aplicação distinto.
4. Só depois construir um transporte USB experimental em modo consulta, sem operações de firmware e sem escrita de presets.


## Análise estática do pacote de driver fornecido pelo usuário (2026-11-25)

O usuário anexou `AmpAll-Line6-driver-package.zip`, contendo exatamente quatro arquivos:

| Arquivo | Tamanho |
|---|---:|
| `l6Amplifi.inf` | 5.359 bytes |
| `l6Amplifi.sys` | 306.344 bytes |
| `l6Amplifi_AvsFilter.sys` | 139.016 bytes |
| `l6Amplifi.cat` | 12.484 bytes |

A inspeção foi estática: leitura do INF, extração de strings ASCII dos binários e leitura dos cabeçalhos/imports PE. Nenhum binário foi executado, nenhum driver foi instalado e nenhum endpoint USB foi aberto.

### INF e compatibilidade de modelos

O INF incluído declara `DriverVer=01/12/2024,2.00.0.0` e associa o mesmo serviço `l6Amplifi` aos seguintes IDs:

- `USB\VID_0E41&PID_5061` — Line 6 AMPLIFi
- `USB\VID_0E41&PID_5062` — Line 6 AMPLIFi FX100
- `USB\VID_0E41&PID_5064` — Line 6 AMPLIFi TT
- `USB\VID_0E41&PID_5066` — Line 6 AMPLIFi 30

O pacote declara os serviços kernel `l6Amplifi` e `l6Amplifi_AvsFilter`. O INF configura interfaces AVStream de captura e renderização de áudio. Isso confirma que o mesmo pacote de driver atende a vários modelos AMPLIFi, incluindo o PID 5061 do AMPLIFi 75 e o PID 5062 do FX100 mencionado no relato histórico de USB control packet.

**Divergência de versão a preservar:** o INF dentro do ZIP declara versão 2.00.0.0, enquanto a inspeção anterior das propriedades do arquivo instalado havia reportado FileVersion 1.99.0.1 para `l6Amplifi.sys`. Os binários do ZIP contêm as strings internas `Line 6 KMDF Driver 2_5` e `Line 6 AVStream Driver 2_5`; seus timestamps PE são 19/01/2024. Não devemos assumir que a versão do INF, a versão de recurso do arquivo instalado e a identificação interna 2_5 sejam o mesmo campo. É necessário conferir se o ZIP corresponde exatamente aos arquivos ativos no DriverStore antes de resolver a divergência.

### Strings decisivas encontradas em l6Amplifi.sys

A extração de strings ASCII encontrou, entre outras, as seguintes identificações:

- `IM_USB_CONTROL_PACKET`
- `IM_BRANDI_RAWUSB`
- `IM_BRANDI_MMREAD`
- `IM_BRANDI_MMWRITE`
- `L6_IOCTL_MESSAGE`
- `L6_IOCTL_DEV_CAPS`
- `L6_IOCTL_CALLBACK`
- `L6_IOCTL_GET_APP_CONTEXT`
- `L6_USBLIB_IOCTL_GET_DEVICE_DESCRIPTOR`
- `L6_USBLIB_IOCTL_GET_DEVICE_STATUS`

Também aparecem IOCTLs internos de áudio e MIDI, incluindo `L6_INTERNAL_IOCTL_MIDI_ACTIVATE`, `L6_INTERNAL_IOCTL_MIDI_DEACTIVATE`, `L6_INTERNAL_IOCTL_MIDI_RETRIEVE` e operações AVStream de captura/renderização.

Essas strings são identificadores internos presentes no binário do driver. Em particular, `IM_USB_CONTROL_PACKET`, `IM_BRANDI_RAWUSB`, `IM_BRANDI_MMREAD` e `IM_BRANDI_MMWRITE` constituem evidência forte de que o driver contém uma via de comunicação USB proprietária, com operações nomeadas de leitura/escrita de baixo nível. Isso converge com os descritores do AMPLIFi 75 (duas interfaces vendor-specific Bulk IN/OUT) e com o relato histórico do FX100 sobre uma interface USB control-packet.

**Limite importante:** nomes de strings, isoladamente, não revelam os valores numéricos dos IOCTLs, o GUID da interface de dispositivo, o número da interface/pipe, o formato dos buffers, o handshake ou os comandos suportados. Também não provam que essa via controle presets ou parâmetros em tempo real; ela pode ser usada pelo updater, pelo bootloader, por mensagens de serviço ou por outra função proprietária.

### Imports e filtro AVStream

O cabeçalho PE de `l6Amplifi.sys` mostra um driver nativo x64, com imports de `ntoskrnl.exe`, `HAL.dll` e `WDFLDR.SYS`. O filtro `l6Amplifi_AvsFilter.sys` importa funções de `ks.sys` (Kernel Streaming) e do kernel do Windows, coerente com sua função AVStream de áudio. A análise de imports, por si só, não identifica o protocolo dos endpoints USB.

Hashes SHA-256 dos binários recebidos:

- `l6Amplifi.sys`: `961ce8dcb18499dc4f7929447b63a432f150db02adc17a42ad5afa3957c79aba`
- `l6Amplifi_AvsFilter.sys`: `a48fa721fb282fec15b967aaffa4cecb3c108aa6437b7b28756b811a819c1e3b`

### Conclusão atualizada

A hipótese de controle USB deixa de ser apenas uma possibilidade baseada nos descritores: o próprio driver contém identificadores explícitos de USB control packet e de operações RAWUSB/MMREAD/MMWRITE. Portanto, existe evidência estática forte de uma implementação de comunicação USB proprietária na família de drivers AMPLIFi.

Ainda não há prova de que essa implementação exponha a API de controle de presets do aplicativo Bluetooth, nem que o AMPLIFi 75 aceite comandos de edição pelo USB. O próximo passo correto é localizar, sem executar nada, os valores/códigos e as estruturas associados a esses identificadores no binário e no aplicativo/utilitário oficial já disponível. Não abrir os endpoints Bulk nem emitir IOCTLs experimentais nesta etapa.

Estado:
- Interfaces USB vendor-specific Bulk no AMPLIFi 75: **confirmadas pelos descritores**.
- Identificadores de USB control packet e RAWUSB/MMREAD/MMWRITE no driver: **confirmados por análise estática**.
- Uso pelo updater/bootloader: **plausível, mas ainda não mapeado neste binário**.
- Controle USB de presets/efeitos: **não comprovado**.
- Nenhuma transferência USB ativa ou alteração no amplificador foi realizada.


### Mapeamento adicional por desassemblagem estática

Uma inspeção adicional do código x64 do próprio `l6Amplifi.sys` encontrou referências RIP-relative às strings `IM_BRANDI_MMREAD`, `IM_BRANDI_MMWRITE`, `IM_USB_CONTROL_PACKET` e `IM_BRANDI_RAWUSB`. Elas são retornadas por uma rotina de seleção baseada em um identificador numérico recebido em `ECX`; portanto, não são apenas strings soltas sem referência de código.

O trecho de dispatch permite mapear com segurança os seguintes valores:

| Identificador | Nome interno retornado |
|---:|---|
| `0x0200` | `IM_BRANDI_MMREAD` |
| `0x0201` | `IM_BRANDI_MMWRITE` |
| `0x0202` | `IM_BRANDI_GETSTATUS` |
| `0x0203` | `IM_BRANDI_GETVERSION` |
| `0x0204` | `IM_BRANDI_GETDECRYPTKEY` |
| `0x0206` | `IM_USB_CONTROL_PACKET` |
| `0x0207` | `IM_BRANDI_RAWUSB` |

O código também contém nomes para `IM_BRANDI_GETSHARCFWVERSION`, `IM_GET_DRIVER_VERSION` e diversas operações de áudio/ASIO. Não atribuímos um identificador a esses nomes sem confirmar a respectiva ramificação do dispatch.

**Significado:** agora temos mais do que nomes de símbolos. O driver tem um conjunto de identificadores de mensagem para leitura/escrita de memória, consulta de status/versão, obtenção de chave, USB control packet e acesso RAWUSB. Isso confirma uma API interna proprietária de baixo nível no driver. Não significa que os códigos `0x0200`–`0x0207` sejam enviados diretamente nos endpoints USB: podem ser IDs de mensagens/IOCTL da interface do driver para uma camada de software no host. O próximo alvo é localizar o consumidor desses identificadores no aplicativo/utilitário oficial e identificar como os buffers são montados e encaminhados.


### Correção e refinamento da interpretação dos identificadores (2026-11-25)

Uma revisão de desassemblagem corrigiu a associação dos dois últimos nomes e esclareceu a função da rotina de mapeamento. O mapeamento correto do lookup de nomes é:

| ID interno | Nome retornado |
|---:|---|
| `0x0200` | `IM_BRANDI_MMREAD` |
| `0x0201` | `IM_BRANDI_MMWRITE` |
| `0x0202` | `IM_BRANDI_GETSTATUS` |
| `0x0203` | `IM_BRANDI_GETVERSION` |
| `0x0204` | `IM_BRANDI_GETDECRYPTKEY` |
| `0x0205` | `IM_BRANDI_GETSHARCFWVERSION` |
| `0x0206` | `IM_BRANDI_RAWUSB` |
| `0x0207` | `IM_USB_CONTROL_PACKET` |

**Correção da conclusão anterior:** a rotina em `0x1400350C4` que traduz IDs em nomes é chamada por caminhos de logging/diagnóstico. Portanto, a existência dessa tabela, sozinha, não provaria que cada ID é um comando USB executável nem que os valores são enviados diretamente ao dispositivo. A tabela é uma nomenclatura de mensagens internas do driver.

Há, porém, evidência mais concreta no dispatcher de mensagens do driver, em torno de `0x140020CDD`: ele compara os IDs `0x0200`–`0x0206` e possui um ramo específico para `0x0206` (`IM_BRANDI_RAWUSB`). Nesse ramo, o código encaminha um buffer associado à mensagem (ponteiro para a região após o cabeçalho de 12 bytes) para uma função virtual do objeto de dispositivo, no deslocamento de vtable `+0x2A0`. O retorno dessa chamada é tratado como status da operação. Isso demonstra que a mensagem interna RAWUSB é efetivamente reconhecida e encaminhada por um caminho de execução do driver.

O ramo de `0x0207` (`IM_USB_CONTROL_PACKET`) não aparece nesse mesmo trecho do dispatcher; não devemos inferir que ele seja executado ali. Pode pertencer a outra camada/caminho ou a outra versão do driver. A finalidade e a estrutura exata do buffer encaminhado pelo ramo RAWUSB ainda não estão decodificadas.

### O que essa evidência muda

- `IM_BRANDI_RAWUSB` não é apenas uma string isolada: o dispatcher contém um ramo que encaminha o buffer da mensagem RAWUSB a um método do objeto de dispositivo.
- Isso é evidência forte de uma operação RAWUSB implementada no driver, compatível com a hipótese de acesso às interfaces vendor-specific.
- Ainda não identificamos qual endpoint (0x81/0x01 ou 0x82/0x02) o método usa, nem os formatos de solicitação/resposta, inicialização, timeouts ou limites de tamanho.
- A operação `IM_USB_CONTROL_PACKET` está nomeada na tabela, mas seu caminho de execução não foi localizado nesta análise.
- Nada nessa análise prova leitura ou escrita de presets. Não se deve emitir uma mensagem `0x0206` experimental nem chamar o método virtual diretamente.

O próximo alvo estático é rastrear a implementação do método virtual no deslocamento `+0x2A0`, identificar a classe/objeto que o contém e seguir a construção do objeto USB/pipe. Isso deve revelar se o método faz transferências Bulk, control transfers ou delega a outra camada, sem abrir o dispositivo físico.


### Limite adicional: interpretação do slot indireto `+0x2A0`

A revisão ampliada mostrou que o padrão de chamada indireta no deslocamento `+0x2A0` ocorre em muitos outros pontos do driver, não apenas no ramo RAWUSB. Por isso, não é correto afirmar que esse deslocamento já identifica uma função USB específica ou que seja necessariamente uma vtable C++ do objeto físico. Pode ser uma entrada de tabela de funções de framework/objeto WDF ou uma interface interna compartilhada. O que o desassemblador permite afirmar é somente que o ramo `0x0206` encaminha o buffer da mensagem para uma chamada indireta através desse slot e verifica o status retornado.

Assim, a evidência atual demonstra o despacho da mensagem RAWUSB para uma operação indireta do driver, mas ainda não identifica a implementação final nem prova que ela seleciona diretamente os pipes Bulk `0x81/0x01` ou `0x82/0x02`. O mapeamento de endpoints continua pendente.


## Análise do aplicativo oficial Android 2.61.0 (2026-11-25)

Foi reaberto o arquivo do usuário `AMPLIFi Remote 2.61.0.zip` (50.533.314 bytes), extraído o APK interno e examinada estaticamente a biblioteca nativa x86 `libAmplifiRemoteNdk.so`. Nenhum aplicativo foi executado e nenhum dispositivo foi conectado durante esta análise.

### O que a biblioteca confirma

A biblioteca nativa exporta símbolos de controle do Editor e Librarian, incluindo operações de obter/definir parâmetros, carregar modelos, obter e definir presets e registrar eventos. A camada de transporte do aplicativo é expressa por `IDevicePort`; o objeto Android inclui métodos `SppInData`, `SppOutStreamData`, `setDelegate(ISppOutStreamSink*)` e `setSppDelegate`. Isso é coerente com a comunicação de controle do aplicativo Android pelo caminho SPP/Bluetooth já investigado.

A biblioteca também contém um subsistema de atualização de firmware `L6UUE`, com `IOStream`, `UpdateDevice`, `IOStreamUpdateEngine` e rotinas de serialização de comandos/estruturas de atualização. O método `AmplifiRemoteManager::OpenFirmwareUpdate(int,int)` cria um `L6AndroidNdkDevice`, instala um delegado `ISppOutStreamSink` e abre o dispositivo; a classe Android tem rotinas explícitas de SPP e de atualização. O APK contém textos de interface que recomendam atualizar por USB usando o Line 6 Updater para Mac/PC, e também menciona atualização por Bluetooth no Android.

### O que não foi encontrado

Na biblioteca nativa Android examinada, não foram identificadas classes ou símbolos explícitos para `UsbManager`, `UsbDeviceConnection`, abertura de interfaces Bulk USB ou um transporte USB de controle do Editor/Librarian. A presença de `L6USBINFO` e do motor genérico `L6UUE` não basta para afirmar que o aplicativo Android implemente controle USB de presets.

### Conclusão cruzada

1. O aplicativo Android oficial confirma que Editor/Librarian usam uma abstração de porta com callbacks SPP, consistente com o protocolo Bluetooth.
2. O pacote do driver Windows confirma identificadores e um ramo de despacho interno `IM_BRANDI_RAWUSB`.
3. O material do aplicativo Android documenta USB como caminho recomendado para firmware por meio do Line 6 Updater de desktop, mas não demonstra que o Editor Android ou Windows use a interface RAWUSB para presets.
4. Ainda é necessário identificar o consumidor Windows das mensagens `IM_BRANDI_RAWUSB`/`IM_USB_CONTROL_PACKET` e mapear a estrutura dos buffers. A análise do APK Android não resolve esse ponto.

A próxima etapa continua sendo estática: procurar no conteúdo do pacote oficial do Windows/Line 6 Updater (se já estiver disponível) referências às mensagens do driver, GUIDs, IOCTLs e estruturas RAWUSB. Não executar o atualizador nem iniciar atualização de firmware.


### Mapeamento do IOCTL principal do driver (análise estática adicional)

O dispatcher de Device Control em torno de `0x14002CCC1` compara o código recebido e possui um ramo específico para `0x80002000`. Esse ramo obtém uma função do objeto de dispositivo no deslocamento de tabela `+0xB8` e a chama passando o contexto, buffers de entrada/saída e parâmetros de tamanho. A rotina de diagnóstico em `0x140034F44` traduz `0x80002000` para o rótulo `L6_IOCTL_MESSAGE`; as outras mensagens customizadas adjacentes são:

| IOCTL | Rótulo no driver |
|---:|---|
| `0x80002000` | `L6_IOCTL_MESSAGE` |
| `0x80002004` | `L6_IOCTL_DEV_CAPS` |
| `0x80002008` | `L6_IOCTL_CALLBACK` |
| `0x8000200C` | `L6_IOCTL_GET_APP_CONTEXT` |

O rótulo vem da rotina de tradução/diagnóstico; a existência do ramo `0x80002000` no dispatcher de Device Control é uma evidência separada de que esse código é efetivamente roteado pelo driver.

O caminho analisado é compatível com uma arquitetura de mensagens em duas etapas: um cliente em user mode chama `DeviceIoControl` com `L6_IOCTL_MESSAGE`, e o driver processa uma mensagem interna cujo cabeçalho contém um ID `IM_BRANDI_*`. O dispatcher interno analisado reconhece `0x0206` (`IM_BRANDI_RAWUSB`) e encaminha os bytes após 12 bytes iniciais do buffer para uma chamada indireta do objeto. A estrutura exata desses 12 bytes ainda não está decodificada e não deve ser confundida com o cabeçalho RSMC/BSP do Bluetooth.

**Limites:** ainda não localizamos o aplicativo/serviço Windows que emite esses IOCTLs, nem a implementação final da chamada indireta RAWUSB. Também não identificamos endpoint USB, interface ou protocolo de aplicação. A evidência torna muito provável que o driver ofereça uma API proprietária de mensagens com caminho RAWUSB, mas não prova que o aplicativo editor use esse caminho para ler ou gravar presets.

Próxima etapa estática: identificar a classe/objeto que fornece o método `+0xB8`, seguir a construção e validação do pacote `L6_IOCTL_MESSAGE`, e localizar o cliente user-mode que chama `DeviceIoControl`. Não emitir esses IOCTLs experimentalmente.


## Comparação com pesquisa independente USB da família AMPLIFi (AMPLIFi TT, 2026-11-25)

Foi examinado o projeto público MIT [Jmainguy/line6-tt](https://github.com/Jmainguy/line6-tt), dedicado ao controle USB do AMPLIFi TT (PID `0x5064`). Ele contém código, documentação de protocolo, ferramentas de inspeção e um ledger de evidências. O próprio projeto distingue rigorosamente o que foi observado no TT do que ainda depende de prova.

### Correspondência física com o AMPLIFi 75

O código `tools/amplifi_usb.py` desse projeto identifica, no TT:

| Interface | Papel atribuído pelo projeto | OUT | IN |
|---|---|---:|---:|
| 0 | CtrlPipe | `0x01` | `0x81` |
| 1 | MsgPipe | `0x02` | `0x82` |

O usuário forneceu descritores do AMPLIFi 75 com os mesmos números de interface, endereços de endpoint e tipo Bulk. O INF Line 6 fornecido também lista os PIDs 5061 (75) e 5064 (TT) no mesmo pacote/serviço de driver. Portanto, a correspondência de topologia é forte, embora o papel funcional de cada pipe ainda não tenha sido testado diretamente no 75.

### Como o driver Windows transporta USB control packets

O ledger do projeto independente documenta a mensagem interna `0x0207 = IM_USB_CONTROL_PACKET` e o IOCTL `0x80002000 = L6_IOCTL_MESSAGE`. A ferramenta `tools/windows_interposer_control_reference.py` mostra o envelope de 20 bytes: cabeçalho da mensagem, identificador `0x207`, quatro bytes reservados, pacote USB SETUP de oito bytes e, para OUT, dados adicionais. O limite do buffer Interposer é 0x54 bytes, deixando no máximo 64 bytes para o payload. A análise do projeto conclui que o driver retira esse envelope e encaminha somente o pacote SETUP/dados ao transporte USB; o envelope Interposer não vai ao amplificador.

Isso explica a relação entre os nomes encontrados no nosso `l6Amplifi.sys` e a arquitetura USB: `IM_USB_CONTROL_PACKET` é a operação de controle USB; `IM_BRANDI_RAWUSB` é uma operação distinta de acesso USB bruto. O IOCTL `L6_IOCTL_MESSAGE` é a porta de mensagens do driver, não um comando de preset.

### Comandos USB de atualização documentados no TT

O projeto TT relata que o Line 6 Updater 1.28 usa transferências vendor/device no endpoint de controle USB (EP0), com `wValue=0`, `wIndex=0`, e blocos de até 64 bytes:

- `bRequest=0x01`, IN, 4 bytes: consulta de versão ToneMatch. No TT testado, retornou `00 00 61 02` (firmware 2.61).
- `bRequest=0x68`, IN/OUT: fluxo UUE usado pelo atualizador oficial, com transações de firmware. Não é uma operação de edição de preset.

Essas consultas são evidência do TT, não uma validação física no AMPLIFi 75. Em particular, não devemos enviar `0x68` no AmpAll nem iniciar qualquer transação de atualização.

### Resultado negativo importante: Editor Bluetooth não é automaticamente Editor USB

O projeto independente recuperou a sequência de sessão do Editor Android (SPP/RFCOMM, RSMC, router e stream) e tentou, no TT stock, colocar a mensagem de abertura de sessão nas duas interfaces Bulk. O ledger registra:
- enquadramento bruto no MsgPipe: timeout;
- enquadramento RobustSerial no CtrlPipe: escrita concluída, sem resposta;
- enquadramento RobustSerial no MsgPipe: timeout e backpressure que exigiu reinicialização do TT.

O roadmap do projeto conclui que o firmware stock do TT expõe USB Audio Class 2 e os dois pipes Bulk ligados à infraestrutura do atualizador, mas não uma sessão de Editor USB equivalente ao Bluetooth. O projeto passou então a investigar um caminho de firmware modificado para criar essa funcionalidade; isso não deve ser confundido com suporte existente no firmware stock.

**Aplicação ao nosso AMPLIFi 75:** o resultado negativo é direto para o TT, não para o 75. Contudo, a mesma família de driver, a topologia de interfaces/EPs idêntica e o fato de o aplicativo oficial usar SPP tornam provável que o firmware stock do 75 também não aceite simplesmente o protocolo Editor Bluetooth sobre Bulk USB. A conclusão específica do 75 permanece pendente de uma confirmação segura e não destrutiva; não vamos repetir os testes que causaram backpressure no TT.

### Decisão de arquitetura para AmpAll

1. Manter Bluetooth SPP como caminho primário para controle de presets, parâmetros e efeitos.
2. Tratar USB Audio como função separada e já confirmada.
3. Tratar EP0/Interposer e os pipes CtrlPipe/MsgPipe como transporte proprietário usado pelo driver/atualizador, não como Editor USB disponível.
4. Não enviar o handshake Editor SPP sobre Bulk USB e não experimentar mensagens `0x0206`/`0x0207` arbitrárias.
5. Antes de qualquer teste físico no 75, concluir a implementação de um verificador somente leitura para consulta de descritores e, se necessário, versão via `bRequest=0x01`. A consulta de versão precisa de autorização operacional explícita e deve ser isolada de qualquer caminho de atualização.
6. Não implementar edição de presets via USB no firmware stock até existir evidência positiva específica do AMPLIFi 75.

Fontes técnicas:
- Projeto independente e código: https://github.com/Jmainguy/line6-tt
- Protocolo Editor recuperado: https://github.com/Jmainguy/line6-tt/blob/main/docs/USB-EDITOR-PROTOCOL.md
- Avaliação do limite do firmware stock: https://github.com/Jmainguy/line6-tt/blob/main/docs/USB-EDITOR-ROADMAP.md
- Evidências e resultados negativos no TT: https://github.com/Jmainguy/line6-tt/blob/main/docs/EVIDENCE-LEDGER.md
- Mapeamento CtrlPipe/MsgPipe e comandos EP0: https://github.com/Jmainguy/line6-tt/blob/main/tools/amplifi_usb.py
- Envelope Windows Interposer: https://github.com/Jmainguy/line6-tt/blob/main/tools/windows_interposer_control_reference.py


## Preparação do primeiro teste USB somente leitura no AMPLIFi 75

Com base no protocolo do driver e na referência independente do TT, foi criado:

`tools/windows/Query-AmplifiUsbVersion.ps1`

O script tem uma operação fixa, sem parâmetros para alterar o comando. Ele:
1. enumera interfaces USB presentes pela GUID padrão `GUID_DEVINTERFACE_USB_DEVICE`;
2. seleciona exclusivamente `VID_0E41&PID_5061` (AMPLIFi 75);
3. abre o handle do dispositivo;
4. envia uma única mensagem `L6_IOCTL_MESSAGE` (`0x80002000`) com `IM_USB_CONTROL_PACKET` (`0x0207`);
5. a mensagem contém apenas o SETUP `C0 01 00 00 00 00 04 00`: vendor/device IN, request `0x01`, value/index zero, quatro bytes;
6. valida o envelope de resposta de 12 bytes e exibe a versão e os quatro bytes recebidos.

O script não contém caminho para transferências OUT, Bulk, request `0x68`, handshake UUE, firmware, presets ou parâmetros. Se o dispositivo não for encontrado, o handle não abrir, o IOCTL falhar ou a resposta não corresponder ao formato esperado, ele encerra com erro e não tenta outro comando.

### Teste pendente do usuário

Quando solicitado, executar no Windows PowerShell (não é necessário iniciar o Line 6 Updater):

```powershell
Set-ExecutionPolicy -Scope Process Bypass
& "D:\\CAMINHO\\Query-AmplifiUsbVersion.ps1"
```

O caminho deve ser substituído pelo local em que o arquivo foi baixado do branch `integration/import-source-baselines`. O resultado esperado é o caminho do dispositivo, a versão reportada e os quatro bytes brutos. O valor exato ainda não é conhecido para o AMPLIFi 75; o TT de referência retornou `00 00 61 02` (2.61), mas não presumimos que o 75 tenha a mesma versão.

Este será apenas um teste de consulta de versão. Não prova controle de presets por USB, mas confirma se a camada EP0/Interposer do driver pode ser usada pelo AmpAll no AMPLIFi 75. Nenhum teste foi executado ainda.


## Correção baseada na enumeração de interfaces PnP do AMPLIFi 75 (2026-11-25)

A saída completa de `pnputil /enum-interfaces` fornecida pelo usuário identificou a interface proprietária que faltava no teste anterior:

- Caminho: `\\\\?\\USB#VID_0E41&PID_5061#0_________#{db88d911-bde3-443a-9bff-d29f59653e89}\\InterposerDevice`
- GUID da classe: `{db88d911-bde3-443a-9bff-d29f59653e89}`
- Cadeia de referência: `InterposerDevice`
- Instância: `USB\\VID_0E41&PID_5061\\0_________`
- Estado: **Habilitado**

A mesma enumeração também mostrou a interface genérica USB (GUID `A5DCBF10-6530-11D2-901F-00C04FB951ED`), interfaces Kernel Streaming/áudio e interfaces Bluetooth. O inventário confirma que o caminho de interface proprietário do driver Line 6 está publicado pelo PnP; não é necessário inferir seu GUID a partir do INF.

O teste anterior falhou com Win32 `ERROR_FILE_NOT_FOUND (2)` ao tentar abrir o caminho obtido pela GUID USB genérica. Isso não foi uma falha do IOCTL nem uma rejeição do pedido USB: o handle nunca foi aberto e nenhum pedido chegou ao amplificador.

### Correção do verificador

`tools/windows/Query-AmplifiUsbVersion.ps1` foi atualizado para enumerar a GUID proprietária `DB88D911-BDE3-443A-9BFF-D29F59653E89`, em vez da GUID genérica USB. O filtro permanece restrito ao VID/PID `0E41:5061`; a operação continua limitada a uma única consulta EP0 vendor/device IN `bRequest=0x01`, quatro bytes, através de `L6_IOCTL_MESSAGE`.

O script atualizado ainda não foi executado após essa correção. Se a abertura do handle funcionar, o próximo resultado distinguirá uma falha de abertura de uma falha no IOCTL ou na resposta. Não se deve interpretar a existência da interface Interposer como prova de controle de presets: ela apenas confirma a interface proprietária do driver.

O PnP também confirmou o driver instalado `oem24.inf`, provedor Line 6, versão `2.0.0.0`, estado instalado/melhor classificação. Isso resolve a identificação do pacote ativo para o dispositivo, embora não altere a distinção entre versão do INF e versão de recurso do arquivo SYS.

**Estado deste passo:** interface proprietária PnP identificada e habilitada; caminho anterior genérico corrigido no script; novo teste físico de consulta de versão pendente; nenhum comando de escrita, transferência Bulk ou atualização foi enviado.


## Resultado físico confirmado: consulta USB de versão no AMPLIFi 75 (2026-11-25)

O usuário executou com sucesso a versão corrigida de `tools/windows/Query-AmplifiUsbVersion.ps1` em uma nova sessão do Windows PowerShell. A saída integral foi:

```text
DevicePath=\\?\usb#vid_0e41&pid_5061#0_________#{db88d911-bde3-443a-9bff-d29f59653e89}\interposerdevice
Version=2.60
Raw=0x02600000
Bytes=00 00 60 02
```

### O que ficou comprovado

1. A interface proprietária Line 6 `InterposerDevice`, GUID `DB88D911-BDE3-443A-9BFF-D29F59653E89`, foi enumerada e aberta com sucesso pelo script.
2. O caminho `DeviceIoControl` com `L6_IOCTL_MESSAGE (0x80002000)` e mensagem interna `IM_USB_CONTROL_PACKET (0x0207)` completou uma consulta real no AMPLIFi 75.
3. O amplificador respondeu ao pedido vendor/device IN `bRequest=0x01`, com quatro bytes `00 00 60 02`, interpretados pelo verificador como versão ToneMatch **2.60** (valor bruto `0x02600000`).
4. A falha anterior `ERROR_FILE_NOT_FOUND (2)` era exclusivamente a seleção da GUID genérica incorreta; não era rejeição do pedido pelo amplificador.

### Limites da conclusão

Este é o primeiro resultado positivo de comunicação USB proprietária ativa obtido diretamente no AMPLIFi 75. Confirma a consulta de versão pelo canal Interposer/EP0, mas **não** demonstra que as interfaces Bulk `0x81/0x01` ou `0x82/0x02` aceitem o protocolo Editor/Librarian, nem que seja possível ler, carregar, salvar ou editar presets por USB.

O teste foi somente leitura: não houve transferência Bulk, pedido USB OUT, request `0x68`, operação UUE, atualização de firmware ou alteração de preset. A versão observada é 2.60; não se deve inferir que seja a versão mais recente disponível.

### Próxima etapa técnica

- Registrar este resultado como baseline USB confirmado do AMPLIFi 75.
- Preservar a consulta de versão como diagnóstico somente leitura e tornar a inicialização C# do script idempotente para execuções repetidas na mesma sessão PowerShell (evitar erro de tipo já existente).
- Continuar a investigação estática do cliente Windows/driver para descobrir se há uma API distinta de Editor/Librarian. Não testar comandos arbitrários nem enviar o handshake Bluetooth sobre Bulk USB.
- Manter Bluetooth SPP como transporte primário de controle AmpAll até existir evidência positiva específica do 75 para operações de presets via USB.

**Estado atualizado:** USB Interposer/consulta de versão 2.60: **confirmado fisicamente no AMPLIFi 75**. USB Editor/presets: **não comprovado**.


## Refinamento da análise estática: despacho separado de RAWUSB e USB control packet (2026-11-25)

Foi feita nova desassemblagem do arquivo `l6Amplifi.sys` do pacote fornecido pelo usuário (PE x64, imagem-base `0x140000000`). Esta etapa foi estática: nenhum driver foi carregado ou executado.

### Dois caminhos de mensagem distintos

Na rotina de despacho de mensagens em `0x140023940`, o código lê o ID interno da mensagem e seleciona um método do objeto de dispositivo por chamada indireta. O trecho relevante é:

- ID `0x0206`: carrega o método no deslocamento `+0x168` do objeto/vtable.
- ID `0x0207`: carrega o método no deslocamento `+0x170` do objeto/vtable.
- Ambos convergem para a mesma sequência de chamada indireta, mas usam entradas diferentes.

O trecho de despacho para `0x0207` é observado em `0x140023AA2`–`0x140023ABB`; para `0x0206`, em `0x140023A9A`–`0x140023ACA`. A chamada comum ocorre em `0x140023B56`.

Também foi localizada uma rotina de registro em `0x140004AB0` que registra explicitamente o ID `0x0207` e outros IDs de serviço por chamadas repetidas a `0x14002D0F0`. Isso reforça que `0x0207` faz parte do conjunto de mensagens reconhecidas pelo driver, e não é apenas uma string de diagnóstico.

### Relação com a consulta física já realizada

O verificador executado com sucesso no AMPLIFi 75 envia `IM_USB_CONTROL_PACKET (0x0207)` dentro de `L6_IOCTL_MESSAGE (0x80002000)`. A resposta física `00 00 60 02` (versão 2.60) comprova que esse caminho de mensagem, a interface Interposer e a operação de controle USB usada pelo verificador funcionaram no dispositivo.

### O que ainda não é possível concluir

- O deslocamento `+0x170` identifica a entrada de método selecionada para `0x0207`, mas não identifica sozinho o código final que realiza a transferência USB.
- O deslocamento `+0x168` identifica uma entrada diferente para `0x0206` (RAWUSB), mas ainda não revela seu protocolo, endpoints, formato de buffers ou semântica.
- A presença de uma operação RAWUSB não demonstra que ela seja um canal de Editor/Librarian, nem que aceite comandos de preset.
- Não foi localizado, nesta etapa, um consumidor user-mode do driver que use RAWUSB para edição de presets.

**Correção de precisão em relação à análise anterior:** a afirmação anterior de que o ramo `0x0207` não aparecia no dispatcher de mensagens em `0x140020CDD` continua válida para aquele dispatcher específico. A nova rotina `0x140023940` é outro nível de despacho e contém explicitamente o ramo `0x0207`. Portanto, não há contradição: são dispatchers/camadas diferentes.

### Próxima etapa estática

Rastrear as entradas de método `+0x168` e `+0x170` até suas implementações concretas, identificar a classe/objeto que as fornece e verificar se RAWUSB encaminha operações para pipes Bulk ou para outro transporte. Não executar `0x0206` experimentalmente, não enviar o handshake Bluetooth por USB e não iniciar qualquer operação UUE/firmware.


### Identificação do handler de USB control packet e validação do SETUP

A análise foi aprofundada até o handler selecionado pela entrada `+0x170`:

1. Nas tabelas de função do driver, a entrada `+0x170` aponta para o thunk `0x140004AA0`.
2. Esse thunk transfere a execução para `0x1400252E0`.
3. A rotina `0x1400252E0` obtém um cabeçalho de 12 bytes da mensagem Interposer e trata os bytes seguintes como um pacote USB SETUP.
4. O código lê o campo `wLength` no deslocamento 6 do SETUP, valida o tamanho do buffer e distingue a direção do pedido pelo bit 7 de `bmRequestType`.
5. No caminho IN, copia o SETUP para a estrutura de saída e chama um método do objeto de transporte USB no deslocamento `+0x2A0`; em seguida, propaga o status e o tamanho dos dados recebidos para a resposta.

O SETUP usado no teste físico do AmpAll foi `C0 01 00 00 00 00 04 00`: `bmRequestType=0xC0` (vendor/device, IN), `bRequest=0x01`, `wValue=0`, `wIndex=0`, `wLength=4`. Ele corresponde ao caminho IN observado no handler, e a resposta física de quatro bytes confirma o funcionamento ponta a ponta desse percurso no AMPLIFi 75.

**O que foi mapeado:** o ID `0x0207` chega a um handler que interpreta e valida um USB SETUP packet e o encaminha a uma operação de transporte USB de nível inferior. Isso é evidência de implementação efetiva do canal EP0/USB control packet, não apenas de uma tabela de nomes.

**O que ainda não foi mapeado:** o método inferior no deslocamento `+0x2A0` permanece indireto nesta análise. Não temos identificação conclusiva do pipe/interface usado pelo handler RAWUSB `0x0206`, nem prova de que ele transporte comandos de Editor/Librarian. O offset `+0x2A0` não deve ser rotulado como endpoint específico ou função USB conhecida sem seguir o objeto concreto.

### Idempotência do verificador PowerShell

O verificador foi ajustado para reutilizar o tipo C# `AmpAllUsbVersionProbe` quando ele já existe na sessão PowerShell, evitando a exceção `TYPE_ALREADY_EXISTS` ao executar o script mais de uma vez na mesma janela. O ajuste não altera a enumeração, o IOCTL, o SETUP packet nem a operação somente leitura.

Commit do ajuste: `45b61bb038e8242a60cf5418f4d4713ca0faec6c`.


### Rastreamento até a operação de transporte de controle USB

A rotina `0x1400252E0` encaminha o SETUP packet ao método `+0x2A0` do mesmo objeto. Nas tabelas de função que contêm o handler `+0x170` (`0x140004AA0`), a entrada `+0x2A0` aponta para `0x140024100`.

A rotina `0x140024100` apresenta características compatíveis com a execução de uma transferência USB control síncrona pelo driver:

- recebe ponteiro para SETUP e buffer de dados;
- verifica o ponteiro e o campo `wLength` no deslocamento 6 do SETUP;
- exige buffer de dados quando `wLength` é diferente de zero;
- usa o handle/objeto de dispositivo armazenado no campo `+0xB8`;
- prepara uma estrutura de requisição e chama uma função da tabela de funções WDF por meio do contexto global do driver;
- contém caminho de repetição/espera limitado (contador comparado com `0xEA60`) e trata estados de sucesso/erro antes de retornar o tamanho/resultado.

A análise permite afirmar que o handler `0x0207` não termina na validação do SETUP: ele alcança uma rotina inferior que prepara e encaminha uma operação de controle USB ao dispositivo por meio da infraestrutura WDF. Não foi identificado com segurança, apenas pelo deslocamento da tabela WDF, o nome exato da função WDF chamada; portanto, não atribuímos um nome de API específico.

### Cadeia de execução atualmente sustentada

```text
DeviceIoControl(IOCTL 0x80002000)
  -> mensagem Interposer 0x0207
    -> dispatcher de mensagens 0x140023940
      -> método +0x170 / thunk 0x140004AA0
        -> handler 0x1400252E0
          -> validação do SETUP e wLength
            -> método +0x2A0 / 0x140024100
              -> preparação e chamada da operação USB control via WDF
```

O teste físico do usuário percorreu essa cadeia com o pedido IN `C0 01 00 00 00 00 04 00` e recebeu `00 00 60 02`. Assim, a cadeia de consulta EP0/Interposer está confirmada no AMPLIFi 75.

**Limite preservado:** isso identifica o caminho de controle EP0, não o transporte Bulk. A interface de controle USB de versão não é, por si só, uma API de edição de presets. O caminho `0x0206 / IM_BRANDI_RAWUSB` continua sem mapeamento funcional suficiente para ser usado pelo AmpAll.


### Resultado parcial do rastreamento de IM_BRANDI_RAWUSB (0x0206)

Foi seguido o caminho do ID `0x0206` na família de tabelas de método que também contém o handler de USB control packet:

- dispatcher `0x140023940`: seleciona entrada `+0x168`;
- thunk `0x140004680`: encaminha para a entrada `+0x3A8` do objeto;
- nas tabelas examinadas dessa família, essa entrada resolve para `0x140021B40`.

A rotina `0x140021B40`:
- exige um contexto não nulo no campo `this+0x690`;
- obtém buffers de entrada/saída com tamanho mínimo de 12 bytes por meio da tabela de funções do framework;
- quando o contexto existe e o buffer de saída é suficiente, constrói uma resposta de 20 bytes, com ID interno `0x0249`;
- preenche dois campos da resposta com valores obtidos por getters do objeto de estado em `this+0x690`.

Nesse caminho concreto não foi observada chamada para a rotina de transferência USB control `0x140024100`, nem acesso explícito aos endpoints Bulk `0x81/0x01` ou `0x82/0x02`. Portanto, apesar do nome `IM_BRANDI_RAWUSB`, **o handler recuperado até aqui se comporta como consulta/retorno de estado**, e não como uma transferência Bulk arbitrária.

**Limite:** isso descreve o handler e as tabelas de método examinadas nesta versão do driver. Não prova que não exista outro caminho RAWUSB em outra classe, contexto ou versão do software. O próximo passo é localizar os consumidores user-mode e verificar como eles constroem a mensagem `0x0206`; sem esse contexto, não devemos tentar usá-la como API de transferência de dados.


### Precisão sobre o campo de versão retornado

O pedido EP0 `bRequest=0x01` foi tratado na referência técnica independente do AMPLIFi TT como consulta de versão ToneMatch. Portanto, o valor `2.60` observado no AMPLIFi 75 deve ser descrito como **versão ToneMatch retornada por esse pedido**, e não como confirmação independente de toda a versão do firmware principal do amplificador. O valor bruto e os bytes recebidos permanecem exatamente `0x02600000` e `00 00 60 02`.

A compatibilidade oficial do Line 6 Updater 1.28 inclui AMPLIFi 75, mas o fato de o Updater suportar firmware do equipamento não transforma a consulta ToneMatch em uma leitura completa de versão de todos os componentes. Fontes:
- https://line6.com/software/index.html?locale=en_UK&name=Line+6+Updater&os=All&submit_form=set
- https://line6.com/support/topic/14129-update-workarounds-long-story/


### Identificação exata da chamada WDF usada pelo handler EP0

A chamada indireta observada em `0x140024100` foi correlacionada com a tabela pública de índices de funções KMDF. O driver carrega a entrada no deslocamento `+0xA68` da tabela WDF:

`0xA68 / 8 = 333`

No cabeçalho público `wdffuncenum.h` do Windows Driver Frameworks, índice 333 corresponde a:

`WdfUsbTargetDeviceSendControlTransferSynchronouslyTableIndex = 333`.

Fonte Microsoft (código público do WDF 1.27):
https://github.com/microsoft/Windows-Driver-Frameworks/blob/main/src/publicinc/wdf/kmdf/1.27/wdffuncenum.h

A documentação oficial descreve essa função como a API KMDF que constrói uma solicitação USB control transfer e a envia sincronamente ao dispositivo, recebendo o SETUP packet, o descritor de memória e o número de bytes transferidos:
https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/wdfusb/nf-wdfusb-wdfusbtargetdevicesendcontroltransfersynchronously

**Conclusão técnica refinada:** o caminho `0x0207` termina comprovadamente na DDI `WdfUsbTargetDeviceSendControlTransferSynchronously`, isto é, em uma transferência USB control real do driver KMDF. Não é apenas uma função genérica ou uma interpretação baseada em strings.

A correspondência do índice 333 foi verificada na tabela pública WDF 1.27; o driver é um binário KMDF e usa a tabela de funções WDF. A versão exata do runtime KMDF vinculado pelo driver não foi determinada nesta etapa, portanto a identificação é baseada no índice estável publicado, não em uma inferência sobre a versão do Windows instalada.

Esse mapeamento confirma a arquitetura EP0/Interposer, mas não altera a conclusão sobre Bulk: ainda não há evidência de que o Editor/Librarian use as interfaces Bulk nem que a mensagem `0x0206` forneça controle de presets.


### Identificação das chamadas WDF de buffer do IOCTL

A mesma correlação de índices identifica as duas chamadas de buffer no handler `0x1400252E0`:

| Deslocamento na tabela WDF | Índice (offset / 8) | DDI KMDF |
|---:|---:|---|
| `+0x868` | 269 | `WdfRequestRetrieveInputBuffer` |
| `+0x870` | 270 | `WdfRequestRetrieveOutputBuffer` |
| `+0xA68` | 333 | `WdfUsbTargetDeviceSendControlTransferSynchronously` |

Os índices 269, 270 e 333 correspondem às entradas publicadas em `wdffuncenum.h` para KMDF 1.27:
https://github.com/microsoft/Windows-Driver-Frameworks/blob/main/src/publicinc/wdf/kmdf/1.27/wdffuncenum.h

Isso fecha a interpretação dos buffers: o handler recupera os buffers de entrada/saída do pedido WDF, interpreta o SETUP packet recebido e encaminha a operação por uma DDI específica de transferência control síncrona. A evidência é muito mais específica que uma simples chamada indireta genérica.

**Importante:** a rotina analisada é uma transferência de controle USB (EP0). As DDIs de leitura/escrita de pipe Bulk são outras funções WDF, com índices diferentes; não foram identificadas nesta cadeia. Isso não fornece base para enviar comandos de Editor ou dados de preset às interfaces Bulk.


## Evidência estática de pipes Bulk no driver Line 6 (2026-11-25)

A desassemblagem avançou além da consulta EP0 e identificou uso real das APIs WDF de pipes no driver `l6Amplifi.sys`.

### Enumeração das interfaces e pipes

A rotina em torno de `0x140005A4A`–`0x1400060A8`:
- consulta o número de interfaces do dispositivo com a DDI WDF na entrada `+0xA48`;
- obtém handles para as interfaces de índice 0, 1, 2, 3 e 4 usando a entrada `+0xB50`;
- seleciona a configuração multi-interface;
- itera as interfaces e seus pipes configurados;
- obtém cada pipe com `WdfUsbInterfaceGetConfiguredPipe` (entrada `+0xB68`);
- consulta direção com `WdfUsbTargetPipeIsInEndpoint` (entrada `+0xAB0`) e informações com `WdfUsbTargetPipeGetInformation` (entrada `+0xAA8`);
- classifica o tipo pelo campo `PipeType` da estrutura `WDF_USB_PIPE_INFORMATION` e armazena handles separados para as direções/tipos.

A estrutura pública confirma que `PipeType` fica no campo após `Size`, `MaximumPacketSize`, `EndpointAddress`, `Interval` e `SettingIndex`; a enumeração WDF inclui os tipos Control, Isochronous, Bulk e Interrupt:
- https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/wdfusb/ns-wdfusb-_wdf_usb_pipe_information
- https://learn.microsoft.com/fr-fr/windows-hardware/drivers/ddi/wdfusb/ne-wdfusb-_wdf_usb_pipe_type

### Leitura contínua e escrita

Foram identificados os seguintes caminhos no binário:

| Endereço/caminho | Entrada WDF | Função observada |
|---|---|---|
| `0x140010CE4`, tabela `+0xAF0` (índice 350) | `WdfUsbTargetPipeConfigContinuousReader` | configura leitura contínua em um pipe IN, com callback `0x140012320` |
| callback `0x140012320` | chama `0x140011120` | processa dados recebidos; examina campos/nibbles e encaminha registros a rotinas internas |
| `0x14001196F`, tabela `+0xAD8` (índice 347) | `WdfUsbTargetPipeFormatRequestForWrite` | formata uma requisição de escrita para um pipe |
| `0x1400119C8`, tabela `+0x7E8` | `WdfRequestSend` | envia a requisição de escrita |

A documentação Microsoft esclarece que o leitor contínuo só pode ser configurado em pipe Bulk ou Interrupt com endpoint IN. Como os descritores fornecidos para o AMPLIFi 75 mostram interfaces vendor-specific com Bulk IN/OUT e não mostram endpoints Interrupt, esse caminho de leitura contínua é compatível com o uso de um dos pipes Bulk IN proprietários:
https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/wdfusb/nf-wdfusb-wdfusbtargetpipeconfigcontinuousreader

A documentação WDF também descreve `WdfUsbTargetPipeFormatRequestForWrite` como o mecanismo para formatar uma requisição de escrita assíncrona em pipe USB, posteriormente enviada com `WdfRequestSend`:
https://learn.microsoft.com/en-us/windows-hardware/drivers/wdf/working-with-usb-pipes

### O que esta descoberta prova — e o que não prova

- O driver Line 6 não se limita ao EP0: ele enumera interfaces/pipe handles e contém caminhos ativos de leitura contínua e escrita em pipes.
- O callback de leitura contém um parser próprio de dados recebidos, indicando um fluxo proprietário além do áudio isócrono.
- Os descritores do AMPLIFi 75 identificam exatamente dois pares Bulk vendor-specific: interface 0 (`0x81/0x01`) e interface 1 (`0x82/0x02`). Portanto, a infraestrutura WDF de Bulk é relevante para as interfaces proprietárias presentes no equipamento.
- **Ainda não foi provado qual dos dois pares é usado por cada instância do driver**, nem que o fluxo seja o Editor/Librarian. O driver também atende atualização/serviços proprietários; a existência de leitura/escrita Bulk não significa que o firmware stock aceite o protocolo SPP/RSMC/BSP sobre USB.
- O código de escrita localizado prepara e envia requisições de pipe, mas a análise não identificou ainda o conteúdo funcional dessas mensagens nem um cliente user-mode que as use para presets.

### Próximo alvo

Rastrear a seleção de interface/pipe que alimenta o objeto com leitor contínuo, os campos de endpoint gravados no contexto e o conteúdo do callback `0x140011120`. Em paralelo, localizar quem envia as requisições de escrita e se o fluxo está associado ao subsistema UUE/atualização ou a um serviço de aplicação. Nenhuma transferência Bulk foi enviada pelo AmpAll ao equipamento.


### Refinamento: o leitor contínuo está necessariamente em um pipe Bulk IN

A estrutura pública `WDF_USB_PIPE_INFORMATION` confirma a ordem dos campos:
`Size`, `MaximumPacketSize`, `EndpointAddress`, `Interval`, `SettingIndex`, `PipeType`, `MaximumTransferSize`.
Assim, no buffer local iniciado em `rbp+0x0F`, o DWORD lido em `rbp+0x1B` é efetivamente `PipeType`.

O código compara esse campo e separa os tipos:
- valor 2: pipe isochronous;
- valor 3: pipe Bulk;
- valor 4: pipe Interrupt.

Essa numeração corresponde à enumeração KMDF pública, que reserva 0 para `Invalid`, seguida por Control, Isochronous, Bulk e Interrupt. O ramo Bulk usa `WdfUsbTargetPipeIsInEndpoint` para separar e armazenar os handles IN e OUT.

A DDI `WdfUsbTargetPipeConfigContinuousReader` (índice 350; deslocamento `+0xAF0`) aceita apenas pipe Bulk ou Interrupt com endpoint IN. Como os descritores USB completos do AMPLIFi 75 não mostram endpoints Interrupt, o leitor contínuo configurado em `0x140010CE4` está associado a um pipe **Bulk IN** do dispositivo. A rotina de conclusão `0x140012320` encaminha os dados recebidos para o parser `0x140011120`.

Da mesma forma, a chamada `WdfUsbTargetPipeFormatRequestForWrite` (índice 347; deslocamento `+0xAD8`) prepara uma escrita em pipe. O trecho observado está associado a uma rotina de tratamento/reenvio do driver; não se deve interpretá-lo como prova de que o aplicativo editor envia presets por esse caminho.

A tabela oficial KMDF 1.27 confirma os índices:
- 347 — `WdfUsbTargetPipeFormatRequestForWrite`
- 350 — `WdfUsbTargetPipeConfigContinuousReader`
- 253 — `WdfRequestSend`
https://github.com/microsoft/Windows-Driver-Frameworks/blob/main/src/publicinc/wdf/kmdf/1.27/wdffuncenum.h

**Conclusão refinada:** o driver ativo contém leitura contínua de um pipe Bulk IN e infraestrutura de escrita em pipe. Como o AMPLIFi 75 possui dois pares Bulk vendor-specific e nenhum endpoint Interrupt, isso confirma que o pacote de driver implementa tráfego de dados em pipes Bulk da família de interfaces proprietárias. O mapeamento exato entre interface 0/1 e a instância de reader/writer, assim como o protocolo e a finalidade (atualização, serviço ou Editor), continua pendente.


## Nova evidência: caminho MIDI interno no driver USB (2026-11-25)

A análise do callback de leitura Bulk revelou que o driver contém decodificação explícita de pacotes USB-MIDI Event Packet (MIDI 1.0), além das rotinas de áudio e firmware.

### Evidência no driver e no INF

No binário `l6Amplifi.sys` foram encontrados:
- `AVSM_MIDI_CAPTURE_PIN` e `AVSM_MIDI_RENDER_PIN`;
- `L6_INTERNAL_IOCTL_MIDI_ACTIVATE`;
- `L6_INTERNAL_IOCTL_MIDI_DEACTIVATE`;
- `L6_INTERNAL_IOCTL_MIDI_RENDER_STREAMPOINTER`;
- `L6_INTERNAL_IOCTL_MIDI_RETRIEVE`.

O INF instala os filtros associados `wdmaud,swmidi,redbook`, registra a subclasse `midi` e associa `Drivers\midi\wdmaud.drv` ao dispositivo. Isso demonstra que o pacote de driver foi preparado para expor funções MIDI ao subsistema multimídia do Windows, não apenas áudio wave.

### Evidência de decodificação USB-MIDI

O callback de leitura Bulk `0x140011120` usa a função `0x1400031DC`, que mapeia o nibble CIN (Code Index Number) de um USB-MIDI Event Packet para descrições textuais. A tabela de strings do próprio binário contém os nomes padrão:

| CIN | Descrição no driver |
|---:|---|
| `0x0` | unknown |
| `0x1` | Miscellaneous function codes (future) |
| `0x2` | Cable events (future) |
| `0x3` | 2 byte System Common message |
| `0x4` | 3 byte System Common message |
| `0x5` | SysEx start/continue |
| `0x6` | 1 byte System Common message / SysEx end |
| `0x7` | SysEx ends with following 2 bytes |
| `0x8` | SysEx ends with following 3 bytes |
| `0x9` | Note off |
| `0xA` | Note on |
| `0xB` | Poly keypress |
| `0xC` | Control change |
| `0xD` | Program change |
| `0xE` | PitchBend change |
| `0xF` | Single Byte |

A tabela foi extraída das strings e da função de lookup do driver; a rotina de recepção usa o nibble inferior do primeiro byte de cada pacote para selecionar essa descrição. Isso é evidência direta de que o driver entende o formato USB-MIDI Event Packet nos dados recebidos pelo pipe Bulk.

### Interpretação e limite

A combinação de:
- MIDI capture/render pins e IOCTLs internos;
- registro `wdmaud.drv` na subclasse MIDI;
- decodificação de CIN e SysEx no callback de leitura Bulk;
- existência de pipes Bulk IN/OUT nas interfaces vendor-specific;

indica um caminho MIDI implementado pelo driver Line 6. Como os descritores do dispositivo não apresentam uma interface USB Audio/MIDI class separada, a interpretação mais provável é que o driver faça a adaptação entre o tráfego Bulk proprietário e os pinos MIDI do Windows.

**Isso ainda não comprova que o AMPLIFi 75 exponha portas MIDI funcionais no Windows nem que aceite comandos MIDI de controle de presets.** O guia oficial do AMPLIFi documenta USB para áudio estéreo e atualização de firmware, sem documentar controle MIDI. Há também respostas antigas da comunidade Line 6 afirmando que o FX100/AMPLIFi não oferecia MIDI; elas são evidência histórica secundária e precisam ser confrontadas com o driver efetivamente instalado:
- https://line6.com/data/6/0a020a4121ff6127046427de5/application/pdf/AMPLIFi%20Pilot%27s%20Guide%20-%20English%20.pdf
- https://line6.com/support/topic/11820-amplifi-fx100-and-usb-midi-to-pc/
- https://line6.com/support/topic/39225-midi-support/

### Ferramenta de verificação não destrutiva preparada

Foi criado `tools/windows/Inspect-AmplifiMidi.ps1`. Ele consulta somente as APIs de inventário WinMM:
- `midiInGetNumDevs` / `midiInGetDevCapsW`;
- `midiOutGetNumDevs` / `midiOutGetDevCapsW`.

O script lista os nomes e capacidades dos dispositivos MIDI de entrada/saída do Windows. Não abre portas, não envia notas, CC, SysEx ou comandos de preset e não altera o amplificador.

Execução no Windows PowerShell 5.1:

```powershell
Set-ExecutionPolicy -Scope Process Bypass -Force
& "D:\downloads\Inspect-AmplifiMidi.ps1"
```

O arquivo deve ser baixado do branch `integration/import-source-baselines`:
https://github.com/axisogai/AmpAll/blob/integration/import-source-baselines/tools/windows/Inspect-AmplifiMidi.ps1

### Próxima etapa

1. Confirmar se o Windows enumera portas MIDI Line 6/AMPLIFi.
2. Se houver portas, rastrear estaticamente a relação entre `MIDI_RENDER_STREAMPOINTER`, a criação de USB-MIDI Event Packets e o pipe Bulk OUT.
3. Só depois pesquisar mensagens SysEx documentadas ou capturadas de uma operação legítima. Nenhuma mensagem MIDI será enviada pelo AmpAll nesta etapa.


### Confirmação adicional: dispatch real dos IOCTLs MIDI

Foi localizado o dispatcher interno em `0x14000F340`, associado a uma tabela de métodos cujo slot `+0xE0` aponta para essa rotina. Ele compara explicitamente os códigos:

| IOCTL | Nome interno | Método da classe |
|---:|---|---:|
| `0x80002400` | `L6_INTERNAL_IOCTL_MIDI_ACTIVATE` | `+0x490` |
| `0x80002404` | `L6_INTERNAL_IOCTL_MIDI_DEACTIVATE` | `+0x498` |
| `0x80002430` | `L6_INTERNAL_IOCTL_MIDI_RENDER_STREAMPOINTER` | `+0x4A0` |
| `0x80002436` | `L6_INTERNAL_IOCTL_MIDI_RETRIEVE` | `+0x4A8` |

Na tabela de métodos em `.rdata` no endereço relativo `0x3B558`, o slot `+0xE0` aponta para `0x14000F340`; os quatro slots MIDI apontam, respectivamente, para `0x1400107F0`, `0x140010A30`, `0x140010AC0` e `0x1400108D0`. Outras tabelas de classe do mesmo driver repetem os handlers de render/retrieve MIDI.

Os handlers de render e retrieve recuperam um cabeçalho de entrada de 8 bytes, validam o tamanho e encaminham a requisição para uma fila WDF selecionada pelo índice de stream. Isso demonstra que os nomes MIDI encontrados não são apenas strings de diagnóstico: existem códigos internos distintos, um dispatcher que os reconhece e handlers específicos de ativação, desativação, renderização e recuperação de dados MIDI.

**Limite:** a análise estática prova que o driver contém esse caminho MIDI, mas ainda não comprova que o Windows publique uma porta MIDI utilizável para o AMPLIFi 75 nesta instalação, nem que o firmware aceite comandos de edição de presets. O inventário WinMM preparado é o próximo teste necessário, sem envio de mensagens.
