using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Optional adapter to WreckMP's documented GameEvent and player APIs.
    /// MSC Coop uses this only for add-on data; WreckMP remains authoritative
    /// for its native vanilla-world managers (vehicles, parts, jobs, items, etc.).
    /// </summary>
    public sealed class SummerLinkTransport
    {
        private const string EventName = "MSC_COOP_EXTENSION_V1";
        private const int MaximumPayloadBytes = 65536;

        private readonly Action<ulong, byte[]> _received;
        private Assembly _runtimeAssembly;
        private Type _sessionGlobalsType;
        private Type _eventApiType;
        private object _event;
        private MethodInfo _writerMethod;
        private MethodInfo _unregisterMethod;
        private bool _resolved;
        private string _lastError = String.Empty;
        private Type _lobbyApiType;
        private FieldInfo _lobbyCreatedCallbackField;
        private FieldInfo _lobbyEnterCallbackField;
        private FieldInfo _currentLobbyField;
        private MethodInfo _createLobbyMethod;
        private MethodInfo _joinLobbyMethod;

        public SummerLinkTransport(Action<ulong, byte[]> received)
        {
            _received = received;
        }

        public string LastError { get { return _lastError; } }
        public bool IsSessionActive
        {
            get
            {
                // The official launcher may set WreckMP-Present, but when MSC Coop
                // prepares Doorstop itself the preloader can load WreckMP without that
                // inherited process variable. The loaded runtime assembly is authoritative.
                if (Environment.GetEnvironmentVariable("WreckMP-Present") != null)
                    return true;
                if (_runtimeAssembly == null)
                    _runtimeAssembly = FindNetworkRuntimeAssembly();
                return _runtimeAssembly != null;
            }
        }

        public bool HasRuntime
        {
            get
            {
                if (IsSessionActive || FindNetworkRuntimeAssembly() != null) return true;
                string assemblyDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string gameRoot = Directory.GetParent(assemblyDirectory) != null
                    ? Directory.GetParent(assemblyDirectory).FullName
                    : String.Empty;
                string[] roots = new string[] {
                    AppDomain.CurrentDomain.BaseDirectory,
                    Environment.CurrentDirectory,
                    gameRoot
                };
                for (int i = 0; i < roots.Length; i++)
                {
                    if (String.IsNullOrEmpty(roots[i])) continue;
                    string preloader = Path.Combine(roots[i], "mysummercar_Data\\Managed\\WreckMP.Preloader.dll");
                    string localPreloader = Path.Combine(roots[i], "WreckMP.Preloader.dll");
                    if (File.Exists(preloader) || File.Exists(localPreloader)) return true;
                }
                return false;
            }
        }

        public bool TryActivate()
        {
            if (!IsSessionActive || !ResolveRuntime()) return false;
            if (_event == null && !CreateEvent()) return false;
            return true;
        }

        public bool TryGetIdentity(out bool isHost, out ulong hostId, out ulong userId)
        {
            isHost = false;
            hostId = 0;
            userId = 0;
            if (!TryActivate()) return false;

            object host = GetStaticValue(_sessionGlobalsType, "IsHost");
            object hostValue = GetStaticValue(_sessionGlobalsType, "HostID");
            object userValue = GetStaticValue(_sessionGlobalsType, "UserID");
            if (!(host is bool) || !(hostValue is ulong) || !(userValue is ulong))
            {
                _lastError = "O componente de rede nao disponibilizou IsHost, HostID e UserID.";
                return false;
            }

            isHost = (bool)host;
            hostId = (ulong)hostValue;
            userId = (ulong)userValue;
            return userId != 0;
        }

        public Dictionary<ulong, string> GetMembers()
        {
            Dictionary<ulong, string> result = new Dictionary<ulong, string>();
            if (!ResolveRuntime()) return result;

            IDictionary players = GetStaticValue(_sessionGlobalsType, "Players") as IDictionary;
            if (players != null)
            {
                foreach (DictionaryEntry entry in players)
                {
                    if (!(entry.Key is ulong)) continue;
                    ulong id = (ulong)entry.Key;
                    string name = ReadPlayerName(entry.Value);
                    result[id] = String.IsNullOrEmpty(name) ? id.ToString() : name;
                }
            }

            ulong host = ReadUInt64("HostID");
            ulong local = ReadUInt64("UserID");
            if (host != 0 && !result.ContainsKey(host)) result[host] = host.ToString();
            if (local != 0 && !result.ContainsKey(local)) result[local] = local.ToString();
            return result;
        }

        public bool IsMember(ulong steamId)
        {
            if (steamId == 0 || !ResolveRuntime()) return false;
            if (steamId == ReadUInt64("HostID") || steamId == ReadUInt64("UserID")) return true;
            IDictionary players = GetStaticValue(_sessionGlobalsType, "Players") as IDictionary;
            return players != null && players.Contains(steamId);
        }

        public GameObject GetPlayerModel(ulong steamId)
        {
            if (steamId == 0 || !ResolveRuntime()) return null;
            IDictionary players = GetStaticValue(_sessionGlobalsType, "Players") as IDictionary;
            if (players == null || !players.Contains(steamId)) return null;
            return ReadPlayerModel(players[steamId]);
        }

        public bool Send(ulong target, byte[] payload, bool reliable)
        {
            if (payload == null || payload.Length == 0 || payload.Length > MaximumPayloadBytes)
            {
                _lastError = "O tamanho do pacote de extensao de rede e invalido.";
                return false;
            }
            if (!TryActivate()) return false;

            object writer = null;
            try
            {
                writer = _writerMethod.Invoke(_event, null);
                BinaryWriter binary = writer as BinaryWriter;
                if (binary == null)
                    throw new InvalidOperationException("A API de eventos de rede nao retornou um BinaryWriter.");

                binary.Write(payload, 0, payload.Length);
                // WreckMP versions differ: some expose Writer.Send(target, safe),
                // while earlier builds expose GameEvent.Send(writer, target, safe, recording).
                MethodInfo send = FindSendMethod(writer.GetType());
                bool safe = reliable || payload.Length > 900;
                if (send != null)
                {
                    send.Invoke(writer, new object[] { target, safe });
                }
                else
                {
                    MethodInfo eventSend = _eventApiType.GetMethod("Send",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (eventSend == null)
                        throw new MissingMethodException("O metodo de envio de eventos de rede nao foi encontrado.");
                    ParameterInfo[] sendParameters = eventSend.GetParameters();
                    if (sendParameters.Length < 3 || !sendParameters[0].ParameterType.IsInstanceOfType(writer))
                        throw new MissingMethodException("A assinatura de envio de eventos de rede nao foi reconhecida.");
                    object[] sendArgs = new object[sendParameters.Length];
                    sendArgs[0] = writer;
                    sendArgs[1] = target;
                    sendArgs[2] = safe;
                    for (int i = 3; i < sendArgs.Length; i++)
                        sendArgs[i] = GetDefault(sendParameters[i].ParameterType);
                    eventSend.Invoke(_event, sendArgs);
                }
                _lastError = String.Empty;
                return true;
            }
            catch (Exception ex)
            {
                _lastError = Unwrap(ex).Message;
                return false;
            }
            finally
            {
                IDisposable disposable = writer as IDisposable;
                if (disposable != null)
                {
                    try { disposable.Dispose(); } catch { }
                }
            }
        }

        public bool TryRequestLookedAtRigidbodyOwnership()
        {
            if (!IsSessionActive || !ResolveRuntime()) return false;

            Camera camera = Camera.main;
            if (camera == null)
            {
                _lastError = "The local gameplay camera was not found.";
                return false;
            }

            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, 6.0f) || hit.collider == null)
            {
                _lastError = "No grabbable object was found under the crosshair.";
                return false;
            }

            Rigidbody body = hit.rigidbody;
            Transform current = hit.collider.transform;
            while (body == null && current != null)
            {
                body = current.GetComponent<Rigidbody>();
                current = current.parent;
            }
            if (body == null)
            {
                _lastError = "The selected object has no Rigidbody.";
                return false;
            }

            Transform vehicleNode = body.transform;
            while (vehicleNode != null)
            {
                string nodeName = vehicleNode.name == null ? String.Empty : vehicleNode.name.ToLowerInvariant();
                if (nodeName == "boat" || nodeName == "satsuma" || nodeName == "jonnez" ||
                    nodeName == "hayosiko" || nodeName == "ferndale" || nodeName == "tatra" ||
                    nodeName == "combine" || nodeName == "tractor" || nodeName == "ruscko")
                {
                    _lastError = "A fisica do veiculo e gerenciada pelo runtime de rede; a troca manual de propriedade foi ignorada."; 
                    return false;
                }
                vehicleNode = vehicleNode.parent;
            }

            Type manager = _runtimeAssembly.GetType("WreckMP.NetRigidbodyManager", false);
            if (manager == null)
            {
                _lastError = "A API de propriedade de veiculos nao foi encontrada.";
                return false;
            }

            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            MethodInfo getHash = manager.GetMethod("GetRigidbodyHash", flags, null,
                new Type[] { typeof(Rigidbody) }, null);
            if (getHash != null)
            {
                object value = getHash.Invoke(null, new object[] { body });
                if (value is int && (int)value == 0)
                {
                    _lastError = "O Rigidbody selecionado nao esta registrado no runtime de rede.";
                    return false;
                }
            }

            MethodInfo request = manager.GetMethod("RequestOwnership", flags, null,
                new Type[] { typeof(Rigidbody) }, null);
            if (request == null)
            {
                _lastError = "A funcao de transferencia de propriedade do Rigidbody nao foi encontrada.";
                return false;
            }

            try
            {
                request.Invoke(null, new object[] { body });
                _lastError = String.Empty;
                return true;
            }
            catch (Exception ex)
            {
                _lastError = Unwrap(ex).Message;
                return false;
            }
        }

        public void Shutdown()
        {
            if (_event != null && _unregisterMethod != null)
            {
                try { _unregisterMethod.Invoke(_event, null); } catch { }
            }
            _event = null;
        }

        private bool ResolveRuntime()
        {
            if (_resolved && _runtimeAssembly != null && _sessionGlobalsType != null && _eventApiType != null)
                return true;

            _resolved = true;
            _runtimeAssembly = FindNetworkRuntimeAssembly();
            if (_runtimeAssembly == null)
            {
                _lastError = "O componente de rede nao foi carregado neste processo do jogo.";
                return false;
            }

            _sessionGlobalsType = _runtimeAssembly.GetType("WreckMP.WreckMPGlobals", false);
            _eventApiType = _runtimeAssembly.GetType("WreckMP.GameEvent", false);
            if (_sessionGlobalsType == null || _eventApiType == null)
            {
                _lastError = "O runtime de rede esta carregado, mas a API de eventos nao foi encontrada.";
                return false;
            }

            _writerMethod = _eventApiType.GetMethod("Writer",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, Type.EmptyTypes, null);
            if (_writerMethod == null)
            {
                _lastError = "A API de eventos de rede nao foi encontrada.";
                return false;
            }

            _lastError = String.Empty;
            return true;
        }

        private Assembly FindNetworkRuntimeAssembly()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    if (String.Equals(assemblies[i].GetName().Name, "WreckMP", StringComparison.OrdinalIgnoreCase))
                        return assemblies[i];
                    if (assemblies[i].GetType("WreckMP.WreckMPGlobals", false) != null)
                        return assemblies[i];
                }
                catch { }
            }
            return null;
        }

        public bool IsLobbySubsystemReady
        {
            get
            {
                if (!ResolveLobbyApi()) return false;
                object created = _lobbyCreatedCallbackField != null
                    ? _lobbyCreatedCallbackField.GetValue(null) : null;
                object entered = _lobbyEnterCallbackField != null
                    ? _lobbyEnterCallbackField.GetValue(null) : null;
                if (created == null || entered == null)
                {
                    _lastError = "As funcoes de sala Steam ainda estao inicializando.";
                    return false;
                }
                _lastError = String.Empty;
                return true;
            }
        }

        public bool TryCreateLobby(int maxPlayers)
        {
            if (maxPlayers < 2 || maxPlayers > 200)
            {
                _lastError = "Lobby size must be between 2 and 200 players.";
                return false;
            }
            if (!IsLobbySubsystemReady) return false;

            try
            {
                ParameterInfo[] parameters = _createLobbyMethod.GetParameters();
                if (parameters.Length != 3)
                    throw new InvalidOperationException("A assinatura de criacao de sala nao foi reconhecida.");

                object owner = GetLocalSteamId(parameters[0].ParameterType);
                object lobbyType;
                if (parameters[2].ParameterType.IsEnum)
                {
                    int value = -1;
                    string[] names = Enum.GetNames(parameters[2].ParameterType);
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (names[i].IndexOf("FriendsOnly", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            value = Convert.ToInt32(Enum.Parse(parameters[2].ParameterType, names[i]));
                            break;
                        }
                    }
                    // Never guess a visibility: an unrecognised enum could map to Public.
                    if (value < 0)
                        throw new InvalidOperationException("O tipo de sala nao oferece a opcao Somente Amigos.");
                    lobbyType = Enum.ToObject(parameters[2].ParameterType, value);
                }
                else
                {
                    lobbyType = Activator.CreateInstance(parameters[2].ParameterType);
                }

                _createLobbyMethod.Invoke(null, new object[] { owner, maxPlayers, lobbyType });
                _lastError = String.Empty;
                return true;
            }
            catch (Exception ex)
            {
                _lastError = Unwrap(ex).Message;
                return false;
            }
        }

        public bool TryJoinLobby(string lobbyCode)
        {
            string code = (lobbyCode ?? String.Empty).Trim();
            if (code.Length < 4 || code.Length > 16)
            {
                _lastError = "O codigo da sala deve conter entre 4 e 16 caracteres.";
                return false;
            }
            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                if (!((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') ||
                      (c >= 'a' && c <= 'z') || c == '_' || c == '-'))
                {
                    _lastError = "The lobby code contains an unsupported character.";
                    return false;
                }
            }
            if (!IsLobbySubsystemReady) return false;

            try
            {
                _joinLobbyMethod.Invoke(null, new object[] { code });
                _lastError = String.Empty;
                return true;
            }
            catch (Exception ex)
            {
                _lastError = Unwrap(ex).Message;
                return false;
            }
        }

        public string GetCurrentLobbyCode()
        {
            if (!ResolveLobbyApi() || _currentLobbyField == null) return String.Empty;
            try
            {
                object lobby = _currentLobbyField.GetValue(null);
                if (lobby == null) return String.Empty;
                FieldInfo codeField = lobby.GetType().GetField("m_LobbyCode",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (codeField == null) return String.Empty;
                return codeField.GetValue(lobby) as string ?? String.Empty;
            }
            catch (Exception ex)
            {
                _lastError = Unwrap(ex).Message;
                return String.Empty;
            }
        }

        private bool ResolveLobbyApi()
        {
            if (_createLobbyMethod != null && _joinLobbyMethod != null &&
                _lobbyCreatedCallbackField != null && _lobbyEnterCallbackField != null)
                return true;
            if (!ResolveRuntime()) return false;

            _lobbyApiType = _runtimeAssembly.GetType("WreckMP.SteamNet", false);
            if (_lobbyApiType == null)
            {
                _lastError = "A API de salas Steam nao foi encontrada.";
                return false;
            }

            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            _lobbyCreatedCallbackField = _lobbyApiType.GetField("onLobbyCreated", flags);
            _lobbyEnterCallbackField = _lobbyApiType.GetField("onLobbyEnter", flags);
            _currentLobbyField = _lobbyApiType.GetField("currentLobby", flags);
            MethodInfo[] methods = _lobbyApiType.GetMethods(flags);
            for (int i = 0; i < methods.Length; i++)
            {
                ParameterInfo[] parameters = methods[i].GetParameters();
                if (String.Equals(methods[i].Name, "CreateLobby", StringComparison.Ordinal) &&
                    parameters.Length == 3)
                    _createLobbyMethod = methods[i];
                else if (String.Equals(methods[i].Name, "JoinLobby", StringComparison.Ordinal) &&
                    parameters.Length == 1 && parameters[0].ParameterType == typeof(string))
                    _joinLobbyMethod = methods[i];
            }

            if (_lobbyCreatedCallbackField == null || _lobbyEnterCallbackField == null ||
                _currentLobbyField == null || _createLobbyMethod == null || _joinLobbyMethod == null)
            {
                _lastError = "Os metodos de sala ou campos de retorno nao foram encontrados.";
                return false;
            }
            return true;
        }

        private static object GetLocalSteamId(Type expectedType)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type steamUserType = null;
                try { steamUserType = assemblies[i].GetType("Steamworks.SteamUser", false); }
                catch { }
                if (steamUserType == null) continue;

                MethodInfo getSteamId = steamUserType.GetMethod("GetSteamID",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    null, Type.EmptyTypes, null);
                if (getSteamId == null) continue;
                object value = getSteamId.Invoke(null, null);
                if (value != null && expectedType.IsInstanceOfType(value)) return value;
                throw new InvalidOperationException("SteamUser returned an unexpected Steam ID type.");
            }
            throw new InvalidOperationException("Steamworks SteamUser.GetSteamID() was not found.");
        }
        private bool CreateEvent()
        {
            try
            {
                ConstructorInfo[] constructors = _eventApiType.GetConstructors(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                MethodInfo callbackMethod = GetType().GetMethod("OnEvent",
                    BindingFlags.NonPublic | BindingFlags.Instance);

                for (int i = 0; i < constructors.Length; i++)
                {
                    ParameterInfo[] parameters = constructors[i].GetParameters();
                    if (parameters.Length < 2 || parameters.Length > 3) continue;
                    if (parameters[0].ParameterType != typeof(string) ||
                        !typeof(Delegate).IsAssignableFrom(parameters[1].ParameterType)) continue;

                    Delegate callback = Delegate.CreateDelegate(
                        parameters[1].ParameterType, this, callbackMethod, false);
                    if (callback == null) continue;

                    object[] args;
                    if (parameters.Length == 2)
                    {
                        args = new object[] { EventName, callback };
                    }
                    else
                    {
                        object scene = parameters[2].ParameterType.IsEnum
                            ? Enum.ToObject(parameters[2].ParameterType, 1)
                            : GetDefault(parameters[2].ParameterType);
                        args = new object[] { EventName, callback, scene };
                    }

                    _event = constructors[i].Invoke(args);
                    _unregisterMethod = _eventApiType.GetMethod("Unregister",
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, Type.EmptyTypes, null);
                    return _event != null;
                }

                _lastError = "O componente de rede compativel nao foi encontrado.";
                return false;
            }
            catch (Exception ex)
            {
                _lastError = Unwrap(ex).Message;
                return false;
            }
        }

        private void OnEvent(object readerObject)
        {
            try
            {
                if (readerObject == null || _received == null) return;
                BinaryReader reader = readerObject as BinaryReader;
                if (reader == null) throw new InvalidDataException("O leitor do evento de rede nao e um BinaryReader.");

                ulong sender = ReadSender(readerObject);
                long remaining = reader.BaseStream.Length - reader.BaseStream.Position;
                if (remaining <= 0 || remaining > MaximumPayloadBytes)
                    throw new InvalidDataException("O tamanho do evento de rede e invalido.");

                byte[] bytes = reader.ReadBytes((int)remaining);
                if (bytes.Length != (int)remaining)
                    throw new EndOfStreamException("O evento de rede recebido esta incompleto.");
                _received(sender, bytes);
            }
            catch (Exception ex)
            {
                _lastError = Unwrap(ex).Message;
            }
        }

        private static ulong ReadSender(object reader)
        {
            Type type = reader.GetType();
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            PropertyInfo property = type.GetProperty("Sender", flags) ?? type.GetProperty("sender", flags);
            object value = property != null ? property.GetValue(reader, null) : null;
            if (value == null)
            {
                FieldInfo field = type.GetField("sender", flags) ?? type.GetField("Sender", flags);
                if (field != null) value = field.GetValue(reader);
            }
            if (value is ulong) return (ulong)value;
            throw new InvalidDataException("O evento de rede nao informou o Steam ID de origem.");
        }

        private ulong ReadUInt64(string propertyName)
        {
            object value = GetStaticValue(_sessionGlobalsType, propertyName);
            return value is ulong ? (ulong)value : 0UL;
        }

        private static object GetStaticValue(Type type, string name)
        {
            if (type == null) return null;
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null) return property.GetValue(null, null);
            FieldInfo field = type.GetField(name, flags);
            return field != null ? field.GetValue(null) : null;
        }

        private static string ReadPlayerName(object player)
        {
            if (player == null) return String.Empty;
            Type type = player.GetType();
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            PropertyInfo property = type.GetProperty("PlayerName", flags);
            object value = property != null ? property.GetValue(player, null) : null;
            if (value == null)
            {
                FieldInfo field = type.GetField("pname", flags) ?? type.GetField("PlayerName", flags);
                if (field != null) value = field.GetValue(player);
            }
            return value as string ?? String.Empty;
        }

        private static GameObject ReadPlayerModel(object player)
        {
            if (player == null) return null;
            Type type = player.GetType();
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            PropertyInfo property = type.GetProperty("PlayerModel", flags);
            object value = property != null ? property.GetValue(player, null) : null;
            if (value == null)
            {
                FieldInfo field = type.GetField("player", flags) ??
                                  type.GetField("PlayerModel", flags);
                if (field != null) value = field.GetValue(player);
            }
            return value as GameObject;
        }

        private static MethodInfo FindSendMethod(Type writerType)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            return writerType.GetMethod("Send", flags, null,
                new Type[] { typeof(ulong), typeof(bool) }, null);
        }

        private static object GetDefault(Type type)
        {
            if (type == null || !type.IsValueType) return null;
            return Activator.CreateInstance(type);
        }

        private static Exception Unwrap(Exception ex)
        {
            TargetInvocationException tie = ex as TargetInvocationException;
            if (tie != null && tie.InnerException != null) return tie.InnerException;
            return ex;
        }
    }
}





