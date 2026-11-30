# MSC Coop — protocolo v2

## Estado

O envelope, handshake, heartbeat, PlayerState, EntityState, InteractionCommand e InteractionResult possuem codecs e testes locais. Os codecs e primitivas de identidade/estado estão compilados na biblioteca de protocolo; a integração dessas novas mensagens aos objetos reais do jogo ainda está pendente.

## Envelope binário

Todos os inteiros usam little-endian.

| Campo | Tamanho | Descrição |
|---|---:|---|
| Magic | 4 bytes | Identifica o protocolo próprio: `MSCP` |
| ProtocolVersion | 2 bytes | Versão do protocolo (atual: 2) |
| MessageType | 1 byte | Tipo da mensagem |
| Flags | 1 byte | Flags reservadas |
| Sequence | 4 bytes | Contador da mensagem |
| PayloadLength | 4 bytes | Tamanho do payload |
| Payload | variável | Dados específicos da mensagem |

O cabeçalho tem 16 bytes. O payload máximo do frame é 1 MiB, mas no classic Steam P2P o datagrama completo está limitado a 1200 bytes. Com o cabeçalho atual, cabem 1184 bytes de payload por datagrama; snapshots maiores exigem fragmentação.

## Tipos de mensagem

| ID | Mensagem | Estado |
|---:|---|---|
| 1 | Handshake | Implementado |
| 2 | HandshakeAccepted | Implementado |
| 3 | Heartbeat | Implementado |
| 10 | PlayerState | Codec e envio/recepção de pose integrados; teste de dois PCs pendente |
| 11 | ObjectState / EntityState | Codec de estado de entidade implementado; ainda não ligado aos GameObjects |
| 12 | OwnershipRequest | Reservado; regra descrita em World-Sync-Architecture.md |
| 13 | OwnershipGranted | Reservado; regra descrita em World-Sync-Architecture.md |
| 14 | InteractionCommand | Codec implementado; ainda não processado pelo host no plugin |
| 15 | InteractionResult | Codec implementado; ainda não processado pelo host no plugin |
| 20 | VehicleState | Reservado |
| 30 | WorldSnapshot | Reservado; fragmentação ainda não implementada |
| 40 | Chat | Reservado |
| 255 | Disconnect | Reservado |

## Handshake

- Versão do protocolo.
- Função do par (host/cliente).
- Build do jogo.
- Versão do mod.
- Nome de exibição.

Nome do jogador limitado a 64 bytes UTF-8; versão do mod limitada a 32 bytes UTF-8. Os dois lados devem usar protocolo, mod e build compatíveis.

## Heartbeat

Um inteiro de 64 bits com o relógio local do cliente. O plugin envia heartbeat a cada 2 segundos enquanto conectado e usa timeout de 12 segundos. O primeiro heartbeat recebido após o handshake habilita a troca de PlayerState.

## PlayerState — 42 bytes

| Campo | Tamanho | Descrição |
|---|---:|---|
| Position X/Y/Z | 12 bytes | Posição Unity |
| Rotation X/Y/Z/W | 16 bytes | Quaternion |
| Velocity X/Y/Z | 12 bytes | Velocidade estimada |
| Flags | 1 byte | Estado |
| AnimationState | 1 byte | Reservado para expansão |

O plugin 0.2.0-dev amostra a pose da câmera local a cada 100 ms e envia o pacote em Steam P2P não confiável. O lado remoto interpola uma cápsula de depuração sem colisão. Ainda não é um avatar sincronizado.

## EntityState — 62 bytes

| Campo | Tamanho | Descrição |
|---|---:|---|
| EntityId | 8 bytes | ID de sessão atribuído pelo host |
| Revision | 4 bytes | Revisão monotônica do estado |
| AuthoritySteamId | 8 bytes | SteamID do escritor canônico |
| EntityKind | 1 byte | Tipo de entidade |
| Flags | 1 byte | Estado ativo/destruído/velocidade/kinematic/etc. |
| Position X/Y/Z | 12 bytes | Posição Unity |
| Rotation X/Y/Z/W | 16 bytes | Quaternion |
| Velocity X/Y/Z | 12 bytes | Velocidade |

O codec rejeita ID/revisão/autoridade zero, tipo desconhecido, flags reservadas, valores não finitos e quaternion inválido.

`NetworkEntityIdAllocator` forma IDs a partir de um nonce de sessão do host (32 bits altos) e contador monotônico (32 bits baixos). IDs de rede são independentes de `UnityEngine.Object.GetInstanceID()`. Para persistir através de sessões, o jogo ainda precisa de uma chave canônica vinculada à identidade do objeto no save.

`EntityStateStore` aceita apenas o SteamID de autoridade esperado, descarta revisão duplicada/antiga e mantém uma cópia do último estado válido.

## InteractionCommand

Cabeçalho de 24 bytes:
- CommandId (8)
- EntityId (8)
- ExpectedRevision (4)
- ActionCode (2)
- DataLength (2)
- Data (0–96 bytes)

Comandos representam intenção, não estado final. O host deduplica CommandId, verifica alvo, revisão, permissão, alcance e regras do jogo, aplica uma vez e incrementa a revisão.

## InteractionResult

Cabeçalho de 15 bytes:
- CommandId (8)
- ResultCode (1)
- ResultingRevision (4)
- DataLength (2)
- Data canônico (0–96 bytes)

Resultado aceito exige revisão confirmada não-zero. Conflitos de revisão e ausência de autoridade têm códigos distintos.

## Próximas mensagens de gameplay

1. OwnershipRequest/Granted e registro/spawn/despawn de entidades.
2. Snapshot inicial em fragmentos e delta watermark.
3. VehicleState com comandos do motorista e estado canônico do host.
4. Adaptadores reais para objetos do jogo.

A integração de EntityState e InteractionCommand ao loop de jogo ainda não foi feita. O documento `World-Sync-Architecture.md` descreve a arquitetura e critérios para multiplayer completo.
