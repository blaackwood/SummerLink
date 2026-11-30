using System.Collections.Generic;
using System;
using System.IO;
using System.Reflection;
using System.Globalization;
using MSCLoader;
using Steamworks;
using UnityEngine;
using MscCoop.Protocol;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Private two-player Steam lobby bootstrap for My Summer Car.
    /// This mod uses the Steamworks.NET implementation already loaded by the game.
    /// It deliberately does not call SteamAPI.Init(), RunCallbacks() or Shutdown().
    /// </summary>
    public sealed class MscCoopMod : Mod
    {
        private const string ModVersion = "0.2.16-dev";
        private const int GameBuild = 20171487;
        private const int LobbyCapacity = 5;
        private const int P2PChannel = 0;
        private const int MaxSteamPacket = 1200;
        private const float HeartbeatInterval = 2.0f;
        private const float ConnectionTimeout = 12.0f;
        private const float PlayerStateInterval = 0.1f;
        private const float RemoteCapsuleHalfHeight = 0.9f;

        private const float PlayerRootLookupInterval = 0.5f;

        private const string LobbyProtocolKey = "msc_coop_protocol";
        private const string LobbyBuildKey = "msc_coop_game_build";
        private const string LobbyNameKey = "msc_coop_name";

        public override string ID { get { return "MscCoop"; } }
        public override string Name { get { return "MSC Coop"; } }
        public override string Version { get { return ModVersion; } }
        public override string Author { get { return "Private project"; } }
        public override string Description
        {
            get { return "Private Steam multiplayer prototype for My Summer Car (5-slot lobby). AI-assisted code."; }
            set { }
        }

        private sealed class PeerSession
        {
            public ulong SteamId;
            public string Name;
            public float LastSeen;
            public bool Ready;
            public bool InitialSnapshotSent;
            public bool InitialWorldSnapshotSent;
            public bool InitialVehicleSnapshotSent;
            public bool InitialStaticFsmSnapshotSent;
        }

        private readonly Dictionary<ulong, PeerSession> _peerSessions = new Dictionary<ulong, PeerSession>();
        private readonly Dictionary<ulong, PlayerStatePayload> _remotePlayerStates = new Dictionary<ulong, PlayerStatePayload>();
        private readonly Dictionary<ulong, float> _remotePlayerLastSeen = new Dictionary<ulong, float>();
        private readonly Dictionary<ulong, uint> _remotePlayerSequences = new Dictionary<ulong, uint>();
        private RemotePlayerAvatarManager _avatarManager;
        private float _hostHeartbeatTimer;
        private bool _steamReady;
        private bool _callbacksCreated;
        private bool _showWindow = false;
        private bool _mainMenuOverlayVisible = true;
        private InGameMenu _mainMenu = new InGameMenu();
        private bool _isHost;
        private bool _inLobby;
        private bool _connected;
        private bool _handshakeSent;
        private ulong _lobbyId;
        private ulong _localSteamId;
        private ulong _peerSteamId;
        private string _steamName = "Unknown";
        private string _status = "Waiting for Steam...";
        private string _lastError = String.Empty;
        private string _peerName = String.Empty;
        private float _heartbeatTimer;
        private float _peerLastSeen;
        private float _handshakeRetryTimer;
        private float _playerStateTimer;
        private float _lastLocalSampleTime;
        private bool _hasLocalPositionSample;
        private bool _localCameraAvailable;
        private bool _hasRemotePlayerState;
        private bool _playerSpawnerFieldResolved;
        private FieldInfo _playerSpawnerPlayerField;
        private bool _playerControlTypeResolved;
        private Type _playerControlType;
        private bool _localRootFromPlayerControl;
        private Transform _localPlayerRoot;
        private float _playerRootLookupTimer;
        private bool _playerRootLookupAttempted;
        private byte _remotePlayerStateFlags;
        private string _localPoseSource = "waiting for gameplay player";
        private bool _hasRemotePlayerStateSequence;
        private bool _peerReadyForPlayerState;
        private uint _lastRemotePlayerStateSequence;
        private int _playerStatesSent;
        private int _playerStatesReceived;
        private Camera _localCamera;
        private Vector3 _lastLocalPosition;
        private Vector3 _remoteTargetPosition;
        private Quaternion _remoteTargetRotation = Quaternion.identity;
        private GameObject _remotePlayerProxy;
        private byte _localAnimationState = (byte)PlayerAnimationState.Idle;
        private byte _remoteAnimationState = (byte)PlayerAnimationState.Idle;
        private byte _remoteSkinId;
        private byte _appliedRemoteSkinId = 255;
        private byte _appliedLocalSkinId = 255;
        private float _nextLocalSkinRetryTime;
        private float _nextRemoteSkinRetryTime;
        private Transform _localAppearanceRoot;
        private Animator[] _remoteAvatarAnimators = new Animator[0];
        private Animation[] _remoteAvatarAnimations = new Animation[0];
        private bool _remoteAvatarIsReal;
        private float _nextAvatarCloneAttemptTime;
        private string _remoteAvatarStatus = "waiting for local character model";
        private WorldEntityBridge _worldEntityBridge;
        private SatsumaSyncBridge _satsumaSyncBridge;
        private StaticFsmSyncBridge _staticFsmSyncBridge;
        private LauncherBridge _launcherBridge;
        private SummerLinkTransport _summerLinkTransport;
        private SummerLinkFeatureSync _summerLinkFeatureSync;
        private bool _ownLauncherRequested;
        private bool _wantsSummerLinkRuntime;
        private bool _usingSummerLinkRuntime;
        private float _summerLinkRefreshTimer;
        private byte _lastSentSummerLinkSkin = 255;
        private readonly Dictionary<ulong, byte> _summerLinkSkins = new Dictionary<ulong, byte>();
        private readonly Dictionary<ulong, byte> _summerLinkAppliedSkins = new Dictionary<ulong, byte>();
        private readonly Dictionary<ulong, float> _summerLinkSkinRetry = new Dictionary<ulong, float>();
        private readonly HashSet<ulong> _summerLinkMembers = new HashSet<ulong>();
        private string _pendingSummerLinkCommand = String.Empty;
        private string _summerLinkCommandStatus = String.Empty;
        private float _launcherStatusTimer;
        private GUIStyle _vehiclePromptStyle;
        private Rect _window = new Rect(18f, 18f, 390f, 390f);

        private Callback<GameLobbyJoinRequested_t> _joinRequested;
        private Callback<P2PSessionRequest_t> _sessionRequest;
        private Callback<P2PSessionConnectFail_t> _sessionFailed;
        private CallResult<LobbyCreated_t> _createLobbyResult;
        private CallResult<LobbyEnter_t> _joinLobbyResult;

        public override void ModSetup()
        {
            Debug.Log("[MSC Coop] MODSETUP_0216_UNIFIED_SETUP | version=0.2.16-dev | protocol=6 | launcher-menu=true");

            _worldEntityBridge = new WorldEntityBridge(SendWorldEntityFrame, SendFrameToPeer);
            _avatarManager = new RemotePlayerAvatarManager();
            _satsumaSyncBridge = new SatsumaSyncBridge(SendWorldEntityFrame, SendFrameToPeer);
            _staticFsmSyncBridge = new StaticFsmSyncBridge(SendWorldEntityFrame, SendFrameToPeer, _worldEntityBridge);
            try
            {
                _launcherBridge = new LauncherBridge();
                Debug.Log("[MSC Coop] Launcher IPC ready.");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Launcher IPC unavailable: " + ex.Message);
            }
            _summerLinkTransport = new SummerLinkTransport(HandleSummerLinkTransportEvent);
            _summerLinkFeatureSync = new SummerLinkFeatureSync(SendSummerLinkFeatureFrame);
            _ownLauncherRequested = ConsumeLauncherLaunchFlag();
            bool runtimeAvailable = _summerLinkTransport.HasRuntime;
            _wantsSummerLinkRuntime = _ownLauncherRequested && runtimeAvailable;
            if (!_ownLauncherRequested)
            {
                Debug.Log("[MSC Coop] Inicie pelo SummerLink Launcher para ativar o multiplayer; a inicializacao direta do jogo permanece inativa.");
                return;
            }
            if (!_wantsSummerLinkRuntime)
            {
                Debug.LogError("[MSC Coop] O SummerLink solicitou o multiplayer, mas o componente necessario esta ausente ou incompleto.");
                return;
            }
            _mainMenuOverlayVisible = true;
            SummerLinkMenuGuiFilter.SetActive(true, true);

            SetupFunction(Setup.OnMenuLoad, OnMenuLoad);
            SetupFunction(Setup.OnGUI, OnGUI);
            SetupFunction(Setup.Update, OnUpdate);
            SetupFunction(Setup.OnModDisabled, OnModDisabled);
            SetupFunction(Setup.OnModEnabled, OnModEnabled);
        }

        /// <summary>
        /// The launcher drops launch.flag right before opening the game through Steam.
        /// A fresh flag (under 10 minutes old) turns the co-op menu on; it is consumed so
        /// a later direct launch from Steam stays completely vanilla.
        /// </summary>
        private static bool ConsumeLauncherLaunchFlag()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string flag = System.IO.Path.Combine(System.IO.Path.Combine(local, "MSC-Coop"), "launch.flag");
                if (!System.IO.File.Exists(flag)) return false;
                DateTime written = System.IO.File.GetLastWriteTimeUtc(flag);
                try { System.IO.File.Delete(flag); } catch { }
                double ageMinutes = (DateTime.UtcNow - written).TotalMinutes;
                return ageMinutes >= -1.0 && ageMinutes <= 10.0;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Launch flag check failed: " + ex.Message);
                return false;
            }
        }

        private void OnModEnabled()
        {
            if (_summerLinkTransport != null && _summerLinkTransport.IsSessionActive)
            {
                UpdateSummerLinkSession();
                return;
            }
            if (_wantsSummerLinkRuntime)
            {
                _mainMenuOverlayVisible = String.Equals(Application.loadedLevelName, "MainMenu", StringComparison.OrdinalIgnoreCase);
                return;
            }
            EnsureSteamReady();
        }
        private void OnMenuLoad()
        {
            _mainMenuOverlayVisible = true;
            if (!_wantsSummerLinkRuntime && !_usingSummerLinkRuntime)
                EnsureSteamReady();
        }

        private void EnsureSteamReady()
        {
            if (_steamReady)
            {
                return;
            }

            try
            {
                // My Summer Car owns SteamAPI.Init/RunCallbacks/Shutdown.
                // Wait until the game's own SteamManager reports initialization.
                if (!IsGameSteamReady())
                {
                    _status = "Waiting for the game's SteamManager...";
                    return;
                }

                CSteamID local = SteamUser.GetSteamID();
                if (!local.IsValid())
                {
                    _status = "SteamManager is ready, but no valid Steam user is available.";
                    return;
                }

                _localSteamId = local.m_SteamID;
                _steamName = SteamFriends.GetPersonaName();
                _steamReady = true;

                if (!_callbacksCreated)
                {
                    RegisterSteamCallbacks();
                }

                _status = "Steam connected as " + _steamName;
                Debug.Log("[MSC Coop] Using the game's Steam session. ID: " + _localSteamId);
            }
            catch (Exception ex)
            {
                _steamReady = false;
                _lastError = ex.Message;
                _status = "Could not attach to the game's Steam session.";
                ModConsole.Error("[MSC Coop] Steam session: " + ex);
            }
        }
        private bool IsGameSteamReady()
        {
            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    if (assemblies[i].GetName().Name != "Assembly-CSharp")
                    {
                        continue;
                    }

                    Type managerType = assemblies[i].GetType("SteamManager", false);
                    if (managerType == null)
                    {
                        return false;
                    }

                    BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
                    // Read the already-created singleton field directly.
                    // Do not access SteamManager.Instance: its getter can create a new manager.
                    FieldInfo instanceField = managerType.GetField("s_instance", flags);
                    FieldInfo initializedField = managerType.GetField("m_bInitialized", flags);
                    if (instanceField == null || initializedField == null)
                    {
                        return false;
                    }

                    object manager = instanceField.GetValue(null);
                    if (manager == null)
                    {
                        return false;
                    }

                    object initialized = initializedField.GetValue(manager);
                    return initialized is bool && (bool)initialized;
                }
            }
            catch (Exception ex)
            {
                _lastError = "SteamManager reflection check: " + ex.Message;
            }

            return false;
        }
        private void RegisterSteamCallbacks()
        {
            // The game owns SteamAPI and its callback pump. We only register listeners.
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnGameLobbyJoinRequested);
            _sessionRequest = Callback<P2PSessionRequest_t>.Create(OnP2PSessionRequest);
            _sessionFailed = Callback<P2PSessionConnectFail_t>.Create(OnP2PSessionFailed);

            _createLobbyResult = CallResult<LobbyCreated_t>.Create(OnLobbyCreated);
            _joinLobbyResult = CallResult<LobbyEnter_t>.Create(OnLobbyEntered);
            _callbacksCreated = true;
        }

        private void OnUpdate()
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                _showWindow = !_showWindow;
            }
            if (Input.GetMouseButtonDown(0) && _connected && !_isHost && IsGameplayScene())
            {
                if (_usingSummerLinkRuntime && _summerLinkTransport != null)
                    _summerLinkTransport.TryRequestLookedAtRigidbodyOwnership();
                else if (_worldEntityBridge != null)
                    _worldEntityBridge.TryAcquireLookedAtObjectOwnership();
            }
            if (Input.GetKeyDown(KeyCode.F9) && _connected && !_isHost && !_usingSummerLinkRuntime && _worldEntityBridge != null)
            {
                if (!_worldEntityBridge.TryToggleLookedAtObjectOwnership())
                    _status = "Aim at a shared object within reach to request or release control."; 
            }
            if (Input.GetKeyDown(KeyCode.F7))
            {
                _mainMenuOverlayVisible = !_mainMenuOverlayVisible;
            }

            if (_summerLinkTransport != null && _summerLinkTransport.IsSessionActive)
            {
                if (IsGameplayScene())
                    BoatPassengerExitFix.Update();
                UpdateSummerLinkSession();
                return;
            }
            if (_usingSummerLinkRuntime)
                EndSummerLinkSession();
            if (_wantsSummerLinkRuntime)
            {
                UpdateSummerLinkLauncherBridge();
                if (String.IsNullOrEmpty(_summerLinkCommandStatus))
                    _status = _summerLinkTransport != null && _summerLinkTransport.IsLobbySubsystemReady
                        ? "Multiplayer pronto. Crie ou entre em uma sala pelo launcher."
                        : "Carregando o sistema multiplayer...";
                return;
            }

            EnsureSteamReady();

            if (!_steamReady)
            {
                return;
            }

            try
            {
                if (_launcherBridge != null)
                {
                    _launcherBridge.Poll(Time.deltaTime, HandleLauncherCommand);
                    _launcherStatusTimer += Time.deltaTime;
                    if (_launcherStatusTimer >= 0.5f)
                    {
                        _launcherStatusTimer = 0f;
                        PublishLauncherStatus();
                    }
                }
                ReceiveSteamPackets();

                // Retry the first reliable handshake until Steam P2P is established.
                // A P2P packet can fail while the peer session is still being accepted.
                if (_inLobby && !_isHost && !_connected && !_handshakeSent)
                {
                    _handshakeRetryTimer += Time.deltaTime;
                    if (_handshakeRetryTimer >= 1.5f)
                    {
                        _handshakeRetryTimer = 0f;
                        SendHandshake();
                    }
                }

                if (_isHost && _inLobby)
                {
                    UpdateHostPeerSessions(Time.deltaTime);
                }
                else if (_connected && _peerSteamId != 0)
                {
                    _heartbeatTimer += Time.deltaTime;
                    if (_heartbeatTimer >= HeartbeatInterval)
                    {
                        _heartbeatTimer = 0f;
                        SendHeartbeat();
                    }
                    if (Time.realtimeSinceStartup - _peerLastSeen > ConnectionTimeout)
                    {
                        _connected = false;
                        ResetPlayerSynchronization();
                        _status = "Steam P2P heartbeat timed out.";
                        ModConsole.Warning("[MSC Coop] Host timed out.");
                    }
                }
                if (!String.Equals(Application.loadedLevelName, "MainMenu", StringComparison.OrdinalIgnoreCase))
                {
                    _mainMenuOverlayVisible = true;
                }

                UpdatePlayerSynchronization();
                if (_satsumaSyncBridge != null)
                    _satsumaSyncBridge.Update(Time.deltaTime, _isHost, _connected && _peerReadyForPlayerState, _localPlayerRoot);
                if (_worldEntityBridge != null)
                {
                    _worldEntityBridge.Update(
                        _connected && _peerReadyForPlayerState,
                        _isHost,
                        _localSteamId,
                        _isHost ? 0UL : _peerSteamId,
                        Application.loadedLevelName,
                        Time.deltaTime);
                }
                if (_staticFsmSyncBridge != null)
                    _staticFsmSyncBridge.Update(_isHost, _connected && _peerReadyForPlayerState, Application.loadedLevelName, Time.deltaTime);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                ModConsole.Error("[MSC Coop] Network update: " + ex);
            }
        }

        private void HandleLauncherCommand(string command)
        {
            if (String.Equals(command, "CREATE_LOBBY", StringComparison.OrdinalIgnoreCase))
            {
                CreateLobby();
                return;
            }
            if (String.Equals(command, "INVITE_FRIEND", StringComparison.OrdinalIgnoreCase))
            {
                InviteFriend();
                return;
            }
            if (String.Equals(command, "OPEN_FRIENDS", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(command, "JOIN_FRIEND", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    SteamFriends.ActivateGameOverlay("friends");
                    _status = "Steam friends list opened.";
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    _status = "Could not open Steam friends.";
                }
                return;
            }
            if (String.Equals(command, "LEAVE_LOBBY", StringComparison.OrdinalIgnoreCase))
            {
                LeaveLobby();
                return;
            }
            if (String.Equals(command, "TOGGLE_PANEL", StringComparison.OrdinalIgnoreCase))
            {
                _showWindow = !_showWindow;
                return;
            }
            if (command.StartsWith("JOIN_LOBBY|", StringComparison.OrdinalIgnoreCase))
            {
                string rawId = command.Substring("JOIN_LOBBY|".Length).Trim();
                ulong lobbyId;
                if (UInt64.TryParse(rawId, NumberStyles.None, CultureInfo.InvariantCulture, out lobbyId) && lobbyId != 0)
                {
                    JoinLobby(new CSteamID(lobbyId));
                }
                else
                {
                    _lastError = "Launcher supplied an invalid lobby ID.";
                    _status = "Could not join: invalid lobby ID.";
                }
                return;
            }

            _lastError = "Unknown launcher command: " + command;
            ModConsole.Warning("[MSC Coop] Ignored unknown launcher command.");
        }

        private void PublishLauncherStatus()
        {
            if (_launcherBridge == null) return;
            string role = _inLobby ? (_isHost ? "Host" : "Guest") : "None";
            string lobby = _inLobby ? _lobbyId.ToString(CultureInfo.InvariantCulture) : String.Empty;
            _launcherBridge.PublishStatus(
                _status,
                _steamReady ? _steamName : "Steam not ready",
                lobby,
                role,
                _peerName,
                _connected,
                _lastError);
        }
        private bool IsGameplayScene()
        {
            string sceneName = Application.loadedLevelName;
            return !String.IsNullOrEmpty(sceneName) &&
                !String.Equals(sceneName, "MainMenu", StringComparison.OrdinalIgnoreCase);
        }

        private Camera FindLocalPlayerCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.enabled && main.gameObject.activeInHierarchy)
            {
                return main;
            }

            GameObject namedCamera = GameObject.Find("MainCamera");
            if (namedCamera != null)
            {
                Camera component = namedCamera.GetComponent<Camera>();
                if (component != null && component.enabled)
                {
                    return component;
                }
            }

            return null;
        }

        private Type GetPlayerControlType()
        {
            if (_playerControlTypeResolved)
            {
                return _playerControlType;
            }

            _playerControlTypeResolved = true;
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                if (assemblies[i].GetName().Name == "Assembly-CSharp")
                {
                    _playerControlType = assemblies[i].GetType("MA_PlayerControl", false);
                    return _playerControlType;
                }
            }

            return null;
        }

        private FieldInfo GetPlayerSpawnerPlayerField()
        {
            if (_playerSpawnerFieldResolved)
            {
                return _playerSpawnerPlayerField;
            }

            _playerSpawnerFieldResolved = true;
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                if (assemblies[i].GetName().Name != "Assembly-CSharp")
                {
                    continue;
                }

                Type spawnerType = assemblies[i].GetType("MA_PlayerSpawnerControl", false);
                if (spawnerType == null)
                {
                    return null;
                }

                BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                _playerSpawnerPlayerField = spawnerType.GetField("Player", flags);
                if (_playerSpawnerPlayerField == null)
                {
                    _lastError = "MA_PlayerSpawnerControl was found, but its Player field was not.";
                }
                return _playerSpawnerPlayerField;
            }

            return null;
        }

        private Transform FindLocalPlayerRoot()
        {
            try
            {
                Camera camera = FindLocalPlayerCamera();

                // MA_PlayerControl.Awake assigns its "trans" field from this.transform.
                // Prefer that controller's own Transform over a camera or generic spawner object.
                Type playerControlType = GetPlayerControlType();
                if (playerControlType != null)
                {
                    UnityEngine.Object[] controllers = UnityEngine.Object.FindObjectsOfType(playerControlType);
                    Transform bestControllerRoot = null;
                    float bestControllerDistanceSquared = Single.MaxValue;

                    for (int i = 0; i < controllers.Length; i++)
                    {
                        Component playerController = controllers[i] as Component;
                        if (playerController == null || !playerController.gameObject.activeInHierarchy)
                        {
                            continue;
                        }

                        Transform candidate = playerController.transform;
                        if (candidate == null)
                        {
                            continue;
                        }

                        float distanceSquared = 0f;
                        if (camera != null)
                        {
                            bool cameraBelongsToPlayer =
                                camera.transform == candidate || camera.transform.IsChildOf(candidate);
                            distanceSquared = (camera.transform.position - candidate.position).sqrMagnitude;
                            if (!cameraBelongsToPlayer && distanceSquared > 64f)
                            {
                                continue;
                            }
                        }

                        if (bestControllerRoot == null || distanceSquared < bestControllerDistanceSquared)
                        {
                            bestControllerRoot = candidate;
                            bestControllerDistanceSquared = distanceSquared;
                        }
                    }

                    if (bestControllerRoot != null)
                    {
                        _localRootFromPlayerControl = true;
                        return bestControllerRoot;
                    }
                }

                _localRootFromPlayerControl = false;
                FieldInfo playerField = GetPlayerSpawnerPlayerField();
                if (playerField == null || playerField.DeclaringType == null)
                {
                    return null;
                }

                UnityEngine.Object[] spawners = UnityEngine.Object.FindObjectsOfType(playerField.DeclaringType);
                Transform best = null;
                float bestDistanceSquared = Single.MaxValue;

                for (int i = 0; i < spawners.Length; i++)
                {
                    Component spawner = spawners[i] as Component;
                    if (spawner == null)
                    {
                        continue;
                    }

                    GameObject playerObject = playerField.GetValue(spawner) as GameObject;
                    if (playerObject == null || !playerObject.activeInHierarchy)
                    {
                        continue;
                    }

                    Transform candidate = playerObject.transform;
                    if (candidate == null)
                    {
                        continue;
                    }

                    float distanceSquared = 0f;
                    if (camera != null)
                    {
                        bool cameraBelongsToPlayer =
                            camera.transform == candidate || camera.transform.IsChildOf(candidate);
                        distanceSquared = (camera.transform.position - candidate.position).sqrMagnitude;

                        // Avoid accidentally selecting a different character or scene object.
                        // A detached camera is accepted only when it is still close to the spawner's player.
                        if (!cameraBelongsToPlayer && distanceSquared > 64f)
                        {
                            continue;
                        }
                    }

                    if (best == null || distanceSquared < bestDistanceSquared)
                    {
                        best = candidate;
                        bestDistanceSquared = distanceSquared;
                    }
                }

                return best;
            }
            catch (Exception ex)
            {
                _lastError = "Player root lookup: " + ex.Message;
                return null;
            }
        }

        private void RefreshLocalPlayerRoot()
        {
            _playerRootLookupTimer += Time.deltaTime;

            // Throttle both successful and unsuccessful lookups. Without this guard,
            // a missing player object would trigger a full scene scan at every sample.
            if (_playerRootLookupAttempted && _playerRootLookupTimer < PlayerRootLookupInterval)
            {
                return;
            }

            _playerRootLookupTimer = 0f;
            _playerRootLookupAttempted = true;

            bool rootInvalid = _localPlayerRoot == null ||
                _localPlayerRoot.gameObject == null ||
                !_localPlayerRoot.gameObject.activeInHierarchy;

            if (rootInvalid)
            {
                _localPlayerRoot = FindLocalPlayerRoot();
            }
        }
        private void UpdatePlayerSynchronization()
        {
            if (!_connected || !_peerReadyForPlayerState)
            {
                _localCameraAvailable = false;
                _localPoseSource = "waiting for a connected lobby peer";
                if (_avatarManager != null) _avatarManager.Clear();
                _remotePlayerStates.Clear();
                _remotePlayerLastSeen.Clear();
                return;
            }
            if (!IsGameplayScene())
            {
                _localCameraAvailable = false;
                _localPlayerRoot = null;
                _localRootFromPlayerControl = false;
                _playerRootLookupTimer = 0f;
                _playerRootLookupAttempted = false;
                _localPoseSource = "waiting for gameplay";
                _hasLocalPositionSample = false;
                if (_avatarManager != null) _avatarManager.Clear();
                _remotePlayerStates.Clear();
                _remotePlayerLastSeen.Clear();
                return;
            }

            _playerStateTimer += Time.deltaTime;
            if (_playerStateTimer >= PlayerStateInterval)
            {
                _playerStateTimer = 0f;
                _localCamera = FindLocalPlayerCamera();
                _localCameraAvailable = _localCamera != null;
                RefreshLocalPlayerRoot();
                if (_localPlayerRoot != null || _localCameraAvailable)
                    SendLocalPlayerState();
                else
                    _localPoseSource = "waiting for player root/camera";
            }
            if (_avatarManager != null)
                _avatarManager.Update(_localPlayerRoot, _remotePlayerStates,
                    _remotePlayerLastSeen, _localSteamId, Time.deltaTime);
        }
        private void SendLocalPlayerState()
        {
            if (!_connected || !_peerReadyForPlayerState || (!_isHost && _peerSteamId == 0))
                return;

            bool usingPlayerRoot = _localPlayerRoot != null;
            Transform poseTransform = usingPlayerRoot
                ? _localPlayerRoot : (_localCamera != null ? _localCamera.transform : null);
            if (poseTransform == null)
            {
                _localPoseSource = "waiting for player root/camera";
                return;
            }

            _localPoseSource = usingPlayerRoot
                ? (_localRootFromPlayerControl ? "MA_PlayerControl root" : "spawner Player root")
                : "camera fallback";
            Vector3 position = poseTransform.position;
            Quaternion rotation = poseTransform.rotation;
            Vector3 velocity = Vector3.zero;
            float now = Time.realtimeSinceStartup;
            if (_hasLocalPositionSample)
            {
                float elapsed = now - _lastLocalSampleTime;
                if (elapsed > 0.001f && elapsed < 1.0f)
                {
                    velocity = (position - _lastLocalPosition) / elapsed;
                    if (velocity.magnitude > 500.0f) velocity = Vector3.zero;
                }
            }
            _lastLocalPosition = position;
            _lastLocalSampleTime = now;
            _hasLocalPositionSample = true;

            PlayerStatePayload payload = new PlayerStatePayload();
            payload.PlayerSteamId = _localSteamId;
            payload.PositionX = position.x;
            payload.PositionY = position.y;
            payload.PositionZ = position.z;
            payload.RotationX = rotation.x;
            payload.RotationY = rotation.y;
            payload.RotationZ = rotation.z;
            payload.RotationW = rotation.w;
            payload.VelocityX = velocity.x;
            payload.VelocityY = velocity.y;
            payload.VelocityZ = velocity.z;
            payload.Flags = usingPlayerRoot
                ? (byte)PlayerStateFlags.HasPlayerRootPose
                : (byte)PlayerStateFlags.HasCameraPose;
            float planarSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            if (planarSpeed < 0.15f)
                _localAnimationState = (byte)PlayerAnimationState.Idle;
            else if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) || planarSpeed > 2.8f)
                _localAnimationState = (byte)PlayerAnimationState.Running;
            else
                _localAnimationState = (byte)PlayerAnimationState.Walking;
            payload.AnimationState = _localAnimationState;
            payload.SkinId = GetSelectedSkinId();
            ApplyLocalPlayerSkin(payload.SkinId);

            byte[] data = ProtocolMessages.EncodePlayerState(payload);
            bool sent = _isHost
                ? BroadcastFrame(MessageType.PlayerState, data, EP2PSend.k_EP2PSendUnreliable, 0)
                : SendFrame(_peerSteamId, MessageType.PlayerState, data, EP2PSend.k_EP2PSendUnreliable);
            if (sent) _playerStatesSent++;
        }
        private byte GetSelectedSkinId()
        {
            string key = _launcherBridge != null ? _launcherBridge.SelectedSkin : "classic";
            switch ((key ?? "classic").ToLowerInvariant())
            {
                case "mechanic": return 1;
                case "rally": return 2;
                case "casual": return 3;
                case "dark": return 4;
                default: return 0;
            }
        }

        private void ApplyLocalPlayerSkin(byte skinId)
        {
            if (_localPlayerRoot == null || _localPlayerRoot.gameObject == null) return;
            if (_localAppearanceRoot == _localPlayerRoot && _appliedLocalSkinId == skinId) return;
            if (_localAppearanceRoot == _localPlayerRoot &&
                Time.realtimeSinceStartup < _nextLocalSkinRetryTime) return;

            int changed = PlayerAppearance.Apply(_localPlayerRoot.gameObject, skinId);
            _localAppearanceRoot = _localPlayerRoot;
            if (changed > 0)
            {
                _appliedLocalSkinId = skinId;
                _nextLocalSkinRetryTime = 0f;
                Debug.Log("[MSC Coop] Local player skin " + skinId + " applied to " + changed + " clothing materials.");
            }
            else
            {
                _appliedLocalSkinId = 255;
                _nextLocalSkinRetryTime = Time.realtimeSinceStartup + 1.0f;
            }
        }
        private void UpdateRemotePlayerProxy()
        {
            if (!_hasRemotePlayerState)
                return;

            if (_remotePlayerProxy == null)
            {
                _remotePlayerProxy = CreateRemoteAvatarFromLocalModel();
                if (_remotePlayerProxy == null)
                    _remotePlayerProxy = CreateRemoteDebugCapsule();
            }
            else if (!_remoteAvatarIsReal && _localPlayerRoot != null &&
                Time.realtimeSinceStartup >= _nextAvatarCloneAttemptTime)
            {
                _nextAvatarCloneAttemptTime = Time.realtimeSinceStartup + 2.0f;
                GameObject upgraded = CreateRemoteAvatarFromLocalModel();
                if (upgraded != null)
                {
                    UnityEngine.Object.Destroy(_remotePlayerProxy);
                    _remotePlayerProxy = upgraded;
                }
            }

            if (_remotePlayerProxy == null)
                return;

            Vector3 targetPosition = _remoteAvatarIsReal
                ? _remoteTargetPosition
                : GetRemoteProxyCenterPosition();
            Quaternion targetRotation = Quaternion.Euler(0f, _remoteTargetRotation.eulerAngles.y, 0f);
            float positionBlend = Mathf.Clamp01(Time.deltaTime * 12.0f);
            float rotationBlend = Mathf.Clamp01(Time.deltaTime * 10.0f);

            _remotePlayerProxy.transform.position = Vector3.Lerp(
                _remotePlayerProxy.transform.position, targetPosition, positionBlend);
            _remotePlayerProxy.transform.rotation = Quaternion.Slerp(
                _remotePlayerProxy.transform.rotation, targetRotation, rotationBlend);

            if (_remoteAvatarIsReal && (_appliedRemoteSkinId != _remoteSkinId ||
                Time.realtimeSinceStartup >= _nextRemoteSkinRetryTime))
            {
                int changed = PlayerAppearance.Apply(_remotePlayerProxy, _remoteSkinId);
                if (changed > 0)
                {
                    _appliedRemoteSkinId = _remoteSkinId;
                    _nextRemoteSkinRetryTime = Single.MaxValue;
                    _remoteAvatarStatus = "remote model skin " + _remoteSkinId + " applied to " + changed + " clothing materials";
                }
                else
                {
                    _appliedRemoteSkinId = 255;
                    _nextRemoteSkinRetryTime = Time.realtimeSinceStartup + 1.0f;
                    _remoteAvatarStatus = "remote model waiting for clothing materials";
                }
            }            if (_remoteAvatarIsReal)
                ApplyRemoteAvatarAnimation();
        }

        private GameObject CreateRemoteAvatarFromLocalModel()
        {
            if (_localPlayerRoot == null || _localPlayerRoot.gameObject == null)
            {
                _remoteAvatarStatus = "local player root not found; using debug capsule";
                return null;
            }

            Renderer[] sourceRenderers = _localPlayerRoot.GetComponentsInChildren<Renderer>(true);
            int sourceMeshRenderers = 0;
            for (int i = 0; i < sourceRenderers.Length; i++)
            {
                if (sourceRenderers[i] is MeshRenderer || sourceRenderers[i] is SkinnedMeshRenderer)
                    sourceMeshRenderers++;
            }

            if (sourceMeshRenderers == 0)
            {
                _remoteAvatarStatus = "player root has no mesh renderers; using debug capsule";
                return null;
            }

            GameObject holder = new GameObject("MSC_COOP_REMOTE_AVATAR");
            holder.SetActive(false);
            try
            {
                GameObject clone = UnityEngine.Object.Instantiate(
                    _localPlayerRoot.gameObject,
                    _remoteTargetPosition,
                    Quaternion.Euler(0f, _remoteTargetRotation.eulerAngles.y, 0f)) as GameObject;
                if (clone == null)
                {
                    UnityEngine.Object.Destroy(holder);
                    _remoteAvatarStatus = "could not clone player visual; using debug capsule";
                    return null;
                }

                clone.SetActive(false);
                clone.transform.SetParent(holder.transform, false);
                clone.name = "RemoteCharacterVisual";
                clone.transform.localPosition = Vector3.zero;
                clone.transform.localRotation = Quaternion.identity;
                clone.transform.localScale = _localPlayerRoot.localScale;

                MonoBehaviour[] scripts = clone.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < scripts.Length; i++)
                {
                    if (scripts[i] != null)
                        scripts[i].enabled = false;
                }

                Camera[] cameras = clone.GetComponentsInChildren<Camera>(true);
                for (int i = 0; i < cameras.Length; i++)
                    if (cameras[i] != null) cameras[i].enabled = false;

                AudioListener[] listeners = clone.GetComponentsInChildren<AudioListener>(true);
                for (int i = 0; i < listeners.Length; i++)
                    if (listeners[i] != null) listeners[i].enabled = false;

                AudioSource[] audioSources = clone.GetComponentsInChildren<AudioSource>(true);
                for (int i = 0; i < audioSources.Length; i++)
                    if (audioSources[i] != null) audioSources[i].enabled = false;

                Collider[] colliders = clone.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++)
                    if (colliders[i] != null) colliders[i].enabled = false;

                CharacterController[] characterControllers =
                    clone.GetComponentsInChildren<CharacterController>(true);
                for (int i = 0; i < characterControllers.Length; i++)
                    if (characterControllers[i] != null) characterControllers[i].enabled = false;

                Rigidbody[] bodies = clone.GetComponentsInChildren<Rigidbody>(true);
                for (int i = 0; i < bodies.Length; i++)
                {
                    if (bodies[i] == null) continue;
                    bodies[i].isKinematic = true;
                    bodies[i].useGravity = false;
                    bodies[i].detectCollisions = false;
                }

                Renderer[] renderers = clone.GetComponentsInChildren<Renderer>(true);
                int meshRendererCount = 0;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == null) continue;
                    if (renderers[i] is MeshRenderer || renderers[i] is SkinnedMeshRenderer)
                    {
                        renderers[i].enabled = true;
                        meshRendererCount++;
                    }
                }

                if (meshRendererCount == 0)
                {
                    UnityEngine.Object.Destroy(holder);
                    _remoteAvatarStatus = "cloned hierarchy has no renderable mesh; using debug capsule";
                    return null;
                }

                _remoteAvatarAnimators = clone.GetComponentsInChildren<Animator>(true);
                _remoteAvatarAnimations = clone.GetComponentsInChildren<Animation>(true);
                for (int i = 0; i < _remoteAvatarAnimators.Length; i++)
                {
                    if (_remoteAvatarAnimators[i] == null) continue;
                    _remoteAvatarAnimators[i].applyRootMotion = false;
                    _remoteAvatarAnimators[i].cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }

                clone.SetActive(true);
                SetAvatarLayerRecursively(holder.transform, 0);
                holder.transform.position = _remoteTargetPosition;
                holder.transform.rotation = Quaternion.Euler(0f, _remoteTargetRotation.eulerAngles.y, 0f);
                holder.SetActive(true);

                _remoteAvatarIsReal = true;
                _remoteAvatarStatus = "cloned player mesh: " + meshRendererCount +
                    " renderers, " + _remoteAvatarAnimators.Length + " animators, " +
                    _remoteAvatarAnimations.Length + " legacy animation components";
                Debug.Log("[MSC Coop] Remote avatar visual cloned from local player hierarchy. " + _remoteAvatarStatus);
                return holder;
            }
            catch (Exception ex)
            {
                UnityEngine.Object.Destroy(holder);
                _remoteAvatarIsReal = false;
                _remoteAvatarStatus = "avatar clone failed: " + ex.Message;
                Debug.LogWarning("[MSC Coop] " + _remoteAvatarStatus);
                return null;
            }
        }

        private GameObject CreateRemoteDebugCapsule()
        {
            _remoteAvatarIsReal = false;
            _remoteAvatarAnimators = new Animator[0];
            _remoteAvatarAnimations = new Animation[0];

            GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            capsule.name = "MSC_COOP_REMOTE_PLAYER_DEBUG";
            Collider collider = capsule.GetComponent<Collider>();
            if (collider != null) collider.enabled = false;

            Renderer renderer = capsule.GetComponent<Renderer>();
            if (renderer != null)
                renderer.material.color = new Color(0.1f, 0.8f, 1.0f, 1.0f);

            capsule.transform.localScale = new Vector3(0.45f, RemoteCapsuleHalfHeight, 0.45f);
            capsule.transform.position = GetRemoteProxyCenterPosition();
            capsule.transform.rotation = Quaternion.Euler(0f, _remoteTargetRotation.eulerAngles.y, 0f);
            Debug.Log("[MSC Coop] Remote avatar fallback: " + _remoteAvatarStatus);
            return capsule;
        }

        private void SetAvatarLayerRecursively(Transform root, int layer)
        {
            if (root == null) return;
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
                SetAvatarLayerRecursively(root.GetChild(i), layer);
        }

        private void ApplyRemoteAvatarAnimation()
        {
            float speed = _remoteAnimationState == (byte)PlayerAnimationState.Running
                ? 2.0f
                : (_remoteAnimationState == (byte)PlayerAnimationState.Walking ? 1.0f : 0.0f);
            string desired = _remoteAnimationState == (byte)PlayerAnimationState.Running
                ? "run"
                : (_remoteAnimationState == (byte)PlayerAnimationState.Walking ? "walk" : "idle");
            bool animatorDriven = false;

            for (int i = 0; i < _remoteAvatarAnimators.Length; i++)
            {
                Animator animator = _remoteAvatarAnimators[i];
                if (animator == null || !animator.enabled) continue;
                AnimatorControllerParameter[] parameters = animator.parameters;
                for (int p = 0; p < parameters.Length; p++)
                {
                    AnimatorControllerParameter parameter = parameters[p];
                    string name = parameter.name.ToLowerInvariant();
                    if (parameter.type == AnimatorControllerParameterType.Float &&
                        (name == "speed" || name == "movespeed" || name == "movement" || name == "velocity"))
                    {
                        animator.SetFloat(parameter.name, speed);
                        animatorDriven = true;
                    }
                    else if (parameter.type == AnimatorControllerParameterType.Bool)
                    {
                        if (name == "iswalking" || name == "walking" || name == "walk")
                        {
                            animator.SetBool(parameter.name, _remoteAnimationState == (byte)PlayerAnimationState.Walking);
                            animatorDriven = true;
                        }
                        else if (name == "isrunning" || name == "running" || name == "run" || name == "sprinting")
                        {
                            animator.SetBool(parameter.name, _remoteAnimationState == (byte)PlayerAnimationState.Running);
                            animatorDriven = true;
                        }
                        else if (name == "ismoving" || name == "moving")
                        {
                            animator.SetBool(parameter.name, _remoteAnimationState != (byte)PlayerAnimationState.Idle);
                            animatorDriven = true;
                        }
                        else if (name == "isidle" || name == "idle")
                        {
                            animator.SetBool(parameter.name, _remoteAnimationState == (byte)PlayerAnimationState.Idle);
                            animatorDriven = true;
                        }
                    }
                    else if (parameter.type == AnimatorControllerParameterType.Int &&
                        (name == "movementstate" || name == "animstate"))
                    {
                        animator.SetInteger(parameter.name, _remoteAnimationState);
                        animatorDriven = true;
                    }
                }

                if (!animatorDriven && animator.runtimeAnimatorController != null)
                {
                    int stateHash = Animator.StringToHash("Base Layer." + desired);
                    if (animator.HasState(0, stateHash))
                    {
                        animator.CrossFade(stateHash, 0.12f);
                        animatorDriven = true;
                    }
                }
            }

            if (animatorDriven) return;

            for (int i = 0; i < _remoteAvatarAnimations.Length; i++)
            {
                Animation animation = _remoteAvatarAnimations[i];
                if (animation == null) continue;
                string match = null;
                foreach (AnimationState state in animation)
                {
                    if (state != null && state.name.IndexOf(desired, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        match = state.name;
                        break;
                    }
                }
                if (!String.IsNullOrEmpty(match) && !animation.IsPlaying(match))
                    animation.CrossFade(match, 0.12f);
            }
        }
        private Vector3 GetRemoteProxyCenterPosition()
        {
            bool remoteHasRootPose =
                (_remotePlayerStateFlags & (byte)PlayerStateFlags.HasPlayerRootPose) != 0;
            return remoteHasRootPose
                ? _remoteTargetPosition + Vector3.up * RemoteCapsuleHalfHeight
                : _remoteTargetPosition + Vector3.down * RemoteCapsuleHalfHeight;
        }

        private void DestroyRemotePlayerProxy()
        {
            if (_remotePlayerProxy != null)
            {
                UnityEngine.Object.Destroy(_remotePlayerProxy);
                _remotePlayerProxy = null;
                _remoteAvatarIsReal = false;
                _appliedRemoteSkinId = 255;
                _remoteAvatarAnimators = new Animator[0];
                _remoteAvatarAnimations = new Animation[0];
            }

            if (_avatarManager != null) _avatarManager.Clear();
            _remotePlayerStates.Clear();
            _remotePlayerLastSeen.Clear();
            // Hide the visual proxy without changing transport readiness.
            _hasRemotePlayerState = false;
            _remotePlayerStateFlags = 0;
            _hasLocalPositionSample = false;
            _playerStateTimer = 0f;
        }

        private void ResetPlayerSynchronization()
        {
            if (_satsumaSyncBridge != null) _satsumaSyncBridge.Disconnect();
            DestroyRemotePlayerProxy();
            if (_worldEntityBridge != null)
            {
                _worldEntityBridge.Disconnect();
            }
            _hasRemotePlayerStateSequence = false;
            _peerReadyForPlayerState = false;
            _lastRemotePlayerStateSequence = 0;
            _playerStatesSent = 0;
            _playerStatesReceived = 0;
        }
        private bool IsNewerSequence(uint candidate, uint previous)
        {
            return unchecked((int)(candidate - previous)) > 0;
        }
        private void OnGUI()
        {
            bool mainMenuScene = String.Equals(Application.loadedLevelName, "MainMenu", StringComparison.OrdinalIgnoreCase);
            bool drawCoopMenu = mainMenuScene && _mainMenuOverlayVisible && !_showWindow && _mainMenu != null;
            bool summerLinkActive = _wantsSummerLinkRuntime || _usingSummerLinkRuntime;
            bool allowOwnMenuUi = drawCoopMenu && summerLinkActive;
            SummerLinkMenuGuiFilter.SetActive(summerLinkActive, drawCoopMenu);
            SummerLinkSceneBrandingHider.Apply(summerLinkActive);
            OriginalMenuHider.Apply(drawCoopMenu);

            if (allowOwnMenuUi) SummerLinkMenuGuiFilter.BeginSummerLinkUi();
            try
            {
                if (drawCoopMenu)
                {
                    if (summerLinkActive)
                    {
                        string lobbyCode = _summerLinkTransport != null ? _summerLinkTransport.GetCurrentLobbyCode() : String.Empty;
                        _mainMenu.DrawSummerLink(
                            _inLobby, _connected, lobbyCode, _summerLinkCommandStatus,
                            _launcherBridge != null ? _launcherBridge.SelectedSkin : "classic",
                            ShowOriginalGameMenu,
                            delegate { HandleSummerLinkLauncherCommand("CREATE_SUMMERLINK_LOBBY"); },
                            delegate(string code) { HandleSummerLinkLauncherCommand("JOIN_SUMMERLINK|" + code); },
                            QuitGame);
                    }
                    else
                    {
                        _mainMenu.Draw(
                            _steamReady, _steamName, _status, _inLobby, _isHost, _connected,
                            _peerName, _lobbyId, _launcherBridge != null ? _launcherBridge.SelectedSkin : "classic",
                            _lastError, CreateLobby, OpenSteamFriends, OpenPublicLobbies,
                            InviteFriend, LeaveLobby, SelectPlayerSkin, ShowOriginalGameMenu, QuitGame);
                    }
                }

                SummerLinkBrandingOverlay.Draw(summerLinkActive);

                if (_satsumaSyncBridge != null && !String.IsNullOrEmpty(_satsumaSyncBridge.DriverPrompt))
                {
                    if (_vehiclePromptStyle == null)
                    {
                        _vehiclePromptStyle = new GUIStyle(GUI.skin.label);
                        _vehiclePromptStyle.fontSize = 15;
                        _vehiclePromptStyle.fontStyle = FontStyle.Bold;
                        _vehiclePromptStyle.alignment = TextAnchor.MiddleCenter;
                        _vehiclePromptStyle.normal.textColor = Color.white;
                    }
                    GUI.Label(new Rect(0f, Screen.height * 0.82f, Screen.width, 32f),
                        _satsumaSyncBridge.DriverPrompt, _vehiclePromptStyle);
                }
                if (_showWindow)
                {
                    _window = GUI.Window(5167501, _window, DrawWindow, "MSC Coop  |  Diagnostics");
                }
            }
            finally
            {
                if (allowOwnMenuUi) SummerLinkMenuGuiFilter.EndSummerLinkUi();
            }
        }
        private void OpenSteamFriends()
        {
            if (!_steamReady)
            {
                _status = "Steam is not ready yet.";
                return;
            }

            try
            {
                SteamFriends.ActivateGameOverlay("friends");
                _status = "Steam friends list opened. Accept your friend's invite.";
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                _status = "Could not open Steam friends.";
            }
        }

        private void OpenPublicLobbies()
        {
            if (!_steamReady)
            {
                _status = "Steam is not ready yet.";
                return;
            }

            _status = "Public lobby browser is being connected to Steam discovery.";
        }

        private void SelectPlayerSkin(string skin)
        {
            if (_launcherBridge == null)
            {
                _status = "Player profile storage is unavailable.";
                return;
            }

            if (_launcherBridge.SetSelectedSkin(skin))
            {
                _status = "Saved player profile: " + skin + ". It will be applied to the in-game player and sent to your teammate.";
                ApplyLocalPlayerSkin(GetSelectedSkinId());
            }
            else
            {
                _status = "Could not save selected player skin.";
            }
        }

        private void ShowOriginalGameMenu()
        {
            _mainMenuOverlayVisible = false;
            _status = "Original My Summer Car menu is visible. Choose Continue or New Game.";
        }

        private void QuitGame()
        {
            Application.Quit();
        }
        private void DrawWindow(int windowId)
        {
            GUILayout.BeginVertical();

            GUILayout.Label("Account: " + (_steamReady ? _steamName : "Steam not ready"));
            GUILayout.Label("Status: " + _status);

            if (_inLobby)
            {
                GUILayout.Label("Lobby: " + _lobbyId);
                GUILayout.Label("Role: " + (_isHost ? "Host" : "Guest"));
            }

            if (_connected)
            {
                GUILayout.Label("Connected to: " + _peerName);
                GUILayout.Label("Player samples sent / received: " + _playerStatesSent + " / " + _playerStatesReceived);
                GUILayout.Label("Local pose source: " + _localPoseSource);
                GUILayout.Label(_hasRemotePlayerState ? "Remote pose: receiving" : "Remote pose: waiting");
                GUILayout.Label("Remote avatar: " + _remoteAvatarStatus);
                GUILayout.Label("Remote animation state: " + _remoteAnimationState);
                if (_worldEntityBridge != null)
                {
                    GUILayout.Label("Shared objects: host " + _worldEntityBridge.HostEntityCount +
                        " / remote " + _worldEntityBridge.RemoteEntityCount);
                    GUILayout.Label("World sync: " + _worldEntityBridge.Status);
                    if (!String.IsNullOrEmpty(_worldEntityBridge.LastError))
                    {
                        GUILayout.Label("World sync detail: " + _worldEntityBridge.LastError);
                    }
                }
            }

            GUILayout.Space(6f);
            GUI.enabled = _steamReady && !_inLobby;
            if (GUILayout.Button("Create private Steam lobby (up to 5 members)", GUILayout.Height(28f)))
            {
                CreateLobby();
            }
            GUI.enabled = _steamReady && _inLobby && _isHost;
            if (GUILayout.Button("Invite a Steam friend", GUILayout.Height(28f)))
            {
                InviteFriend();
            }
            GUI.enabled = _inLobby;
            if (GUILayout.Button("Leave lobby", GUILayout.Height(24f)))
            {
                LeaveLobby();
            }
            GUI.enabled = true;

            if (!String.IsNullOrEmpty(_lastError))
            {
                GUILayout.Label("Last error: " + _lastError);
            }

            if (_launcherBridge != null) GUILayout.Label("Launcher skin profile: " + _launcherBridge.SelectedSkin);
            GUILayout.Label("F8: show/hide diagnostics");
            GUILayout.Label("F7: show/hide multiplayer menu");
            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 22f));
        }

        private void CreateLobby()
        {
            if (!_steamReady || _inLobby)
            {
                return;
            }

            try
            {
                _status = "Creating friends-only Steam lobby...";
                SteamAPICall_t call = SteamMatchmaking.CreateLobby(
                    ELobbyType.k_ELobbyTypeFriendsOnly,
                    LobbyCapacity);
                _createLobbyResult.Set(call, null);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                _status = "Could not create Steam lobby.";
                ModConsole.Error("[MSC Coop] CreateLobby: " + ex);
            }
        }

        private void OnLobbyCreated(LobbyCreated_t result, bool ioFailure)
        {
            if (_staticFsmSyncBridge != null) _staticFsmSyncBridge.ResetSession();
            if (ioFailure || result.m_eResult != EResult.k_EResultOK)
            {
                _status = "Steam lobby creation failed: " + (ioFailure ? "I/O failure" : result.m_eResult.ToString());
                ModConsole.Error("[MSC Coop] " + _status);
                return;
            }


            _peerSessions.Clear();
            _remotePlayerStates.Clear();
            _remotePlayerLastSeen.Clear();
            _remotePlayerSequences.Clear();
            if (_avatarManager != null) _avatarManager.Clear();
            _lobbyId = result.m_ulSteamIDLobby;
            _inLobby = _lobbyId != 0;
            _isHost = true;
            _peerSteamId = 0;
            _connected = false;
            _peerReadyForPlayerState = false;
            _hostHeartbeatTimer = 0f;
            _handshakeSent = false;

            CSteamID lobby = new CSteamID(_lobbyId);
            SteamMatchmaking.SetLobbyData(lobby, LobbyProtocolKey, FrameCodec.CurrentProtocolVersion.ToString());
            SteamMatchmaking.SetLobbyData(lobby, LobbyBuildKey, GameBuild.ToString());
            SteamMatchmaking.SetLobbyData(lobby, LobbyNameKey, "MSC Coop - " + _steamName);
            SteamMatchmaking.SetLobbyJoinable(lobby, true);

            _status = "Friends-only lobby created (up to 5 members). Invite your friends.";
            ModConsole.Print("[MSC Coop] Created Steam lobby " + _lobbyId);
        }

        private void InviteFriend()
        {
            if (!_steamReady || !_inLobby || !_isHost)
            {
                return;
            }

            try
            {
                SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(_lobbyId));
                _status = "Steam invite window opened.";
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                _status = "Could not open the Steam invite dialog.";
                ModConsole.Error("[MSC Coop] Invite dialog: " + ex);
            }
        }

        private void OnGameLobbyJoinRequested(GameLobbyJoinRequested_t request)
        {
            try
            {
                JoinLobby(request.m_steamIDLobby);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                _status = "Could not join the invited lobby.";
                ModConsole.Error("[MSC Coop] Join requested: " + ex);
            }
        }

        private void JoinLobby(CSteamID lobby)
        {
            if (!_steamReady || !lobby.IsValid())
            {
                return;
            }

            if (_inLobby && _lobbyId == lobby.m_SteamID)
            {
                return;
            }

            if (_inLobby)
            {
                LeaveLobby();
            }

            _status = "Joining Steam lobby " + lobby.m_SteamID + "...";
            SteamAPICall_t call = SteamMatchmaking.JoinLobby(lobby);
            _joinLobbyResult.Set(call, null);
        }

        private void OnLobbyEntered(LobbyEnter_t result, bool ioFailure)
        {
            if (_staticFsmSyncBridge != null) _staticFsmSyncBridge.ResetSession();
            if (ioFailure)
            {
                _status = "Steam lobby join failed: I/O failure.";
                ModConsole.Error("[MSC Coop] " + _status);
                return;
            }

            if (result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                _status = "Steam rejected lobby entry: " + result.m_EChatRoomEnterResponse;
                ModConsole.Error("[MSC Coop] " + _status);
                return;
            }


            _peerSessions.Clear();
            _remotePlayerStates.Clear();
            _remotePlayerLastSeen.Clear();
            _remotePlayerSequences.Clear();
            if (_avatarManager != null) _avatarManager.Clear();
            _lobbyId = result.m_ulSteamIDLobby;
            _inLobby = _lobbyId != 0;
            CSteamID lobby = new CSteamID(_lobbyId);
            ulong owner = SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID;
            _isHost = owner == _localSteamId;
            _peerSteamId = _isHost ? 0 : owner;
            _connected = false;
            _peerReadyForPlayerState = false;
            _hostHeartbeatTimer = 0f;
            _handshakeSent = false;
            _peerName = String.Empty;

            string hostProtocol = SteamMatchmaking.GetLobbyData(lobby, LobbyProtocolKey);
            string hostBuild = SteamMatchmaking.GetLobbyData(lobby, LobbyBuildKey);
            if (!String.IsNullOrEmpty(hostProtocol) &&
                hostProtocol != FrameCodec.CurrentProtocolVersion.ToString())
            {
                _status = "Lobby protocol mismatch. Update the mod on both computers.";
                LeaveLobby();
                return;
            }

            if (!String.IsNullOrEmpty(hostBuild) && hostBuild != GameBuild.ToString())
            {
                _status = "Game build mismatch. Both players need the same build.";
                LeaveLobby();
                return;
            }

            _status = _isHost
                ? "Lobby ready (up to 5 members). Invite your friends."
                : "Joined host lobby. Starting Steam P2P handshake...";

            if (!_isHost)
            {
                SendHandshake();
            }
        }

        private bool IsLobbyMember(ulong steamId)
        {
            if (!_inLobby || steamId == 0)
            {
                return false;
            }

            CSteamID lobby = new CSteamID(_lobbyId);
            int count = SteamMatchmaking.GetNumLobbyMembers(lobby);
            for (int i = 0; i < count; i++)
            {
                if (SteamMatchmaking.GetLobbyMemberByIndex(lobby, i).m_SteamID == steamId)
                {
                    return true;
                }
            }

            return false;
        }

        private void OnP2PSessionRequest(P2PSessionRequest_t request)
        {
            ulong remoteId = request.m_steamIDRemote.m_SteamID;
            if (!IsLobbyMember(remoteId))
            {
                ModConsole.Warning("[MSC Coop] Rejected a P2P request from a Steam user outside this lobby.");
                return;
            }

            bool accepted = SteamNetworking.AcceptP2PSessionWithUser(request.m_steamIDRemote);
            if (accepted)
            {
                ModConsole.Print("[MSC Coop] Accepted Steam P2P session from " + remoteId);
            }
            else
            {
                ModConsole.Warning("[MSC Coop] Steam did not accept the P2P session from " + remoteId);
            }
        }

        private void OnP2PSessionFailed(P2PSessionConnectFail_t failure)
        {
            ulong remoteId = failure.m_steamIDRemote.m_SteamID;
            _lastError = "P2P connection failed with " + remoteId + ": " + failure.m_eP2PSessionError;
            if (_isHost)
            {
                RemovePeerSession(remoteId);
                _status = "A lobby member disconnected.";
            }
            else if (remoteId == _peerSteamId)
            {
                _connected = false;
                ResetPlayerSynchronization();
                _status = "Steam P2P connection failed.";
            }
            ModConsole.Error("[MSC Coop] " + _lastError);
        }
        private void SendHandshake()
        {
            if (_handshakeSent || !_inLobby || _peerSteamId == 0)
            {
                return;
            }

            HandshakePayload payload = new HandshakePayload();
            payload.ProtocolVersion = FrameCodec.CurrentProtocolVersion;
            payload.Role = _isHost ? (byte)1 : (byte)0;
            payload.GameBuild = GameBuild;
            payload.ModVersion = ModVersion;
            payload.PlayerName = _steamName;

            bool sent = SendFrame(_peerSteamId, MessageType.Handshake, ProtocolMessages.EncodeHandshake(payload), EP2PSend.k_EP2PSendReliable);
            if (sent)
            {
                _handshakeSent = true;
                _status = "Steam P2P handshake sent.";
            }
            else
            {
                _status = "Waiting for Steam P2P session; retrying handshake...";
            }
        }

        private void SendHeartbeat()
        {
            if (_peerSteamId == 0 || !_connected)
            {
                return;
            }

            SendFrame(
                _peerSteamId,
                MessageType.Heartbeat,
                ProtocolMessages.EncodeHeartbeat(DateTime.UtcNow.Ticks),
                EP2PSend.k_EP2PSendUnreliable);
        }

        private bool SendWorldEntityFrame(MessageType type, byte[] payload, EP2PSend sendMode)
        {
            if (_usingSummerLinkRuntime && type == MessageType.SceneFsmEvent)
                return SendSummerLinkSceneFsmFrame(0UL, payload);
            if (!_connected) return false;
            if (_isHost)
                return BroadcastFrame(type, payload, sendMode, 0);
            if (!_peerReadyForPlayerState || _peerSteamId == 0) return false;
            return SendFrame(_peerSteamId, type, payload, sendMode);
        }

        private bool SendFrameToPeer(ulong peerId, MessageType type, byte[] payload, EP2PSend sendMode)
        {
            if (_usingSummerLinkRuntime && type == MessageType.SceneFsmEvent)
                return SendSummerLinkSceneFsmFrame(peerId, payload);
            return SendFrame(peerId, type, payload, sendMode);
        }

        private bool BroadcastFrame(MessageType type, byte[] payload, EP2PSend sendMode, ulong excludedPeerId)
        {
            if (!_isHost || payload == null || _peerSessions.Count == 0) return false;
            bool anySent = false;
            foreach (KeyValuePair<ulong, PeerSession> pair in _peerSessions)
            {
                PeerSession peer = pair.Value;
                if (peer == null || !peer.Ready || pair.Key == excludedPeerId) continue;
                if (!peer.InitialSnapshotSent) continue;
                if (type == MessageType.SceneFsmEvent && !peer.InitialStaticFsmSnapshotSent) continue;
                if (SendFrame(pair.Key, type, payload, sendMode)) anySent = true;
            }
            return anySent;
        }

        private void RefreshHostPeerAggregate()
        {
            if (!_isHost) return;
            bool any = false;
            bool ready = false;
            List<string> names = new List<string>();
            foreach (KeyValuePair<ulong, PeerSession> pair in _peerSessions)
            {
                PeerSession peer = pair.Value;
                if (peer == null) continue;
                any = true;
                if (peer.Ready) ready = true;
                if (!String.IsNullOrEmpty(peer.Name)) names.Add(peer.Name);
            }
            _connected = any;
            _peerReadyForPlayerState = ready;
            _peerName = String.Join(", ", names.ToArray());
        }

        private void RemovePeerSession(ulong steamId)
        {
            PeerSession peer;
            if (!_peerSessions.TryGetValue(steamId, out peer)) return;
            _peerSessions.Remove(steamId);
            _remotePlayerStates.Remove(steamId);
            _remotePlayerSequences.Remove(steamId);
            _remotePlayerLastSeen.Remove(steamId);
            if (_avatarManager != null) _avatarManager.Remove(steamId);
            if (_worldEntityBridge != null) _worldEntityBridge.DisconnectPeer(steamId);
            if (_satsumaSyncBridge != null) _satsumaSyncBridge.DisconnectPeer(steamId);
            if (_staticFsmSyncBridge != null) _staticFsmSyncBridge.DisconnectPeer(steamId);
            try { SteamNetworking.CloseP2PSessionWithUser(new CSteamID(steamId)); } catch { }
            RefreshHostPeerAggregate();
        }

        private void UpdateHostPeerSessions(float deltaTime)
        {
            if (!_isHost || !_inLobby) return;
            float now = Time.realtimeSinceStartup;
            List<ulong> stale = new List<ulong>();
            foreach (KeyValuePair<ulong, PeerSession> pair in _peerSessions)
            {
                PeerSession peer = pair.Value;
                if (peer != null && peer.Ready && IsGameplayScene())
                {
                    if (!peer.InitialWorldSnapshotSent && _worldEntityBridge != null)
                        peer.InitialWorldSnapshotSent = _worldEntityBridge.SendSnapshotToPeer(pair.Key);
                    else if (_worldEntityBridge == null)
                        peer.InitialWorldSnapshotSent = true;

                    if (!peer.InitialVehicleSnapshotSent && _satsumaSyncBridge != null)
                        peer.InitialVehicleSnapshotSent = _satsumaSyncBridge.SendFullSnapshotToPeer(pair.Key, SendFrameToPeer);
                    else if (_satsumaSyncBridge == null)
                        peer.InitialVehicleSnapshotSent = true;

                    if (!peer.InitialStaticFsmSnapshotSent && _staticFsmSyncBridge != null &&
                        (_worldEntityBridge == null || _worldEntityBridge.SessionActive))
                        peer.InitialStaticFsmSnapshotSent = _staticFsmSyncBridge.SendSnapshotToPeer(pair.Key);
                    else if (_staticFsmSyncBridge == null)
                        peer.InitialStaticFsmSnapshotSent = true;

                    peer.InitialSnapshotSent = peer.InitialWorldSnapshotSent &&
                        peer.InitialVehicleSnapshotSent && peer.InitialStaticFsmSnapshotSent;
                }
                if (peer == null || !IsLobbyMember(pair.Key) || now - peer.LastSeen > ConnectionTimeout)
                    stale.Add(pair.Key);
            }
            for (int i = 0; i < stale.Count; i++) RemovePeerSession(stale[i]);

            _hostHeartbeatTimer += deltaTime;
            if (_hostHeartbeatTimer >= HeartbeatInterval)
            {
                _hostHeartbeatTimer = 0f;
                byte[] heartbeat = ProtocolMessages.EncodeHeartbeat(DateTime.UtcNow.Ticks);
                foreach (KeyValuePair<ulong, PeerSession> pair in _peerSessions)
                    if (pair.Value != null && pair.Value.Ready)
                        SendFrame(pair.Key, MessageType.Heartbeat, heartbeat, EP2PSend.k_EP2PSendUnreliable);
            }
            RefreshHostPeerAggregate();
        }
        private bool SendFrame(ulong peerId, MessageType type, byte[] payload, EP2PSend sendMode)
        {
            if (peerId == 0 || payload == null)
            {
                return false;
            }

            ProtocolFrame frame = new ProtocolFrame();
            frame.ProtocolVersion = FrameCodec.CurrentProtocolVersion;
            frame.MessageType = (byte)type;
            frame.Flags = 0;
            frame.Sequence = ++_outgoingSequence;
            frame.Payload = payload;

            MemoryStream memory = new MemoryStream();
            FrameCodec.WriteFrame(memory, frame);
            byte[] data = memory.ToArray();
            if (data.Length > MaxSteamPacket)
            {
                throw new InvalidDataException("MSC Coop packet exceeded Steam's classic P2P datagram limit.");
            }

            bool sent = SteamNetworking.SendP2PPacket(
                new CSteamID(peerId),
                data,
                (uint)data.Length,
                sendMode,
                P2PChannel);

            if (!sent)
            {
                _status = "Steam refused a P2P packet. Waiting for the session to open...";
            }

            return sent;
        }

        private uint _outgoingSequence;

        private void ReceiveSteamPackets()
        {
            if (!_inLobby)
            {
                return;
            }

            // Bound per-frame processing so a burst cannot stall the game loop.
            for (int i = 0; i < 16; i++)
            {
                uint available;
                if (!SteamNetworking.IsP2PPacketAvailable(out available, P2PChannel))
                {
                    return;
                }

                byte[] buffer = new byte[MaxSteamPacket];
                uint read;
                CSteamID remote;
                if (!SteamNetworking.ReadP2PPacket(
                    buffer,
                    (uint)buffer.Length,
                    out read,
                    out remote,
                    P2PChannel))
                {
                    return;
                }

                ulong peerId = remote.m_SteamID;
                if (!IsLobbyMember(peerId))
                {
                    continue;
                }

                if (read == 0 || read > MaxSteamPacket)
                {
                    continue;
                }

                using (MemoryStream memory = new MemoryStream(buffer, 0, (int)read, false))
                {
                    ProtocolFrame frame;
                    try
                    {
                        if (FrameCodec.TryReadFrame(memory, out frame))
                        {
                            ProcessFrame(peerId, frame);
                        }
                    }
                    catch (Exception ex)
                    {
                        _lastError = "Rejected malformed packet: " + ex.Message;
                    }
                }
            }
        }

        private void ProcessFrame(ulong peerId, ProtocolFrame frame)
        {
            if (frame.ProtocolVersion != FrameCodec.CurrentProtocolVersion)
            {
                _status = "Received a packet using an unsupported protocol version.";
                return;
            }
            if (!IsLobbyMember(peerId) || peerId == _localSteamId) return;
            if (!_isHost && _peerSteamId != 0 && peerId != _peerSteamId) return;

            if (frame.MessageType == (byte)MessageType.Handshake)
            {
                HandshakePayload payload = ProtocolMessages.DecodeHandshake(frame.Payload);
                byte expectedRole = _isHost ? (byte)0 : (byte)1;
                if (payload.ProtocolVersion != FrameCodec.CurrentProtocolVersion ||
                    payload.GameBuild != GameBuild || payload.ModVersion != ModVersion ||
                    payload.Role != expectedRole)
                {
                    _status = "Peer handshake mismatch. Both players must use the same build.";
                    return;
                }
                if (_isHost)
                {
                    PeerSession session;
                    if (!_peerSessions.TryGetValue(peerId, out session))
                    {
                        if (_peerSessions.Count >= LobbyCapacity - 1)
                        {
                            _lastError = "Lobby full: four remote peers maximum.";
                            return;
                        }
                        session = new PeerSession();
                        session.SteamId = peerId;
                        _peerSessions.Add(peerId, session);
                    }
                    session.Name = payload.PlayerName;
                    session.LastSeen = Time.realtimeSinceStartup;
                    session.Ready = false;
                    session.InitialSnapshotSent = false;
                    session.InitialWorldSnapshotSent = false;
                    session.InitialVehicleSnapshotSent = false;
                    session.InitialStaticFsmSnapshotSent = false;
                    SendFrame(peerId, MessageType.HandshakeAccepted, new byte[0], EP2PSend.k_EP2PSendReliable);
                    _connected = true;
                    _status = "Steam P2P handshake accepted: " + session.Name + ".";
                    ModConsole.Print("[MSC Coop] Peer joined: " + session.Name + " (" + peerId + ")");
                    RefreshHostPeerAggregate();
                }
                return;
            }

            if (frame.MessageType == (byte)MessageType.HandshakeAccepted && !_isHost && peerId == _peerSteamId)
            {
                _connected = true;
                _peerLastSeen = Time.realtimeSinceStartup;
                _status = "Steam P2P connected to " + _peerName + ".";
                return;
            }

            if (frame.MessageType == (byte)MessageType.Heartbeat)
            {
                ProtocolMessages.DecodeHeartbeat(frame.Payload);
                if (_isHost)
                {
                    PeerSession session;
                    if (!_peerSessions.TryGetValue(peerId, out session)) return;
                    session.LastSeen = Time.realtimeSinceStartup;
                    session.Ready = true;
                    RefreshHostPeerAggregate();
                }
                else if (peerId == _peerSteamId)
                {
                    _peerLastSeen = Time.realtimeSinceStartup;
                    _peerReadyForPlayerState = true;
                }
                return;
            }

            if (frame.MessageType == (byte)MessageType.PlayerState)
            {
                PlayerStatePayload state = ProtocolMessages.DecodePlayerState(frame.Payload);
                if (_isHost)
                {
                    PeerSession session;
                    if (!_peerSessions.TryGetValue(peerId, out session) || !session.Ready ||
                        state.PlayerSteamId != peerId) return;
                    session.LastSeen = Time.realtimeSinceStartup;
                    _remotePlayerStates[peerId] = state;
                    _remotePlayerLastSeen[peerId] = Time.realtimeSinceStartup;
                    _playerStatesReceived++;
                    BroadcastFrame(MessageType.PlayerState, frame.Payload, EP2PSend.k_EP2PSendUnreliable, peerId);
                }
                else
                {
                    if (peerId != _peerSteamId || !_connected || !_peerReadyForPlayerState ||
                        state.PlayerSteamId == _localSteamId || !IsLobbyMember(state.PlayerSteamId))
                        return;
                    uint previousPlayerSequence;
                    if (_remotePlayerSequences.TryGetValue(state.PlayerSteamId, out previousPlayerSequence) &&
                        !IsNewerSequence(frame.Sequence, previousPlayerSequence)) return;
                    _remotePlayerSequences[state.PlayerSteamId] = frame.Sequence;
                    _remotePlayerStates[state.PlayerSteamId] = state;
                    _remotePlayerLastSeen[state.PlayerSteamId] = Time.realtimeSinceStartup;
                    _playerStatesReceived++;
                    _peerLastSeen = Time.realtimeSinceStartup;
                }
                return;
            }

            if (_isHost)
            {
                PeerSession source;
                if (!_peerSessions.TryGetValue(peerId, out source) || !source.Ready) return;
                if (_satsumaSyncBridge != null && frame.MessageType == (byte)MessageType.VehicleInput)
                {
                    if (_satsumaSyncBridge.ReceiveVehicleInput(peerId, frame.Payload, true, peerId))
                        source.LastSeen = Time.realtimeSinceStartup;
                    return;
                }
                if (_staticFsmSyncBridge != null && frame.MessageType == (byte)MessageType.SceneFsmEvent)
                {
                    if (_staticFsmSyncBridge.ReceiveEvent(peerId, frame.Payload, true, peerId))
                    {
                        byte[] relay = _staticFsmSyncBridge.ReissueForRelay(frame.Payload);
                        BroadcastFrame(MessageType.SceneFsmEvent, relay, EP2PSend.k_EP2PSendReliable, peerId);
                        source.LastSeen = Time.realtimeSinceStartup;
                    }
                    return;
                }                if (_satsumaSyncBridge != null && frame.MessageType == (byte)MessageType.VehicleFsmEvent)
                {
                    if (_satsumaSyncBridge.ReceiveVehicleFsmEvent(peerId, frame.Payload, peerId))
                    {
                        byte[] relay = _satsumaSyncBridge.ReissueVehicleFsmEventForRelay(frame.Payload);
                        BroadcastFrame(MessageType.VehicleFsmEvent, relay, EP2PSend.k_EP2PSendReliable, peerId);
                        source.LastSeen = Time.realtimeSinceStartup;
                    }
                    return;
                }
                if (_worldEntityBridge != null)
                {
                    if (frame.MessageType == (byte)MessageType.EntityState)
                    {
                        if (_worldEntityBridge.ReceiveState(peerId, frame.Payload, true, peerId))
                        {
                            BroadcastFrame(MessageType.EntityState, frame.Payload, EP2PSend.k_EP2PSendUnreliable, peerId);
                            source.LastSeen = Time.realtimeSinceStartup;
                        }
                        return;
                    }
                    if (frame.MessageType == (byte)MessageType.InteractionCommand)
                    {
                        if (_worldEntityBridge.ReceiveInteractionCommand(peerId, frame.Payload, true, peerId))
                            source.LastSeen = Time.realtimeSinceStartup;
                        return;
                    }
                    if (frame.MessageType == (byte)MessageType.EntityFsmEvent)
                    {
                        if (_worldEntityBridge.ReceiveEntityFsmEvent(peerId, frame.Payload, true, peerId))
                        {
                            byte[] relay = _worldEntityBridge.ReissueEntityFsmEventForRelay(frame.Payload);
                            BroadcastFrame(MessageType.EntityFsmEvent, relay, EP2PSend.k_EP2PSendReliable, peerId);
                            source.LastSeen = Time.realtimeSinceStartup;
                        }
                        return;
                    }
                }
                return;
            }

            if (!_connected || !_peerReadyForPlayerState || peerId != _peerSteamId) return;
            if (_staticFsmSyncBridge != null && frame.MessageType == (byte)MessageType.SceneFsmEvent)
            {
                _staticFsmSyncBridge.ReceiveEvent(peerId, frame.Payload, false, _peerSteamId);
                return;
            }            if (_satsumaSyncBridge != null)
            {
                if (frame.MessageType == (byte)MessageType.VehicleState)
                {
                    _satsumaSyncBridge.ReceiveVehicleState(peerId, frame.Payload, _peerSteamId);
                    return;
                }
                if (frame.MessageType == (byte)MessageType.VehiclePartState)
                {
                    _satsumaSyncBridge.ReceiveVehiclePartState(peerId, frame.Payload, _peerSteamId);
                    return;
                }
                if (frame.MessageType == (byte)MessageType.VehicleFsmEvent)
                {
                    _satsumaSyncBridge.ReceiveVehicleFsmEvent(peerId, frame.Payload, _peerSteamId);
                    return;
                }
            }
            if (_worldEntityBridge != null)
            {
                if (frame.MessageType == (byte)MessageType.EntitySpawn)
                {
                    _worldEntityBridge.ReceiveSpawn(peerId, frame.Payload, false, _peerSteamId, Application.loadedLevelName);
                    return;
                }
                if (frame.MessageType == (byte)MessageType.EntityState)
                {
                    _worldEntityBridge.ReceiveState(peerId, frame.Payload, false, _peerSteamId);
                    return;
                }
                if (frame.MessageType == (byte)MessageType.EntityDespawn)
                {
                    _worldEntityBridge.ReceiveDespawn(peerId, frame.Payload, false, _peerSteamId);
                    return;
                }
                if (frame.MessageType == (byte)MessageType.InteractionResult)
                {
                    _worldEntityBridge.ReceiveInteractionResult(peerId, frame.Payload, false, _peerSteamId);
                    return;
                }
                if (frame.MessageType == (byte)MessageType.EntityFsmEvent)
                {
                    _worldEntityBridge.ReceiveEntityFsmEvent(peerId, frame.Payload, false, _peerSteamId);
                    return;
                }
            }
        }
        private void LeaveLobby()
        {
            if (_staticFsmSyncBridge != null) _staticFsmSyncBridge.ResetSession();
            ResetPlayerSynchronization();
            try
            {
                foreach (KeyValuePair<ulong, PeerSession> pair in _peerSessions)
                {
                    if (pair.Key != 0)
                        SteamNetworking.CloseP2PSessionWithUser(new CSteamID(pair.Key));
                }
                if (_peerSteamId != 0)
                    SteamNetworking.CloseP2PSessionWithUser(new CSteamID(_peerSteamId));
                if (_inLobby && _lobbyId != 0)
                    SteamMatchmaking.LeaveLobby(new CSteamID(_lobbyId));
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
            }

            DestroyRemotePlayerProxy();
            if (_avatarManager != null) _avatarManager.Clear();
            _peerSessions.Clear();
            _remotePlayerStates.Clear();
            _remotePlayerLastSeen.Clear();
            _remotePlayerSequences.Clear();
            _localCamera = null;
            _localCameraAvailable = false;
            _localPlayerRoot = null;
            _localRootFromPlayerControl = false;
            _playerRootLookupTimer = 0f;
            _playerRootLookupAttempted = false;
            _localPoseSource = "waiting for gameplay player";
            _playerStatesSent = 0;
            _playerStatesReceived = 0;
            _lobbyId = 0;
            _peerSteamId = 0;
            _inLobby = false;
            _isHost = false;
            _connected = false;
            _handshakeSent = false;
            _peerReadyForPlayerState = false;
            _status = "Left Steam lobby.";
        }
        private void OnModDisabled()
        {
            if (_usingSummerLinkRuntime)
                EndSummerLinkSession();
            else if (_inLobby)
                LeaveLobby();

            DisposeSteamCallbacks();
            _steamReady = false;
            _status = "MSC Coop disabled.";
        }

        private void UpdateSummerLinkSession()
        {
            if (_summerLinkTransport == null || !_summerLinkTransport.IsSessionActive)
                return;

            UpdateSummerLinkLauncherBridge();

            bool isHost;
            ulong hostId;
            ulong userId;
            if (!_summerLinkTransport.TryGetIdentity(out isHost, out hostId, out userId))
            {
                _inLobby = false;
                _connected = false;
                _isHost = false;
                _peerSteamId = 0UL;
                _peerName = String.Empty;
                if (String.IsNullOrEmpty(_summerLinkCommandStatus))
                    _status = _summerLinkTransport.IsLobbySubsystemReady
                        ? "Multiplayer pronto. Crie ou entre em uma sala pelo launcher."
                        : "Aguardando o sistema multiplayer inicializar...";
                _lastError = _summerLinkTransport.LastError;
                PublishSummerLinkLauncherStatus();
                return;
            }

            Dictionary<ulong, string> members = _summerLinkTransport.GetMembers();
            if (!_usingSummerLinkRuntime && _inLobby)
                LeaveLobby();
            if (!_usingSummerLinkRuntime || _localSteamId != userId)
            {
                _usingSummerLinkRuntime = true;
                _steamReady = true;
                _localSteamId = userId;
                _lastSentSummerLinkSkin = 255;
                _summerLinkMembers.Clear();
                _summerLinkSkins.Clear();
                _summerLinkAppliedSkins.Clear();
                _summerLinkSkinRetry.Clear();
                _remotePlayerStates.Clear();
                _remotePlayerLastSeen.Clear();
                _remotePlayerSequences.Clear();
                Debug.Log("[MSC Coop] SummerLink: modo de compatibilidade ativo. Os sistemas nativos de multiplayer continuam responsaveis pela simulacao do jogo.");
            }

            _summerLinkCommandStatus = String.Empty;
            _pendingSummerLinkCommand = String.Empty;
            _steamReady = true;
            _inLobby = true;
            _isHost = isHost;
            _peerSteamId = isHost ? 0UL : hostId;
            _connected = members.Count > 1;
            if (_summerLinkFeatureSync != null && IsGameplayScene())
                _summerLinkFeatureSync.Update(Time.deltaTime, _isHost, userId, hostId, _localPlayerRoot, members, _summerLinkTransport);
            if (_staticFsmSyncBridge != null && IsGameplayScene())
                _staticFsmSyncBridge.Update(_isHost, _connected, Application.loadedLevelName, Time.deltaTime);
            _steamName = members.ContainsKey(userId) ? members[userId] : "Jogador";
            _peerName = String.Empty;
            if (!isHost && hostId != 0 && members.ContainsKey(hostId))
                _peerName = members[hostId];

            _summerLinkRefreshTimer += Time.deltaTime;
            if (_summerLinkRefreshTimer < 0.5f)
                return;
            _summerLinkRefreshTimer = 0f;

            _localPlayerRoot = FindLocalPlayerRoot();
            if (_localPlayerRoot != null)
                ApplyLocalPlayerSkin(GetSelectedSkinId());

            byte localSkin = GetSelectedSkinId();
            if (_lastSentSummerLinkSkin != localSkin)
            {
                if (_summerLinkTransport.Send(0UL, new byte[] { localSkin }, true))
                    _lastSentSummerLinkSkin = localSkin;
                ApplyLocalPlayerSkin(localSkin);
            }

            HashSet<ulong> currentMembers = new HashSet<ulong>();
            foreach (KeyValuePair<ulong, string> member in members)
            {
                ulong id = member.Key;
                if (id == 0 || id == userId) continue;
                currentMembers.Add(id);
                if (!_summerLinkMembers.Contains(id))
                {
                    _summerLinkMembers.Add(id);
                    if (_lastSentSummerLinkSkin != 255)
                        _summerLinkTransport.Send(id, new byte[] { _lastSentSummerLinkSkin }, true);
                }
            }

            List<ulong> departed = new List<ulong>();
            foreach (ulong id in _summerLinkMembers)
                if (!currentMembers.Contains(id)) departed.Add(id);
            for (int i = 0; i < departed.Count; i++)
            {
                ulong id = departed[i];
                _summerLinkMembers.Remove(id);
                _summerLinkSkins.Remove(id);
                _summerLinkAppliedSkins.Remove(id);
                _summerLinkSkinRetry.Remove(id);
            }

            foreach (KeyValuePair<ulong, byte> skin in _summerLinkSkins)
            {
                GameObject model = _summerLinkTransport.GetPlayerModel(skin.Key);
                if (model == null) continue;
                byte applied;
                float retryAt;
                if (_summerLinkAppliedSkins.TryGetValue(skin.Key, out applied) && applied == skin.Value)
                {
                    if (!_summerLinkSkinRetry.TryGetValue(skin.Key, out retryAt) ||
                        Time.realtimeSinceStartup < retryAt)
                        continue;
                }
                int changed = PlayerAppearance.Apply(model, skin.Value);
                if (changed > 0)
                {
                    _summerLinkAppliedSkins[skin.Key] = skin.Value;
                    _summerLinkSkinRetry.Remove(skin.Key);
                }
                else
                {
                    _summerLinkSkinRetry[skin.Key] = Time.realtimeSinceStartup + 1.0f;
                }
            }

            _status = "Multiplayer ativo. " + members.Count + " jogador(es) na sala.";
            _lastError = String.Empty;
            PublishSummerLinkLauncherStatus();
        }

        private void UpdateSummerLinkLauncherBridge()
        {
            if (_launcherBridge == null) return;
            _launcherBridge.Poll(Time.deltaTime, HandleSummerLinkLauncherCommand);
            ProcessPendingSummerLinkCommand();
            _launcherStatusTimer += Time.deltaTime;
            if (_launcherStatusTimer >= 0.5f)
            {
                _launcherStatusTimer = 0f;
                PublishSummerLinkLauncherStatus();
            }
        }

        private void HandleSummerLinkLauncherCommand(string command)
        {
            bool newWorldCommand;
            int requestedPlayerLimit;
            if (LauncherBridge.TryParseCreateLobbyCommand(command, out newWorldCommand, out requestedPlayerLimit))
            {
                _pendingSummerLinkCommand = (newWorldCommand
                    ? "CREATE_SUMMERLINK_LOBBY_NEW|"
                    : "CREATE_SUMMERLINK_LOBBY|") + requestedPlayerLimit.ToString();
                _summerLinkCommandStatus = newWorldCommand
                    ? "Preparando um mundo novo para ate " + requestedPlayerLimit + " jogadores, com backup do save atual..."
                    : "Preparando uma sala para ate " + requestedPlayerLimit + " jogadores...";
                ProcessPendingSummerLinkCommand();
                return;
            }
            if (!String.IsNullOrEmpty(command) &&
                command.StartsWith("CREATE_SUMMERLINK_LOBBY", StringComparison.OrdinalIgnoreCase))
            {
                _lastError = "A quantidade de jogadores deve ser um numero entre 2 e 200.";
                _summerLinkCommandStatus = "Quantidade de jogadores invalida. Escolha um valor entre 2 e 200.";
                _pendingSummerLinkCommand = String.Empty;
                PublishSummerLinkLauncherStatus();
                return;
            }
            const string joinPrefix = "JOIN_SUMMERLINK|";
            if (command.StartsWith(joinPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string code = command.Substring(joinPrefix.Length).Trim();
                if (code.Length < 4 || code.Length > 16)
                {
                    _lastError = "O codigo da sala deve ter entre 4 e 16 caracteres.";
                    _summerLinkCommandStatus = "Codigo de sala invalido. Confira o codigo.";
                    _pendingSummerLinkCommand = String.Empty;
                    return;
                }
                _pendingSummerLinkCommand = "JOIN_SUMMERLINK|" + code;
                _summerLinkCommandStatus = "Preparando a entrada na sala " + code + "...";
                ProcessPendingSummerLinkCommand();
                return;
            }

            if (String.Equals(command, "OPEN_FRIENDS", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    SteamFriends.ActivateGameOverlay("friends");
                    _status = "Lista de amigos Steam aberta.";
                }
                catch (Exception ex)
                {
                    _lastError = ex.Message;
                    _summerLinkCommandStatus = "Nao foi possivel abrir a lista de amigos.";
                }
            }
        }

        private void ProcessPendingSummerLinkCommand()
        {
            if (String.IsNullOrEmpty(_pendingSummerLinkCommand) || _summerLinkTransport == null)
                return;

            string command = _pendingSummerLinkCommand;
            bool newWorld;
            int playerLimit;
            bool createLobby = LauncherBridge.TryParseCreateLobbyCommand(command, out newWorld, out playerLimit);
            if (newWorld && !String.Equals(Application.loadedLevelName, "MainMenu", StringComparison.OrdinalIgnoreCase))
            {
                _summerLinkCommandStatus = "Aguardando o menu principal para preparar o mundo novo...";
                return;
            }

            if (!_summerLinkTransport.IsLobbySubsystemReady)
            {
                _summerLinkCommandStatus = "Aguardando o sistema de salas do SummerLink...";
                _lastError = _summerLinkTransport.LastError;
                return;
            }

            bool started = false;
            string archivedSaveDirectory = null;
            if (createLobby)
            {
                if (newWorld)
                {
                    string saveError;
                    if (!TryArchiveAndClearWorldSave(out archivedSaveDirectory, out saveError))
                    {
                        _pendingSummerLinkCommand = String.Empty;
                        _lastError = saveError;
                        _summerLinkCommandStatus = "Nao foi possivel preparar o mundo novo: " + saveError;
                        Debug.LogError("[MSC Coop] New-world save reset failed: " + saveError);
                        PublishSummerLinkLauncherStatus();
                        return;
                    }
                }

                // WreckMP applies this as the lobby's configured player limit (2-200).
                started = _summerLinkTransport.TryCreateLobby(playerLimit);
                if (started)
                {
                    _summerLinkCommandStatus = newWorld
                        ? "Mundo novo preparado para ate " + playerLimit + " jogadores. Save antigo arquivado; escolha NOVO JOGO no menu do My Summer Car."
                        : "Sala para ate " + playerLimit + " jogadores solicitada. Aguardando a confirmacao da Steam...";
                    if (newWorld && !String.IsNullOrEmpty(archivedSaveDirectory))
                        Debug.Log("[MSC Coop] Previous host save archived at: " + archivedSaveDirectory);
                }
                else if (newWorld && !String.IsNullOrEmpty(archivedSaveDirectory))
                {
                    string restoreError;
                    if (!TryRestoreArchivedWorldSave(archivedSaveDirectory, out restoreError))
                        _lastError = "A sala falhou e o save antigo nao foi restaurado automaticamente. Backup: " +
                                     archivedSaveDirectory + ". Erro: " + restoreError;
                }
            }
            else if (command.StartsWith("JOIN_SUMMERLINK|", StringComparison.Ordinal))
            {
                string code = command.Substring("JOIN_SUMMERLINK|".Length);
                started = _summerLinkTransport.TryJoinLobby(code);
                if (started)
                    _summerLinkCommandStatus = "Solicitacao enviada. Aguardando a resposta da sala...";
            }

            _pendingSummerLinkCommand = String.Empty;
            if (!started)
            {
                if (String.IsNullOrEmpty(_lastError))
                    _lastError = _summerLinkTransport.LastError;
                _summerLinkCommandStatus = "Falha ao iniciar multiplayer: " + _lastError;
                Debug.LogError("[MSC Coop] SummerLink: falha ao solicitar a sala: " + _lastError);
            }
            else
            {
                _lastError = String.Empty;
                Debug.Log("[MSC Coop] SummerLink sala: comando recebido do SummerLink Launcher: " + command);
            }
            PublishSummerLinkLauncherStatus();
        }

        private static string GetMySummerCarSaveDirectory()
        {
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.GetFullPath(Path.Combine(roaming,
                Path.Combine("..", Path.Combine("LocalLow", Path.Combine("Amistech", "My Summer Car")))));
        }

        private static bool TryArchiveAndClearWorldSave(out string backupDirectory, out string error)
        {
            backupDirectory = null;
            error = String.Empty;
            string saveDirectory = GetMySummerCarSaveDirectory();
            string[] saveFiles = new string[] { "defaultES2File.txt", "items.txt" };
            string archiveRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Path.Combine("MSC-Coop", "WorldBackups"));

            try
            {
                if (!Directory.Exists(saveDirectory))
                    Directory.CreateDirectory(saveDirectory);

                List<string> existing = new List<string>();
                for (int i = 0; i < saveFiles.Length; i++)
                {
                    string path = Path.Combine(saveDirectory, saveFiles[i]);
                    if (File.Exists(path)) existing.Add(saveFiles[i]);
                }
                if (existing.Count == 0)
                {
                    Debug.Log("[MSC Coop] No existing core save files found; starting with an already-clean save.");
                    return true;
                }

                Directory.CreateDirectory(archiveRoot);
                backupDirectory = Path.Combine(archiveRoot, "NewWorld-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
                Directory.CreateDirectory(backupDirectory);

                // Copy every core save file first. Only delete originals after the full archive succeeds.
                for (int i = 0; i < existing.Count; i++)
                {
                    string name = existing[i];
                    File.Copy(Path.Combine(saveDirectory, name), Path.Combine(backupDirectory, name), false);
                }
                File.WriteAllText(Path.Combine(backupDirectory, "BACKUP-INFO.txt"),
                    "MSC Coop - backup automatico anterior a Novo Mundo" + Environment.NewLine +
                    "Data local: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine +
                    "Arquivos arquivados: " + String.Join(", ", existing.ToArray()) + Environment.NewLine +
                    "Para restaurar, feche o jogo e copie os arquivos de volta para:" + Environment.NewLine +
                    saveDirectory + Environment.NewLine,
                    new System.Text.UTF8Encoding(false));

                for (int i = 0; i < existing.Count; i++)
                    File.Delete(Path.Combine(saveDirectory, existing[i]));

                return true;
            }
            catch (Exception ex)
            {
                if (!String.IsNullOrEmpty(backupDirectory))
                {
                    string restoreError;
                    TryRestoreArchivedWorldSave(backupDirectory, out restoreError);
                }
                error = ex.Message;
                return false;
            }
        }

        private static bool TryRestoreArchivedWorldSave(string backupDirectory, out string error)
        {
            error = String.Empty;
            try
            {
                if (String.IsNullOrEmpty(backupDirectory) || !Directory.Exists(backupDirectory))
                    return true;
                string saveDirectory = GetMySummerCarSaveDirectory();
                Directory.CreateDirectory(saveDirectory);
                string[] saveFiles = new string[] { "defaultES2File.txt", "items.txt" };
                for (int i = 0; i < saveFiles.Length; i++)
                {
                    string archived = Path.Combine(backupDirectory, saveFiles[i]);
                    if (File.Exists(archived))
                        File.Copy(archived, Path.Combine(saveDirectory, saveFiles[i]), true);
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
        private void PublishSummerLinkLauncherStatus()
        {
            if (_launcherBridge == null) return;
            string lobbyCode = _summerLinkTransport != null
                ? _summerLinkTransport.GetCurrentLobbyCode() : String.Empty;
            string role = _usingSummerLinkRuntime ? (_isHost ? "Host" : "Convidado") : "Aguardando";
            string account = String.IsNullOrEmpty(_steamName) ? "SummerLink" : _steamName;
            string status = String.IsNullOrEmpty(_summerLinkCommandStatus)
                ? _status : _summerLinkCommandStatus;
            _launcherBridge.PublishStatus(status, account, lobbyCode, role,
                _peerName, _connected, _lastError);
        }
        private bool SendSummerLinkFeatureFrame(byte kind, byte[] payload, bool reliable)
        {
            ulong target = _isHost ? 0UL : _peerSteamId;
            if (!_isHost && target == 0) return false;
            return SendSummerLinkFeatureFrameTo(target, kind, payload, reliable);
        }

        private bool SendSummerLinkFeatureFrameTo(ulong targetId, byte kind, byte[] payload, bool reliable)
        {
            if (!_usingSummerLinkRuntime || _summerLinkTransport == null || payload == null ||
                payload.Length == 0 || payload.Length > 65534)
                return false;
            byte[] envelope = new byte[payload.Length + 1];
            envelope[0] = kind;
            Buffer.BlockCopy(payload, 0, envelope, 1, payload.Length);
            return _summerLinkTransport.Send(targetId, envelope, reliable);
        }

        private static bool IsReliableBoatAudioFrame(byte[] payload)
        {
            if (payload == null) return false;
            try
            {
                using (MemoryStream stream = new MemoryStream(payload, false))
                using (BinaryReader reader = new BinaryReader(stream))
                {
                    reader.ReadUInt64();
                    reader.ReadString();
                    reader.ReadInt32();
                    reader.ReadString();
                    return !reader.ReadBoolean();
                }
            }
            catch { return true; }
        }
        private bool SendSummerLinkSceneFsmFrame(ulong targetId, byte[] payload)
        {
            if (!_usingSummerLinkRuntime || _summerLinkTransport == null || payload == null ||
                payload.Length == 0 || payload.Length > 65535)
                return false;

            byte[] envelope = new byte[payload.Length + 1];
            envelope[0] = 0xF0;
            Buffer.BlockCopy(payload, 0, envelope, 1, payload.Length);
            return _summerLinkTransport.Send(targetId, envelope, true);
        }

        private void HandleSummerLinkTransportEvent(ulong sender, byte[] payload)
        {
            if (!_usingSummerLinkRuntime || _summerLinkTransport == null || payload == null ||
                sender == 0 || sender == _localSteamId || !_summerLinkTransport.IsMember(sender))
                return;

            if (payload.Length > 1 && payload[0] == 0xF0)
            {
                if (_staticFsmSyncBridge == null || (!_isHost && sender != _peerSteamId))
                    return;

                byte[] scenePayload = new byte[payload.Length - 1];
                Buffer.BlockCopy(payload, 1, scenePayload, 0, scenePayload.Length);
                ulong peerId = _isHost ? sender : _peerSteamId;
                if (_staticFsmSyncBridge.ReceiveEvent(sender, scenePayload, _isHost, peerId) && _isHost)
                {
                    byte[] relay = _staticFsmSyncBridge.ReissueForRelay(scenePayload);
                    Dictionary<ulong, string> members = _summerLinkTransport.GetMembers();
                    foreach (KeyValuePair<ulong, string> member in members)
                    {
                        if (member.Key == 0 || member.Key == _localSteamId || member.Key == sender)
                            continue;
                        SendSummerLinkSceneFsmFrame(member.Key, relay);
                    }
                }
                return;
            }

            if (payload.Length > 1 && (payload[0] == 0xF1 || payload[0] == 0xF2 || payload[0] == 0xF3))
            {
                if (_summerLinkFeatureSync == null || (!_isHost && sender != _peerSteamId))
                    return;

                byte kind = payload[0];
                byte[] featurePayload = new byte[payload.Length - 1];
                Buffer.BlockCopy(payload, 1, featurePayload, 0, featurePayload.Length);
                Dictionary<ulong, string> currentMembers = _summerLinkTransport.GetMembers();
                bool accepted = _summerLinkFeatureSync.Receive(sender, kind, featurePayload,
                    _isHost, _localSteamId, _peerSteamId, currentMembers, _summerLinkTransport);
                if (accepted && _isHost)
                {
                    bool reliable = kind == 0xF3 || (kind == 0xF2 && IsReliableBoatAudioFrame(featurePayload));
                    foreach (KeyValuePair<ulong, string> member in currentMembers)
                    {
                        if (member.Key == 0 || member.Key == _localSteamId || member.Key == sender)
                            continue;
                        SendSummerLinkFeatureFrameTo(member.Key, kind, featurePayload, reliable);
                    }
                }
                return;
            }
            if (payload.Length != 1 || payload[0] > 4)
                return;

            _summerLinkSkins[sender] = payload[0];
            _summerLinkAppliedSkins.Remove(sender);
            _summerLinkSkinRetry.Remove(sender);
        }

        private void EndSummerLinkSession()
        {
            if (_summerLinkFeatureSync != null) _summerLinkFeatureSync.Clear();
            if (_summerLinkTransport != null)
                _summerLinkTransport.Shutdown();

            _usingSummerLinkRuntime = false;
            _inLobby = false;
            _connected = false;
            _isHost = false;
            _steamReady = false;
            _peerSteamId = 0;
            _localSteamId = 0;
            _peerName = String.Empty;
            _lastSentSummerLinkSkin = 255;
            _summerLinkMembers.Clear();
            _summerLinkSkins.Clear();
            _summerLinkAppliedSkins.Clear();
            _summerLinkSkinRetry.Clear();
            _summerLinkRefreshTimer = 0f;
            _mainMenuOverlayVisible = false;
        }

        private void DisposeSteamCallbacks()
        {
            try
            {
                if (_joinRequested != null) _joinRequested.Dispose();
                if (_sessionRequest != null) _sessionRequest.Dispose();
                if (_sessionFailed != null) _sessionFailed.Dispose();
                if (_createLobbyResult != null) _createLobbyResult.Dispose();
                if (_joinLobbyResult != null) _joinLobbyResult.Dispose();
            }
            catch (Exception ex)
            {
                _lastError = "Callback cleanup: " + ex.Message;
            }
            finally
            {
                _joinRequested = null;
                _sessionRequest = null;
                _sessionFailed = null;
                _createLobbyResult = null;
                _joinLobbyResult = null;
                _callbacksCreated = false;
            }
        }
    }
}











