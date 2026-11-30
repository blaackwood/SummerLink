# MSC Coop — arquitetura de mundo compartilhado

## Objetivo de produto

Os dois jogadores participam da mesma sessão de My Summer Car. O que um jogador altera no mundo deve chegar ao outro e representar o mesmo estado lógico: itens, portas, ferramentas, peças, veículos, NPCs, tempo, clima, trabalhos e progressão.

A rede não elimina a latência física. A experiência deve ser contínua por meio de autoridade clara, atualizações frequentes, interpolação e previsão local, mantendo o mesmo resultado confirmado em ambos os clientes.

## Modelo de autoridade

### Host-authoritative shared world

O host é a autoridade canônica para o estado compartilhado do mundo. Os clientes não publicam diretamente um novo estado canônico de uma porta, ferramenta, peça, objeto ou progresso.

Fluxo de uma interação:
1. Um cliente detecta uma intenção local (pegar, soltar, abrir, fechar, instalar, remover, apertar, usar).
2. Envia um `InteractionCommand` que identifica o alvo, ação, comando único e revisão que o jogador acredita estar alterando.
3. O host autentica o remetente, verifica se a entidade existe, valida distância, estado, autoridade, colisão e revisão.
4. O host aplica a ação uma única vez, atualiza a revisão e produz o estado canônico.
5. O host responde com `InteractionResult` e transmite o novo estado para os dois jogadores.
6. Repetições de comando com o mesmo ID são descartadas; revisões antigas não substituem revisões novas.

O host não deve aceitar simplesmente coordenadas ou flags arbitrárias do cliente como verdade.

### Ownership e física

- O dono de um objeto é a autoridade designada pelo host; não é escolhido livremente pelo cliente.
- Um objeto compartilhado tem um único escritor canônico por vez.
- Para veículos, o motorista envia comandos (direção, acelerador, freio, marcha); o host aplica esses comandos à simulação canônica e replica o estado resultante.
- O passageiro recebe o estado e não tenta simular uma segunda Satsuma independente.
- O host pode conceder leases de autoridade temporários para entidades específicas, mas mudanças de autoridade passam por uma decisão explícita e uma revisão.
- O jogador local pode prever o próprio movimento para responder aos controles; correções do host reconciliam divergências.

## Identidade de entidades

Nunca usar `UnityEngine.Object.GetInstanceID()` ou índice de lista como identidade de rede. Esses valores não são garantidamente iguais entre processos nem estáveis após carregar a cena.

### Entidades estáticas e persistentes

Precisam de uma chave canônica derivada de dados estáveis do jogo: cena, caminho hierárquico normalizado e identidade semântica do prefab/componente. Para itens/peças persistentes, deve haver também uma chave vinculada ao identificador do item no save, se disponível.

O host resolve essa chave para um `NetworkEntityId` na sessão.

### Entidades dinâmicas

O host gera um ID de sessão de 64 bits: nonce da sessão nos 32 bits superiores e contador monotônico nos 32 inferiores. O host envia uma mensagem de spawn contendo esse ID, chave/tipo de prefab e estado inicial. Os clientes criam ou encontram a representação local e registram o mapeamento ID → objeto local.

O ID de sessão é estável durante a sessão; para persistir após fechar o jogo, deve ser remapeado usando a chave persistente do objeto. Não salvar um ID de sessão temporário como identidade de save.

### Revisões

Cada entidade tem um contador de revisão monotônico. O estado de revisão N+1 substitui N; N repetido ou mais antigo é ignorado. O host incrementa a revisão ao confirmar uma mudança. Um comando de interação inclui a revisão esperada para detectar edição concorrente ou estado desatualizado.

## Tráfego em tempo real

Separar tráfego por semântica:

| Categoria | Transporte | Conteúdo |
|---|---|---|
| Movimento frequente | Não confiável, sequenciado | Transform, velocidade, estado transitório |
| Estado de objeto | Não confiável para snapshots frequentes; confiável para transições críticas | ID, revisão, transform e flags |
| Interações | Confiável | Comandos e resultados idempotentes |
| Spawn/despawn/ownership | Confiável | Registro de entidade, autoridade e vida útil |
| Snapshot inicial | Confiável e fragmentado | Estado canônico do mundo ao entrar |
| Heartbeat | Não confiável | Saúde da conexão |

O classic Steam P2P usado pelo protótipo limita cada datagrama a 1200 bytes. O frame atual tem cabeçalho de 16 bytes; portanto, o payload útil máximo por pacote nesse transporte é 1184 bytes. Snapshots maiores precisam ser fragmentados, identificados, ordenados e remontados com timeout e limite de memória.

### Frequência e suavização

- O protótipo atual envia a pose da câmera do jogador a 10 Hz. Isso é apenas o primeiro ensaio, não a frequência final.
- O alvo para movimento de jogador/veículo é experimentar 20–30 amostras por segundo, medindo tráfego, CPU e qualidade percebida.
- O cliente mantém um pequeno buffer temporal de snapshots e interpola entre amostras para não mostrar saltos.
- Previsão local pode ser usada nos controles do próprio jogador e no veículo que ele dirige; o estado canônico do host corrige divergências.
- Transições que não podem ser perdidas (peça instalada, ferramenta pegada, porta trancada) usam eventos confiáveis e revisão, não dependem apenas de snapshots visuais.

## Snapshot e entrada tardia

Ao entrar:
1. completar handshake e validar build/mod/protocolo;
2. receber identificador/época da sessão;
3. receber snapshot fragmentado do mundo com relógio, clima, entidades, estado dos veículos, itens e progressão compartilhada;
4. montar o estado em uma área temporária, checar integridade e aplicar por fases;
5. começar a receber deltas posteriores ao revision watermark do snapshot.

Se uma cena estiver carregando, deltas durante o carregamento precisam ser enfileirados e aplicados depois do snapshot, sem perder mudanças mais recentes. O save local do convidado não deve ser sobrescrito automaticamente. O estado canônico da sessão pertence ao host; persistência e exportação precisam ser controladas e reversíveis.

## Domínios de sincronização

1. Player: root do corpo, orientação, velocidade, estado de movimento, animações, postura, veículo/assento e ações.
2. Objetos: ferramenta/item, posição, rotação, ativo/inativo, em posse, em uso, estado físico e flags específicas.
3. Veículos: identidade, motorista/passageiros, comandos do motorista e estado físico/mecânico.
4. Satsuma: veículo + peças individuais, conexões, parafusos, fluidos, desgaste, motor, temperatura, ignição, painel e combustível.
5. Interações: pegar/soltar, porta/fechadura, gavetas, ferramenta, montar/desmontar, apertar, loja/compra, usar e consumir.
6. Mundo: relógio, clima, NPCs, tráfego, polícia, trabalhos, entregas, dinheiro e progresso.
7. Sessão/save: snapshots, reconexão, desconexão, recuperação e autoridade do host.

Cada domínio precisa de adaptadores que capturem e apliquem estados reais de My Summer Car. Não basta criar objetos visuais genéricos.

## Estado já implementado no projeto

- Protocolo v2 com frame limitado e handshake/heartbeat.
- `PlayerState`: 42 bytes; posição, quaternion, velocidade, flags e byte de animação reservado.
- `EntityState`: 62 bytes; ID de rede, revisão, SteamID da autoridade, tipo, flags, posição, rotação e velocidade.
- `InteractionCommand`: cabeçalho de 24 bytes e até 96 bytes de dados específicos.
- `InteractionResult`: cabeçalho de 15 bytes e até 96 bytes de dados canônicos.
- `NetworkEntityIdAllocator`: IDs por sessão atribuídos pelo host, independentes dos IDs do Unity.
- `EntityStateStore`: cópia imutável dos estados aceitos, valida autoridade e descarta revisões duplicadas/antigas.
- 76 testes de protocolo aprovados.

## Ainda nao implementado

A bridge 0.2.2-dev esta conectada ao UniqueObjectManager para objetos dinamicos do host: publica EntitySpawn/EntityDespawn e envia EntityState para o convidado. O convidado tenta reconciliar por prefab/proximidade ou instancia uma replica cinematica. Isso ainda nao foi validado numa cena de gameplay nem com dois PCs.

Ainda faltam: interacoes do convidado e transferencia de ownership; objetos estaticos; adaptadores PlayMaker para portas, ferramentas e pecas; avatar e animacoes do jogador; simulacao host-authoritative da Satsuma; NPCs/mundo; snapshots, entrada tardia, reconexao e save seguro.
## Plano de implementação

1. Confirmar em gameplay o root real do personagem, câmera, rig e componentes de animação.
2. Criar registry de entidades e adaptador para um único objeto simples (uma porta ou ferramenta) e validar spawn/state/interaction/host authority.
3. Generalizar adaptadores para ferramentas, portas, itens e peças.
4. Implementar o driver command + estado canônico da Satsuma.
5. Expandir para NPCs, empregos, economia, tempo e clima.
6. Implementar snapshot fragmentado, entrada tardia, reconexão, deduplicação e save seguro.
7. Otimizar frequências, interpolação, previsão e correção de estado com métricas de rede.

## Critérios para chamar de multiplayer jogável

- Dois computadores conectam sem divergir de versão.
- Cada jogador vê o outro no transform correto, com animação e estados de assento.
- Uma interação é aplicada exatamente uma vez e aparece igual para os dois.
- Ferramentas, portas e itens mantêm o mesmo estado após alternar quem interage.
- A Satsuma tem um único estado físico/mecânico canônico, inclusive quando o convidado dirige.
- Um convidado que entra atrasado recebe um snapshot coerente e depois recebe deltas.
- Perda de pacotes, reconexão e saída do host não corrompem o save nem deixam entidades duplicadas.

## Componentes My Summer Car â€” static inspection

- Player: MA_PlayerControl.trans (UnityEngine.Transform), MA_PlayerSpawnerControl.Player (UnityEngine.GameObject), MainCamera.target (UnityEngine.Transform).
- MA_PlayerControl.Awake stores this.transform into trans; Update reads/updates this transform. The plugin prefers the component transform.
- Objects: UniqueObjectManager.sceneObjects/prefabs (GameObject[]) and createdObjects (List<GameObject>); array/list indexes are not network identities.
- Vehicles: CarController and CarDynamics expose Rigidbody, drivetrain, axles/wheels, throttle, brake, steering and controller references.
- See Docs/Game-Component-Map.md for the type map. These are candidate integration points, not completed synchronization.

## Prefab lifecycle and runtime bridge

- UniqueObjectManager.InstantiatePrefab(prefabName, position, rotation) resolves a named prefab, instantiates it, and registers the GameObject in createdObjects.
- UniqueObjectManager.DestroyObject(GameObject) is the game-provided destruction path.
- A prefab name identifies the type, not a unique instance. Combine it with a host-assigned EntityId. Never use createdObjects list indexes as IDs.
- MSC Coop 0.2.2 wires the host-to-guest dynamic-object bridge to these methods; runtime validation in a gameplay scene and with two PCs is still pending.

## Dynamic object bridge â€” build 0.2.2-dev

- Host baseline scans UniqueObjectManager.createdObjects and sends up to four EntitySpawn events per scan.
- Each tracked host object receives a host-assigned NetworkEntityId, an initial state and subsequent round-robin EntityState updates.
- Host removal from createdObjects emits reliable EntityDespawn.
- Guest validates sender/authority, matches a local object by prefab key and proximity (1.5 m threshold), or instantiates a local copy.
- Guest rigidbodies are kinematic; the host is the sole physics authority.
- Guest interactions and ownership transfer are not implemented. This code path is not runtime-tested yet.
- The generic bridge excludes any hierarchy containing MA_PlayerControl, MA_PlayerSpawnerControl, CarController or CarDynamics; player and vehicle sync require dedicated adapters.
- The generic bridge excludes hierarchies containing MA_PlayerControl, MA_PlayerSpawnerControl, CarController or CarDynamics; player and vehicle sync require dedicated adapters.