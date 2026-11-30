# MSC Coop — protocolo privado v1

## Estado

Implementado e testado localmente: envelope de transporte, handshake e heartbeat. Ainda não existe transporte de rede nem integração com o processo do jogo.

## Envelope binário

Todos os inteiros usam little-endian.

| Campo | Tamanho | Descrição |
|---|---:|---|
| Magic | 4 bytes | Identifica o protocolo próprio: `MSCP` |
| ProtocolVersion | 2 bytes | Versão do protocolo (atual: 1) |
| MessageType | 1 byte | Tipo da mensagem |
| Flags | 1 byte | Flags reservadas |
| Sequence | 4 bytes | Contador da mensagem |
| PayloadLength | 4 bytes | Tamanho do payload |
| Payload | variável | Dados específicos da mensagem |

O payload máximo aceito é 1 MiB. Mensagens truncadas, assinatura incorreta, versão incompatível e comprimentos inválidos são rejeitados antes da utilização.

## Tipos reservados

- 1 Handshake
- 2 HandshakeAccepted
- 3 Heartbeat
- 10 PlayerState
- 11 ObjectState
- 12 OwnershipRequest
- 13 OwnershipGranted
- 20 VehicleState
- 30 WorldSnapshot
- 40 Chat
- 255 Disconnect

## Handshake

- Versão do protocolo.
- Função do par (host/cliente).
- Build do jogo.
- Versão do mod.
- Nome de exibição.

Nome do jogador limitado a 64 bytes UTF-8; versão do mod limitada a 32 bytes UTF-8. Os dois lados devem rejeitar versões incompatíveis antes de entrar no mundo.

## Heartbeat

Um inteiro de 64 bits com o relógio local do cliente. O transporte adicionará medição de timeout e latência; ainda não está conectado a um socket ou Steam P2P.

## Próximas mensagens de gameplay

1. PlayerState: posição, rotação, flags de animação, estado de assento e ID do objeto carregado.
2. ObjectState: ID estável, posição, rotação, tipo de estado e autoridade.
3. Ownership: solicitação, concessão, revogação e expiração de lease.
4. VehicleState: ID do veículo, comandos de direção, marcha, motor e dados de movimento.
5. WorldSnapshot: relógio, clima, portas, interruptores, veículos e objetos registrados.

Os formatos dessas mensagens só serão fechados depois que a integração com o Unity e as classes do jogo forem validadas.
