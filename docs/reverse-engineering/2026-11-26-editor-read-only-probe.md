# AmpAll — primeiro probe de sessão Editor/Librarian em Windows (somente leitura)

Data: 2026-11-26

## Objetivo

A captura física anterior confirmou o enlace SPP/RSMC e os heartbeats, mas não abriu os serviços de aplicação. Este probe foi preparado para validar o próximo nível: CONNECT dos serviços Editor e Librarian, leitura da tabela de símbolos e handshake de sessão, sem ler ou modificar presets.

## Sequência implementada

1. Abrir a porta serial Bluetooth SPP a 115200, 8N1, sem controle de fluxo.
2. Enviar a sequência de inicialização IAP `STOP`, `OK`, `START`.
3. Sincronizar os contadores RSMC com os contadores reais do amplificador.
4. Enviar os segmentos BSP CONNECT para:
   - Editor: endereço `0x03ED`, source local `0x2002`;
   - Librarian: endereço `0x03EF`, source local `0x2003`.
5. Aguardar a confirmação dos dois CONNECTs, sem repetir o handshake em caso de timeout.
6. Enviar o hello de quatro bytes do Librarian (`01 00 00 00`).
7. Consultar versão do Librarian, quantidade de presets e tamanho da tabela de símbolos.
8. Baixar somente a tabela de símbolos, validar cabeçalho, quantidade de nomes e tamanho, calcular CRC-32 e enviar o handshake de tabela ao Librarian.
9. Consultar a versão do Editor, enviar o mesmo handshake e consultar os estados `GET_DIRTY_STATE` e `GET_FBV_STATUS`.
10. Enviar `IAP STOP` ao encerrar e fechar a porta.

## Limites de segurança

O probe **não** envia:
- leitura de arquivo de preset ou nome de slot;
- carregamento de preset;
- gravação/renomeação de preset;
- comandos `SetDspModelParam` ou alteração de parâmetros;
- comandos do tuner;
- mensagens MIDI, SysEx ou transferências USB Bulk;
- comandos de atualização de firmware.

A tabela de símbolos é um dicionário de IDs e nomes, não um preset. O handshake CRC valida que o host e o amplificador estão usando a mesma tabela; não altera o tom nem grava dados no equipamento.

O script faz uma única tentativa por etapa. Em caso de falha, registra o ponto exato e encerra a sessão; não reenvia comandos automaticamente nem tenta recuperar uma sessão com handshakes repetidos.

## Arquivo e validação

Script:
`tools/windows/Probe-AmplifiEditorReadOnly.ps1`

O modo `-SelfTest` valida CRC-16, CRC-32, vetores binários CONNECT Editor/Librarian, segmento hello do Librarian, comando GET_VERSION e o envelope RSMC. O modo de teste não abre uma porta COM.

A workflow Windows executa esse self-test antes do build do projeto .NET Framework 4.8.

## Próximo passo

Após a validação automatizada, o teste físico necessário será executar o script no Windows com o AMPLIFi 75 ligado e conectado à porta SPP já identificada. O resultado determinará se o serviço Editor aceita o handshake no AMPLIFi 75. Mesmo que tudo funcione, esta etapa ainda não testa leitura de preset nem edição; essas capacidades serão liberadas em etapas separadas e somente após validar a resposta do serviço.


## Validação automatizada (2026-11-26)

A workflow Windows concluiu com sucesso:

- Run #17: https://github.com/axisogai/AmpAll/actions/runs/45879621783
- Commit validado: `b2a08815ea13b76ab6158b24569c858137eccbd1`
- Self-test: **sucesso** — CRC-16, CRC-32, CONNECT Editor/Librarian, Librarian hello, GET_VERSION e envelope RSMC.
- Build .NET Framework 4.8: **sucesso**.
- Artefato do aplicativo Windows: `ampall-windows-net48-release`, ID `15146688029`.

O self-test não abriu porta COM nem enviou bytes a um amplificador. O build valida o código do aplicativo Windows; não equivale a teste físico do probe. O teste físico SPP/Editor continua pendente.
