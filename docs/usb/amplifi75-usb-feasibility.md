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