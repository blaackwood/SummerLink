# Steam integration — prototype 0.1.0

## Design decision

MSC Coop uses the Steamworks.NET types already present in My Summer Car's `Assembly-CSharp-firstpass.dll`. It does not ship a second Steamworks.NET wrapper or a second native `steam_api64.dll`.

The game's `SteamManager` is the owner of the Steam API lifecycle:
- `Awake()` calls `SteamAPI.Init()`.
- `Update()` calls `SteamAPI.RunCallbacks()` while initialized.
- `OnDestroy()` calls `SteamAPI.Shutdown()`.

The mod must not call any of those three lifecycle methods. Instead, it reflects the existing `SteamManager.s_instance` and `m_bInitialized` fields and waits until the game's already-created manager is ready. Reading `SteamManager.Instance` or its `Initialized` property is intentionally avoided because the singleton getter can create an instance when the field is null.

## Prototype session flow

1. Host selects **Create private Steam lobby**.
2. The mod creates a friends-only Steam lobby with a capacity of two.
3. Host selects **Invite a Steam friend**, which opens Steam's invite overlay.
4. Friend accepts the invitation; Steam delivers `GameLobbyJoinRequested_t` to the game and the mod joins the lobby.
5. The mod verifies the game build and protocol metadata before continuing.
6. The guest sends a versioned handshake over Steam P2P.
7. Host accepts a P2P session request only when the remote SteamID belongs to the current lobby.
8. Host validates player role, game build, protocol version and mod version, then sends a handshake acknowledgement.
9. Both peers exchange an unreliable heartbeat every two seconds; a peer is marked timed out after twelve seconds without a heartbeat.

The first reliable handshake is retried at 1.5-second intervals if Steam has not accepted the initial P2P send. The host may send the handshake acknowledgement again if the guest retries.

## Steam callbacks

- `GameLobbyJoinRequested_t`: friend accepted the Steam invite.
- `P2PSessionRequest_t`: validates lobby membership and accepts a session request.
- `P2PSessionConnectFail_t`: updates connection status and logs the failure.
- `LobbyCreated_t`: finishes host lobby setup and publishes protocol/build metadata.
- `LobbyEnter_t`: validates entry result, host ownership, lobby metadata and initiates the guest handshake.

Callbacks are registered through the embedded Steamworks.NET wrapper. The game's own `SteamAPI.RunCallbacks()` dispatches them. The mod disposes its callback and call-result objects when disabled.

## Protocol and packet safety

- Own protocol signature: `MSCP`.
- Protocol version: 1.
- Steam P2P channel: 0.
- Steam packet limit in this prototype: 1,200 bytes.
- Each received packet must come from a member of the current Steam lobby.
- The protocol frame validates signature, protocol version and payload length before decoding.
- Game build ID is currently fixed at `20171487`; the launcher will later validate/update this value on both machines.

## Not implemented yet

This prototype only establishes a private lobby and a P2P handshake. It does **not** yet synchronize the in-game player, remote avatar, carried objects, vehicles, Satsuma, world clock/weather, doors, switches, or save files. Seeing "connected" is not yet equivalent to being able to play the world together.

## Safe test sequence

1. Build the plugin.
2. Install MSCLoader and the two MSC Coop DLLs only after a separate explicit installation step.
3. Verify the mod appears in MSCLoader and the overlay opens.
4. Test one host lobby and one guest account on a second computer.
5. Confirm lobby invite, join callback, P2P session request, handshake and heartbeats in logs.
6. Only after this passes, begin player-state synchronization.
