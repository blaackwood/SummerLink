using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Reflection;
using Harmony;
using UnityEngine;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Multiplayer front-end drawn over the real My Summer Car main-menu scene.
    /// The game keeps rendering its own 3D character, Satsuma and background.
    /// </summary>
    public sealed class InGameMenu
    {
        private enum Page { Main, Skins, PublicLobbies, SummerLinkJoin }

        private static readonly string[] SkinKeys =
            new string[] { "classic", "mechanic", "rally", "casual", "dark" };
        private static readonly string[] SkinNames =
            new string[] { "Classic", "Mechanic", "Rally", "Casual", "Dark" };

        private Page _page = Page.Main;
        private GUIStyle _menu;
        private GUIStyle _menuHot;
        private GUIStyle _quit;
        private GUIStyle _skinButton;
        private GUIStyle _gridButton;
        private GUIStyle _gridActive;
        private GUIStyle _small;
        private GUIStyle _playerLimitValue;
        private GUIStyle _lobbyFeedbackStyle;
        private GUIStyle _heading;
        private GUIStyle _codeField;
        private GUIStyle _codeDisplay;
        private string _joinCode = String.Empty;
        private Texture2D _clear;
        private Texture2D _hover;
        private bool _ready;
        private string _feedback = String.Empty;
        private int _lobbyPlayerLimit = 4;
        private string _lobbyCreateFeedback = String.Empty;
        private float _lobbyCreateFeedbackUntil;

        public bool Visible { get; set; }
        public int SelectedLobbyPlayerLimit { get { return _lobbyPlayerLimit; } }

        public InGameMenu() { Visible = true; }
        private bool _skinsOpen;

        public void Draw(
            bool steamReady, string steamName, string status, bool inLobby,
            bool isHost, bool connected, string peerName, ulong lobbyId,
            string selectedSkin, string lastError,
            Action createLobby, Action joinFriend, Action publicLobbies,
            Action inviteFriend, Action leaveLobby, Action<string> selectSkin,
            Action playGame, Action quitGame)
        {
            if (!Visible) return;
            MenuSceneDump.Tick();
            EnsureStyles();
            MenuCharacter.Show(selectedSkin);

            float sx = Mathf.Clamp(Screen.width / 1440f, 0.68f, 1.35f);
            float rightX = Screen.width * 0.735f;
            float topY = Screen.height * 0.705f - 51f * sx;
            float itemW = Screen.width * 0.245f;
            float itemH = 48f * sx;
            float gap = 3f * sx;

            // The 3D MainMenu scene is intentionally left untouched.
            // Only draw the multiplayer choices over the lower-right menu area.
            GUI.matrix = Matrix4x4.identity;
            GUI.BeginGroup(new Rect(0f, 0f, Screen.width, Screen.height));

            if (_page == Page.Main)
            {
                string[] labels;
                Action[] actions;
                if (inLobby)
                {
                    labels = new string[] { "PLAY GAME", "INVITE FRIEND", "LEAVE LOBBY", "QUIT" };
                    actions = new Action[] {
                        playGame, inviteFriend, leaveLobby,
                        quitGame
                    };
                }
                else
                {
                    labels = new string[] { "PLAY GAME", "CREATE LOBBY", "JOIN FRIEND", "QUIT" };
                    actions = new Action[] {
                        playGame, createLobby, joinFriend,
                        quitGame
                    };
                }

                Vector2 pivot = new Vector2(rightX + itemW * 0.5f, topY + itemH * 2.6f);
                GUIUtility.RotateAroundPivot(-7f, pivot);
                for (int i = 0; i < labels.Length; i++)
                {
                    Rect r = new Rect(rightX, topY + i * (itemH + gap), itemW, itemH);
                    GUIStyle style = labels[i] == "QUIT" ? _quit : _menu;
                    if (GUI.Button(r, labels[i], style))
                    {
                        if (actions[i] != null) actions[i]();
                    }
                }
                GUI.matrix = Matrix4x4.identity;

                DrawSubPage("Skins", sx, selectedSkin, selectSkin);

                string lobbyText = inLobby
                    ? (isHost ? "HOST" : "GUEST") + "  /  " +
                      (connected ? ("CONNECTED  " + peerName) : "WAITING FOR FRIEND")
                    : (steamReady ? "STEAM CONNECTED  /  " + steamName : "WAITING FOR STEAM");
                GUI.Label(new Rect(18f * sx, Screen.height - 38f * sx,
                    Screen.width * 0.55f, 24f * sx), lobbyText, _small);

                if (!String.IsNullOrEmpty(lastError))
                    GUI.Label(new Rect(rightX - 10f * sx, topY - 34f * sx, itemW + 30f * sx, 30f * sx),
                        "ERROR  /  " + lastError, _small);
                else if (!String.IsNullOrEmpty(_feedback))
                    GUI.Label(new Rect(rightX - 10f * sx, topY - 34f * sx, itemW + 30f * sx, 30f * sx),
                        _feedback, _small);

                if (inLobby && lobbyId != 0)
                    GUI.Label(new Rect(rightX, topY + labels.Length * (itemH + gap),
                        itemW, 24f * sx), "LOBBY  " + lobbyId.ToString(), _small);
            }
            else if (_page == Page.Skins)
            {
                DrawSubPage("PLAYER SKINS", sx, selectedSkin, selectSkin);
            }
            else
            {
                DrawPublicLobbies(sx, publicLobbies);
            }

            GUI.EndGroup();
        }

        public void DrawSummerLink(
            bool inLobby, bool connected, string lobbyCode, string status,
            string selectedSkin, Action playGame, Action<int> createLobby,
            Action<string> joinLobby, Action quitGame)
        {
            if (!Visible) return;
            EnsureStyles();
            MenuCharacter.Show(selectedSkin);

            float sx = Mathf.Clamp(Screen.width / 1440f, 0.68f, 1.35f);
            float rightX = Screen.width * 0.735f;
            float topY = Screen.height * 0.705f - 51f * sx;
            float itemW = Screen.width * 0.245f;
            float itemH = 48f * sx;
            float gap = 3f * sx;

            GUI.matrix = Matrix4x4.identity;
            GUI.BeginGroup(new Rect(0f, 0f, Screen.width, Screen.height));

            if (_page == Page.SummerLinkJoin)
            {
                GUI.Label(new Rect(rightX, topY - 18f * sx, itemW, 34f * sx),
                    "JOIN A LOBBY", _heading);
                GUI.Label(new Rect(rightX, topY + 24f * sx, itemW, 22f * sx),
                    "LOBBY CODE", _small);
                GUI.SetNextControlName("SUMMERLINK_JOIN_CODE");
                _joinCode = GUI.TextField(
                    new Rect(rightX, topY + 51f * sx, itemW, 43f * sx),
                    _joinCode, 16, _codeField);
                _joinCode = NormalizeLobbyCode(_joinCode);

                if (GUI.Button(new Rect(rightX, topY + 105f * sx, itemW * 0.48f, 44f * sx),
                    "JOIN", _menu))
                {
                    if (_joinCode.Length >= 4)
                    {
                        if (joinLobby != null) joinLobby(_joinCode);
                        _page = Page.Main;
                        _feedback = "CONNECTING TO LOBBY...";
                    }
                    else
                    {
                        _feedback = "CHECK THE CODE";
                    }
                }
                if (GUI.Button(new Rect(rightX + itemW * 0.52f, topY + 105f * sx,
                    itemW * 0.48f, 44f * sx), "BACK", _quit))
                {
                    _page = Page.Main;
                    _feedback = String.Empty;
                }
                if (!String.IsNullOrEmpty(_feedback))
                    GUI.Label(new Rect(rightX, topY + 157f * sx, itemW, 26f * sx), _feedback, _small);
            }
            else
            {
                string[] labels;
                Action[] actions;
                if (inLobby)
                {
                    labels = new string[] { "PLAY", "QUIT" };
                    actions = new Action[] { playGame, quitGame };
                }
                else
                {
                    labels = new string[] {
                        "PLAY",
                        "CREATE LOBBY (" + _lobbyPlayerLimit.ToString(CultureInfo.InvariantCulture) + ")",
                        "JOIN WITH CODE",
                        "QUIT"
                    };
                    actions = new Action[] {
                        playGame,
                        delegate {
                            if (createLobby != null)
                            {
                                int requestedPlayerLimit = _lobbyPlayerLimit;
                                _lobbyCreateFeedback = "LOBBY REQUESTED: " +
                                    requestedPlayerLimit.ToString(CultureInfo.InvariantCulture) + " PLAYERS";
                                _lobbyCreateFeedbackUntil = Time.realtimeSinceStartup + 8f;
                                createLobby(requestedPlayerLimit);
                            }
                        },
                        delegate { _page = Page.SummerLinkJoin; _joinCode = String.Empty; _feedback = String.Empty; },
                        quitGame
                    };
                }

                Vector2 pivot = new Vector2(rightX + itemW * 0.5f, topY + itemH * 1.8f);
                GUIUtility.RotateAroundPivot(-7f, pivot);
                for (int i = 0; i < labels.Length; i++)
                {
                    Rect r = new Rect(rightX, topY + i * (itemH + gap), itemW, itemH);
                    GUIStyle style = labels[i] == "QUIT" ? _quit : _menu;
                    if (GUI.Button(r, labels[i], style))
                    {
                        if (actions[i] != null) actions[i]();
                    }
                }
                GUI.matrix = Matrix4x4.identity;

                float infoY = topY + labels.Length * (itemH + gap) + 4f * sx;
                if (!inLobby)
                {
                    float rowH = 27f * sx;
                    float stepW = 29f * sx;
                    float valueW = 108f * sx;
                    float controlsX = rightX + itemW - (stepW * 2f) - valueW - 8f * sx;
                    GUI.Label(new Rect(rightX, infoY, itemW * 0.40f, rowH),
                        "LOBBY SIZE", _small);
                    if (GUI.Button(new Rect(controlsX, infoY, stepW, rowH), "-", _gridButton))
                        _lobbyPlayerLimit = Math.Max(2, _lobbyPlayerLimit - 1);
                    GUI.Label(new Rect(controlsX + stepW + 2f * sx, infoY, valueW, rowH),
                        _lobbyPlayerLimit.ToString(CultureInfo.InvariantCulture) + " PLAYERS", _playerLimitValue);
                    if (GUI.Button(new Rect(controlsX + stepW + valueW + 4f * sx,
                        infoY, stepW, rowH), "+", _gridButton))
                        _lobbyPlayerLimit = Math.Min(200, _lobbyPlayerLimit + 1);
                    infoY += rowH + 3f * sx;
                }

                bool showLobbyCreateFeedback = !String.IsNullOrEmpty(_lobbyCreateFeedback) &&
                    Time.realtimeSinceStartup < _lobbyCreateFeedbackUntil;
                float detailsY = infoY;
                if (showLobbyCreateFeedback)
                {
                    GUI.Label(new Rect(rightX, detailsY, itemW, 25f * sx),
                        _lobbyCreateFeedback, _lobbyFeedbackStyle);
                    detailsY += 25f * sx;
                }

                if (inLobby && !String.IsNullOrEmpty(lobbyCode))
                {
                    GUI.Label(new Rect(rightX, detailsY, itemW, 18f * sx),
                        "LOBBY CODE", _small);
                    GUI.Label(new Rect(rightX, detailsY + 17f * sx, itemW, 34f * sx),
                        lobbyCode, _codeDisplay);
                    GUI.Label(new Rect(rightX, detailsY + 50f * sx, itemW, 20f * sx),
                        connected ? "FRIEND CONNECTED" : "WAITING FOR FRIEND", _small);
                }
                else if (!String.IsNullOrEmpty(status) && !showLobbyCreateFeedback)
                {
                    GUI.Label(new Rect(rightX, detailsY, itemW, 24f * sx),
                        FormatSummerLinkStatus(status), _small);
                }
            }

            GUI.EndGroup();
        }

        private static string FormatSummerLinkStatus(string status)
        {
            if (String.IsNullOrEmpty(status)) return String.Empty;
            if (status.IndexOf("Preparando um mundo novo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("Preparando uma sala", StringComparison.OrdinalIgnoreCase) >= 0)
                return "PREPARING LOBBY...";
            if (status.IndexOf("Aguardando o menu principal", StringComparison.OrdinalIgnoreCase) >= 0)
                return "WAITING FOR MAIN MENU...";
            if (status.IndexOf("Aguardando o sistema de salas", StringComparison.OrdinalIgnoreCase) >= 0)
                return "CONNECTING TO LOBBY SERVICE...";
            if (status.IndexOf("Preparando a entrada na sala", StringComparison.OrdinalIgnoreCase) >= 0)
                return "JOINING LOBBY...";
            if (status.IndexOf("Sala solicitada", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("Sala para ate", StringComparison.OrdinalIgnoreCase) >= 0)
                return "LOBBY REQUESTED. WAITING FOR STEAM...";
            if (status.IndexOf("Solicitacao enviada", StringComparison.OrdinalIgnoreCase) >= 0)
                return "REQUEST SENT. WAITING FOR LOBBY...";
            if (status.IndexOf("Mundo novo preparado", StringComparison.OrdinalIgnoreCase) >= 0)
                return "NEW WORLD READY. START A NEW GAME.";
            if (status.IndexOf("Codigo de sala invalido", StringComparison.OrdinalIgnoreCase) >= 0)
                return "INVALID LOBBY CODE. CHECK THE CODE.";
            if (status.IndexOf("Falha ao iniciar multiplayer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                status.IndexOf("Nao foi possivel", StringComparison.OrdinalIgnoreCase) >= 0)
                return "ACTION FAILED. CHECK THE LOG.";
            return "MULTIPLAYER WORKING...";
        }
        private static string NormalizeLobbyCode(string value)
        {
            if (String.IsNullOrEmpty(value)) return String.Empty;
            StringBuilder result = new StringBuilder(16);
            for (int i = 0; i < value.Length && result.Length < 16; i++)
            {
                char c = value[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') ||
                    (c >= '0' && c <= '9') || c == '_' || c == '-')
                    result.Append(c);
            }
            return result.ToString();
        }
        private void DrawSubPage(string title, float scale, string selectedSkin, Action<string> selectSkin)
        {
            // Compact skin grid in the lower-right corner: a "Skins" header button
            // (click it to go back) and 3 columns of small buttons.
            const int columns = 3;
            float w = 70f * scale;
            float h = 22f * scale;
            float gap = 2f * scale;
            int rows = (SkinKeys.Length + columns - 1) / columns;
            float gridW = columns * w + (columns - 1) * gap;
            float x0 = Screen.width * 0.5f;
            float headerY = Screen.height * 0.855f;
            float y0 = headerY + h + gap;

            if (GUI.Button(new Rect(x0, headerY, w, h), "Skins", _gridButton))
                _skinsOpen = !_skinsOpen;
            if (!_skinsOpen) return;

            string selected = String.IsNullOrEmpty(selectedSkin) ? "classic" : selectedSkin.ToLowerInvariant();
            for (int i = 0; i < SkinKeys.Length; i++)
            {
                int row = i / columns;
                int col = i % columns;
                Rect r = new Rect(x0 + col * (w + gap), y0 + row * (h + gap), w, h);
                bool active = selected == SkinKeys[i];
                if (GUI.Button(r, SkinNames[i], active ? _gridActive : _gridButton))
                {
                    if (selectSkin != null) selectSkin(SkinKeys[i]);
                }
            }
        }
        private void DrawPublicLobbies(float scale, Action refresh)
        {
            float x = Screen.width * 0.68f;
            float y = Screen.height * 0.34f;
            float w = Screen.width * 0.29f;
            GUI.Label(new Rect(x, y, w, 42f * scale), "PUBLIC LOBBIES", _heading);
            GUI.Label(new Rect(x, y + 54f * scale, w, 86f * scale),
                "STEAM LOBBY DISCOVERY IS NOT ENABLED YET. PRIVATE FRIEND INVITES ARE THE CURRENT TEST PATH.",
                _small);
            if (GUI.Button(new Rect(x, y + 160f * scale, w, 44f * scale), "REFRESH", _menu))
            {
                if (refresh != null) refresh();
                _feedback = "SEARCH REQUESTED";
            }
            if (GUI.Button(new Rect(x, y + 220f * scale, w, 44f * scale), "BACK", _menu))
            {
                _page = Page.Main;
                _feedback = String.Empty;
            }
        }

        private void EnsureStyles()
        {
            if (_ready) return;

            _clear = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _clear.SetPixel(0, 0, new Color(0f, 0f, 0f, 0f));
            _clear.Apply();

            _hover = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _hover.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.22f));
            _hover.Apply();

            _menu = MakeTextStyle(27, new Color(1f, 0.91f, 0.04f, 1f));
            _menuHot = MakeTextStyle(27, Color.white);
            _quit = MakeTextStyle(27, new Color(0.94f, 0.12f, 0.08f, 1f));
            _skinButton = new GUIStyle(GUI.skin.button);
            _skinButton.fontSize = 13;
            _skinButton.fontStyle = FontStyle.Bold;
            _skinButton.alignment = TextAnchor.MiddleCenter;

            _gridButton = new GUIStyle(GUI.skin.button);
            _gridButton.fontSize = 12;
            _gridButton.alignment = TextAnchor.MiddleCenter;
            _gridButton.padding = new RectOffset(2, 2, 0, 0);
            _gridActive = new GUIStyle(_gridButton);
            _gridActive.fontStyle = FontStyle.Bold;
            _gridActive.normal.textColor = new Color(1f, 0.91f, 0.04f, 1f);
            _gridActive.hover.textColor = new Color(1f, 0.91f, 0.04f, 1f);
            _gridActive.active.textColor = new Color(1f, 0.91f, 0.04f, 1f);

            _small = new GUIStyle(GUI.skin.label);
            _small.fontSize = 11;
            _small.fontStyle = FontStyle.Bold;
            _small.normal.textColor = new Color(0.90f, 0.91f, 0.88f, 0.95f);
            _small.wordWrap = true;
            _playerLimitValue = new GUIStyle(_small);
            _playerLimitValue.alignment = TextAnchor.MiddleCenter;
            _playerLimitValue.normal.textColor = new Color(1f, 0.91f, 0.04f, 1f);
            _lobbyFeedbackStyle = new GUIStyle(_small);
            _lobbyFeedbackStyle.fontSize = 13;
            _lobbyFeedbackStyle.alignment = TextAnchor.MiddleLeft;
            _lobbyFeedbackStyle.normal.textColor = new Color(1f, 0.91f, 0.04f, 1f);

            _heading = MakeTextStyle(22, Color.white);
            _codeField = new GUIStyle(GUI.skin.textField);
            _codeField.fontSize = 20;
            _codeField.fontStyle = FontStyle.Bold;
            _codeField.alignment = TextAnchor.MiddleCenter;
            _codeField.normal.textColor = Color.white;
            _codeDisplay = new GUIStyle(GUI.skin.label);
            _codeDisplay.fontSize = 25;
            _codeDisplay.fontStyle = FontStyle.Bold;
            _codeDisplay.alignment = TextAnchor.MiddleLeft;
            _codeDisplay.normal.textColor = new Color(1f, 0.91f, 0.04f, 1f);
            _ready = true;
        }

        private GUIStyle MakeTextStyle(int size, Color color)
        {
            GUIStyle s = new GUIStyle(GUI.skin.button);
            s.fontSize = size;
            s.fontStyle = FontStyle.Bold | FontStyle.Italic;
            s.alignment = TextAnchor.MiddleLeft;
            s.padding = new RectOffset(3, 2, 0, 0);
            s.normal.background = _clear;
            s.hover.background = _hover;
            s.active.background = _hover;
            s.focused.background = _clear;
            s.normal.textColor = color;
            s.hover.textColor = Color.white;
            s.active.textColor = Color.white;
            s.focused.textColor = color;
            return s;
        }
    }

    /// <summary>
    /// Diagnostic: once per session, ~5 s after the main menu first draws, writes the scene
    /// hierarchy (cameras, root objects, renderers, name matches) to
    /// %LocalAppData%\MSC-Coop\menu-scene-dump.txt so a custom menu scene can be planned.
    /// </summary>
    internal static class MenuSceneDump
    {
        private static bool _done;
        private static float _firstSeen = -1f;
        private static int _lines;
        private const int MaxLines = 2500;

        public static void Tick()
        {
            if (_done) return;
            float now = Time.realtimeSinceStartup;
            if (_firstSeen < 0f) { _firstSeen = now; return; }
            if (now - _firstSeen < 5f) return;
            _done = true;
            try { Dump(); }
            catch (Exception ex) { Debug.LogWarning("[MSC Coop] Menu scene dump failed: " + ex.Message); }
            try { Dump2(); }
            catch (Exception ex) { Debug.LogWarning("[MSC Coop] Menu scene dump 2 failed: " + ex.Message); }
        }

        private static void Line(StringBuilder sb, string s)
        {
            if (_lines++ < MaxLines) sb.AppendLine(s);
        }

        private static string PathOf(Transform t)
        {
            string p = t.name;
            int guard = 0;
            while (t.parent != null && guard++ < 16)
            {
                t = t.parent;
                p = t.name + "/" + p;
            }
            return p;
        }

        private static string V(Vector3 v)
        {
            return "(" + v.x.ToString("0.##") + "," + v.y.ToString("0.##") + "," + v.z.ToString("0.##") + ")";
        }

        private static void Dump()
        {
            StringBuilder sb = new StringBuilder();
            _lines = 0;
            Line(sb, "level=" + Application.loadedLevelName + " index=" + Application.loadedLevel +
                " levelCount=" + Application.levelCount + " unity=" + Application.unityVersion);
            Line(sb, "screen=" + Screen.width + "x" + Screen.height);

            Line(sb, "== Cameras ==");
            Camera[] cams = UnityEngine.Object.FindObjectsOfType<Camera>();
            for (int i = 0; i < cams.Length; i++)
            {
                Camera c = cams[i];
                if (c == null) continue;
                Line(sb, PathOf(c.transform) + " enabled=" + c.enabled + " pos=" + V(c.transform.position) +
                    " euler=" + V(c.transform.eulerAngles) + " fov=" + c.fieldOfView +
                    " depth=" + c.depth + " mask=" + c.cullingMask);
            }

            Line(sb, "== Root objects (children to depth 3) ==");
            Transform[] all = UnityEngine.Object.FindObjectsOfType<Transform>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].parent == null) Walk(sb, all[i], 0);
            }

            Line(sb, "== TextMesh content ==");
            TextMesh[] allTextMeshes = Resources.FindObjectsOfTypeAll<TextMesh>();
            for (int ti = 0; ti < allTextMeshes.Length && ti < 240; ti++)
            {
                TextMesh tm = allTextMeshes[ti];
                if (tm == null || String.IsNullOrEmpty(tm.text)) continue;
                string label = tm.text.Replace("\r", " ").Replace("\n", " ");
                if (label.Length > 160) label = label.Substring(0, 160);
                Line(sb, PathOf(tm.transform) + " enabled=" +
                    (tm.GetComponent<Renderer>() != null && tm.GetComponent<Renderer>().enabled) +
                    " text=[" + label + "]");
            }

            Line(sb, "== SkinnedMeshRenderers ==");
            SkinnedMeshRenderer[] skinned = UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>();
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer r = skinned[i];
                if (r == null) continue;
                Line(sb, PathOf(r.transform) + " mesh=" + (r.sharedMesh != null ? r.sharedMesh.name : "null") +
                    " enabled=" + r.enabled);
            }

            Line(sb, "== Name matches (player|char|satsuma|car|skin|menu|model), includes inactive/assets ==");
            GameObject[] gos = Resources.FindObjectsOfTypeAll<GameObject>();
            int shown = 0;
            for (int i = 0; i < gos.Length && shown < 300; i++)
            {
                GameObject g = gos[i];
                if (g == null) continue;
                string n = g.name.ToLowerInvariant();
                if (n.IndexOf("player") < 0 && n.IndexOf("char") < 0 && n.IndexOf("satsuma") < 0 &&
                    n.IndexOf("car") < 0 && n.IndexOf("skin") < 0 && n.IndexOf("menu") < 0 &&
                    n.IndexOf("model") < 0) continue;
                shown++;
                Line(sb, PathOf(g.transform) + " activeInHierarchy=" + g.activeInHierarchy +
                    " inScene=" + (g.hideFlags == HideFlags.None));
            }

            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MSC-Coop");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "menu-scene-dump.txt"), sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[MSC Coop] Menu scene dump written (" + _lines + " lines).");
        }

        private static void Dump2()
        {
            StringBuilder sb = new StringBuilder();
            _lines = 0;

            Line(sb, "== Animation components ==");
            Animation[] anims = UnityEngine.Object.FindObjectsOfType<Animation>();
            for (int i = 0; i < anims.Length && i < 60; i++)
            {
                Animation a = anims[i];
                if (a == null) continue;
                Line(sb, PathOf(a.transform) + " playing=" + a.isPlaying + " playAuto=" + a.playAutomatically +
                    " clips=" + a.GetClipCount());
                foreach (AnimationState s in a)
                {
                    Line(sb, "    clip=" + s.name + " len=" + s.length.ToString("0.##") + " wrap=" + s.wrapMode +
                        " enabled=" + s.enabled + " weight=" + s.weight.ToString("0.##"));
                }
            }

            Line(sb, "== KiljuBuyer Char ==");
            GameObject ch = GameObject.Find("BeerCamp/KiljuBuyer/Char");
            if (ch != null)
            {
                Line(sb, "pos=" + V(ch.transform.position) + " euler=" + V(ch.transform.eulerAngles) +
                    " scale=" + V(ch.transform.lossyScale));
                SkinnedMeshRenderer[] smr = ch.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smr.Length; i++)
                {
                    SkinnedMeshRenderer r = smr[i];
                    Line(sb, "renderer " + r.name + " bones=" + r.bones.Length +
                        " root=" + (r.rootBone != null ? r.rootBone.name : "null") + " size=" + V(r.bounds.size));
                    Material[] mats = r.sharedMaterials;
                    for (int j = 0; j < mats.Length; j++)
                    {
                        Material m = mats[j];
                        if (m == null) { Line(sb, "  mat=null"); continue; }
                        Texture tex = m.mainTexture;
                        Line(sb, "  mat=" + m.name + " shader=" + (m.shader != null ? m.shader.name : "null") +
                            " tex=" + (tex != null ? tex.name + " " + tex.width + "x" + tex.height : "null"));
                    }
                }
                Transform sk = ch.transform.Find("skeleton");
                if (sk != null) WalkNames(sb, sk, 0, 4);
            }

            Line(sb, "== MenuCar parts matching door|hood|bonnet|boot|trunk|lid ==");
            GameObject mc = GameObject.Find("Scene/Car/MenuCar");
            if (mc != null)
            {
                Transform[] ts = mc.GetComponentsInChildren<Transform>(true);
                int n = 0;
                for (int i = 0; i < ts.Length && n < 60; i++)
                {
                    string nm = ts[i].name.ToLowerInvariant();
                    if (nm.IndexOf("door") < 0 && nm.IndexOf("hood") < 0 && nm.IndexOf("bonnet") < 0 &&
                        nm.IndexOf("boot") < 0 && nm.IndexOf("trunk") < 0 && nm.IndexOf("lid") < 0) continue;
                    n++;
                    Line(sb, PathOf(ts[i]) + " localEuler=" + V(ts[i].localEulerAngles) + " localPos=" + V(ts[i].localPosition));
                }
                Line(sb, "== _Body children ==");
                Transform body = mc.transform.Find("_Body");
                if (body != null)
                {
                    for (int i = 0; i < body.childCount; i++)
                    {
                        Transform c = body.GetChild(i);
                        Line(sb, c.name + " localEuler=" + V(c.localEulerAngles) + " children=" + c.childCount);
                    }
                }
            }

            Line(sb, "== Textures (name filter) ==");
            Texture2D[] texs = Resources.FindObjectsOfTypeAll<Texture2D>();
            Line(sb, "total=" + texs.Length);
            string[] keys = new string[] { "shirt", "pant", "jean", "body", "skin", "head", "face", "hair",
                "player", "char", "npc", "cloth", "human", "kilju", "shoe", "trouser" };
            int shown = 0;
            for (int i = 0; i < texs.Length && shown < 200; i++)
            {
                Texture2D tx = texs[i];
                if (tx == null) continue;
                string tn = tx.name.ToLowerInvariant();
                bool hit = false;
                for (int k = 0; k < keys.Length; k++)
                {
                    if (tn.IndexOf(keys[k]) >= 0) { hit = true; break; }
                }
                if (!hit) continue;
                shown++;
                Line(sb, tx.name + " " + tx.width + "x" + tx.height);
            }

            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MSC-Coop");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "menu-scene-dump-2.txt"), sb.ToString(), new UTF8Encoding(false));
            Debug.Log("[MSC Coop] Menu scene dump 2 written (" + _lines + " lines).");
        }

        private static void WalkNames(StringBuilder sb, Transform t, int depth, int max)
        {
            if (_lines >= MaxLines) return;
            Line(sb, new String(' ', depth * 2) + t.name + " children=" + t.childCount);
            if (depth >= max) return;
            for (int i = 0; i < t.childCount; i++) WalkNames(sb, t.GetChild(i), depth + 1, max);
        }
        private static void Walk(StringBuilder sb, Transform t, int depth)
        {
            if (_lines >= MaxLines) return;
            StringBuilder comps = new StringBuilder();
            Component[] cs = t.GetComponents<Component>();
            for (int i = 0; i < cs.Length; i++)
            {
                if (cs[i] == null) continue;
                string tn = cs[i].GetType().Name;
                if (tn == "Transform") continue;
                if (comps.Length > 0) comps.Append(",");
                comps.Append(tn);
            }
            string indent = new String(' ', depth * 2);
            Line(sb, indent + t.name + " active=" + t.gameObject.activeSelf + " pos=" + V(t.position) +
                " children=" + t.childCount + (comps.Length > 0 ? " [" + comps + "]" : String.Empty));
            if (depth >= 3) return;
            for (int i = 0; i < t.childCount; i++) Walk(sb, t.GetChild(i), depth + 1);
        }
    }
    /// <summary>
    /// Puts a standing character (cloned from the game's own NPC rig) in front of the
    /// menu Satsuma while the co-op menu is shown, tints it per selected skin, and hides
    /// the paint swatches / engine graph. Position can be tuned live via
    /// %LocalAppData%\MSC-Coop\menu-char.ini (pos=x,y,z  rot=x,y,z  scale=mult).
    /// </summary>
    internal static class MenuCharacter
    {
        private static GameObject _clone;
        private static Vector3 _baseScale = Vector3.one;
        private static Vector2 _view = new Vector2(0.20f, 0.10f);
        private static float _height = 0.55f;
        private static float _dist = 5f;
        private static float _yaw = 0f;
        private static bool _armsDown = true;
        private static bool _headFix = true;
        private static bool _headAnim = false;
        private static bool _poseBind = true;
        private static readonly Dictionary<string, Vector3> BoneOffsets = new Dictionary<string, Vector3>();
        private static string _appliedSkin;
        private static float _nextTry;
        private static float _nextIni;
        private static DateTime _iniStamp = DateTime.MinValue;
        private static readonly List<GameObject> Disabled = new List<GameObject>();
        private static readonly string[] HiddenPaths =
            new string[] { "Scene/Quad 7", "InterfaceActive/ColorButtonsNew" };

        private static string IniPath()
        {
            return Path.Combine(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MSC-Coop"),
                "menu-char.ini");
        }

        public static void Show(string skin)
        {
            float now = Time.realtimeSinceStartup;
            try
            {
                if (_clone == null)
                {
                    if (now < _nextTry) return;
                    _nextTry = now + 1f;
                    Create();
                    if (_clone == null) return;
                }
                if (now >= _nextIni)
                {
                    _nextIni = now + 0.5f;
                    PollIni();
                }
                string key = String.IsNullOrEmpty(skin) ? "classic" : skin.ToLowerInvariant();
                if (!String.Equals(_appliedSkin, key, StringComparison.Ordinal)) ApplySkin(key);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Menu character: " + ex.Message);
                _nextTry = now + 5f;
            }
        }

        public static void Hide()
        {
            if (_clone == null && Disabled.Count == 0) return;
            try
            {
                if (_clone != null) UnityEngine.Object.Destroy(_clone);
                for (int i = 0; i < Disabled.Count; i++)
                {
                    if (Disabled[i] != null) Disabled[i].SetActive(true);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Menu character hide: " + ex.Message);
            }
            _clone = null;
            _appliedSkin = null;
            Disabled.Clear();
        }

        private static void Create()
        {
            GameObject src = GameObject.Find("BeerCamp/KiljuBuyer/Char");
            if (src == null)
            {
                Debug.Log("[MSC Coop] Menu character source not found.");
                return;
            }

            GameObject c = (GameObject)UnityEngine.Object.Instantiate(src);
            c.name = "MscCoopMenuCharacter";
            Transform chair = c.transform.Find("ChairPlastic");
            if (chair != null) UnityEngine.Object.Destroy(chair.gameObject);
            c.transform.parent = null;
            _baseScale = src.transform.lossyScale;
            _clone = c;
            c.SetActive(true);

            for (int i = 0; i < HiddenPaths.Length; i++)
            {
                GameObject w = GameObject.Find(HiddenPaths[i]);
                if (w != null && w.activeSelf)
                {
                    w.SetActive(false);
                    Disabled.Add(w);
                }
            }

            _iniStamp = DateTime.MinValue;
            PollIni();
            LogBonesAndTextures();
            Debug.Log("[MSC Coop] Menu character created (layer " + c.layer + ", base scale " + V(_baseScale) + ").");
        }

        private static string V(Vector3 v)
        {
            return "(" + v.x.ToString("0.##") + "," + v.y.ToString("0.##") + "," + v.z.ToString("0.##") + ")";
        }

        private static Transform Bone(string name)
        {
            if (_clone == null) return null;
            SkinnedMeshRenderer r = FirstOf<SkinnedMeshRenderer>();
            if (r == null) return null;
            Transform[] bs = r.bones;
            for (int i = 0; i < bs.Length; i++)
            {
                if (bs[i] != null && String.Equals(bs[i].name, name, StringComparison.OrdinalIgnoreCase)) return bs[i];
            }
            return null;
        }

        private static Camera MenuCamera()
        {
            if (Camera.main != null) return Camera.main;
            Camera[] cs = Camera.allCameras;
            return cs.Length > 0 ? cs[0] : null;
        }

        private static float SignedYaw(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            if (a.sqrMagnitude < 0.000001f || b.sqrMagnitude < 0.000001f) return 0f;
            a.Normalize(); b.Normalize();
            return Mathf.Atan2(Vector3.Dot(Vector3.Cross(a, b), Vector3.up), Vector3.Dot(a, b)) * Mathf.Rad2Deg;
        }

        private static void LowerArm(string shoulderName, string handName)
        {
            Transform sh = Bone(shoulderName);
            Transform hand = Bone(handName);
            Transform spine = Bone("spine_upper");
            if (sh == null || hand == null) return;
            Vector3 cur = hand.position - sh.position;
            if (cur.sqrMagnitude < 0.00000001f) return;
            Vector3 outward = hand.position - (spine != null ? spine.position : sh.position);
            outward.y = 0f;
            outward = outward.sqrMagnitude > 0.00000001f ? outward.normalized : Vector3.zero;
            Vector3 target = (Vector3.down + outward * 0.12f).normalized;
            sh.rotation = Quaternion.FromToRotation(cur.normalized, target) * sh.rotation;
        }

        /// <summary>
        /// Rebuilds the whole pose: bind pose, then works out which way is "up" from the
        /// head and ankle bones, stands the body upright, turns it to face the camera,
        /// lowers the arms, applies ini bone offsets and places it on screen.
        /// </summary>
        private static void Rebuild()
        {
            if (_clone == null) return;
            Transform root = _clone.transform;
            root.position = Vector3.zero;
            root.rotation = Quaternion.identity;
            root.localScale = _baseScale;
            Quaternion animRel = Quaternion.identity;
            bool haveRel = _headFix && CaptureAnimHead(out animRel);
            ApplyPose();

            Transform head = Bone("head");
            Transform al = Bone("ankle_left");
            Transform ar = Bone("ankle_right");
            Transform sl = Bone("shoulder_left");
            Transform sr = Bone("shoulder_right");
            if (_poseBind && head != null && al != null && ar != null)
            {
                Vector3 feet = (al.position + ar.position) * 0.5f;
                Vector3 bodyUp = head.position - feet;
                if (bodyUp.sqrMagnitude > 0.000001f)
                    root.rotation = Quaternion.FromToRotation(bodyUp.normalized, Vector3.up) * root.rotation;

                if (sl != null && sr != null)
                {
                    Vector3 right = sr.position - sl.position;
                    Vector3 forward = Vector3.Cross(right, Vector3.up);
                    Camera cam = MenuCamera();
                    Vector3 toCam = cam != null ? -cam.transform.forward : Vector3.back;
                    root.rotation = Quaternion.AngleAxis(SignedYaw(forward, toCam) + _yaw, Vector3.up) * root.rotation;
                }

                if (_armsDown)
                {
                    LowerArm("shoulder_left", "hand_left");
                    LowerArm("shoulder_right", "hand_right");
                }

                if (_headFix)
                {
                    Transform spineU = Bone("spine_upper");
                    bool done = false;
                    if (!_headAnim) done = FixHead(head);
                    if (!done && haveRel && spineU != null)
                    {
                        head.rotation = spineU.rotation * animRel;
                        Debug.Log("[MSC Coop] Head fix: used the original animation's head orientation.");
                    }
                }
            }
            ApplyOffsets();
            LayoutOnCamera();
        }

        // Samples the character's own idle animation once and returns the head's rotation
        // relative to the upper spine (how the game itself holds the head).
        private static bool CaptureAnimHead(out Quaternion rel)
        {
            rel = Quaternion.identity;
            try
            {
                Animation anim = FirstOf<Animation>();
                Transform head = Bone("head");
                Transform sp = Bone("spine_upper");
                if (anim == null || head == null || sp == null) return false;
                bool was = anim.enabled;
                anim.enabled = true;
                string name = anim.clip != null ? anim.clip.name : null;
                if (name == null)
                {
                    foreach (AnimationState st in anim) { name = st.name; break; }
                }
                if (name == null || anim[name] == null) { anim.enabled = was; return false; }
                AnimationState s = anim[name];
                s.enabled = true;
                s.weight = 1f;
                s.time = 0f;
                anim.Sample();
                rel = Quaternion.Inverse(sp.rotation) * head.rotation;
                s.enabled = false;
                anim.enabled = was;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Head anim capture failed: " + ex.Message);
                return false;
            }
        }

        // The model's bind pose has the head bent sideways. Find where the head's own vertices
        // sit relative to the neck pivot and swing the head bone until they point straight up.
        private static bool FixHead(Transform head)
        {
            SkinnedMeshRenderer r = FirstOf<SkinnedMeshRenderer>();
            if (r == null || r.sharedMesh == null || head == null) return false;
            Transform[] bones = r.bones;
            int hi = -1;
            for (int i = 0; i < bones.Length; i++) { if (bones[i] == head) { hi = i; break; } }
            if (hi < 0) return false;
            Mesh m = r.sharedMesh;
            Matrix4x4[] bp = m.bindposes;
            BoneWeight[] bw = m.boneWeights;
            Vector3[] vs = m.vertices;
            Debug.Log("[MSC Coop] Head fix: mesh vertices=" + vs.Length + " weights=" + bw.Length + " headBone=" + hi);
            if (hi >= bp.Length || bw.Length != vs.Length || vs.Length == 0) return false;

            Matrix4x4 M = head.localToWorldMatrix * bp[hi];
            Vector3 sum = Vector3.zero;
            int n = 0;
            for (int i = 0; i < vs.Length; i++)
            {
                if (bw[i].boneIndex0 == hi && bw[i].weight0 > 0.3f)
                {
                    sum += M.MultiplyPoint3x4(vs[i]);
                    n++;
                }
            }
            if (n < 20) { Debug.Log("[MSC Coop] Head fix: only " + n + " head vertices found."); return false; }

            // Pivot = base of the neck (between the collar bones). The head swings up around it.
            Transform cl = Bone("collar_left");
            Transform cr = Bone("collar_right");
            Transform su = Bone("spine_upper");
            Vector3 pivot = (cl != null && cr != null) ? (cl.position + cr.position) * 0.5f
                          : (su != null ? su.position : head.position);
            Vector3 centroid = sum / n;
            Vector3 d = centroid - pivot;
            if (d.sqrMagnitude < 0.000001f) return false;
            float ang = Vector3.Angle(d.normalized, Vector3.up);
            Quaternion q = Quaternion.FromToRotation(d.normalized, Vector3.up);
            Vector3 hp = head.position;
            head.rotation = q * head.rotation;
            head.position = pivot + q * (hp - pivot);
            Debug.Log("[MSC Coop] Head fix: " + n + " vertices, swung " + ang.ToString("0.#") + " deg around the neck base, distance " + d.magnitude.ToString("0.###"));
            return true;
        }

        private static void LayoutOnCamera()
        {
            if (_clone == null) return;
            Transform root = _clone.transform;
            Camera cam = MenuCamera();
            Transform head = Bone("head");
            Transform al = Bone("ankle_left");
            Transform ar = Bone("ankle_right");
            if (cam == null || head == null || al == null || ar == null)
            {
                root.position = new Vector3(-1.3f, -1.9f, -6.5f);
                return;
            }

            Vector3 footTarget = cam.ViewportToWorldPoint(new Vector3(_view.x, _view.y, _dist));
            Vector3 topTarget = cam.ViewportToWorldPoint(new Vector3(_view.x, _view.y + _height, _dist));
            float targetH = Mathf.Abs(topTarget.y - footTarget.y);
            float bodyH = head.position.y - Mathf.Min(al.position.y, ar.position.y);
            if (bodyH < 0.0001f || targetH < 0.0001f) return;

            float s = targetH / (bodyH * 1.22f);
            root.localScale = root.localScale * s;

            Vector3 ankleMid = (al.position + ar.position) * 0.5f;
            float soleY = Mathf.Min(al.position.y, ar.position.y) - 0.06f * bodyH * s;
            root.position += new Vector3(footTarget.x - ankleMid.x, footTarget.y - soleY, footTarget.z - ankleMid.z);

            Debug.Log("[MSC Coop] Menu character layout: bodyH=" + bodyH.ToString("0.###") + " scale=" + s.ToString("0.###") +
                " foot=" + V(footTarget) + " cam=" + V(cam.transform.position));
        }

        private static void PollIni()
        {
            string path = IniPath();
            if (File.Exists(path) && File.ReadAllText(path).IndexOf("v=2", StringComparison.Ordinal) < 0)
                File.Delete(path);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,
                    "v=2\r\n" +
                    "# view = posicao dos pes na tela (0..1): x,y (0,0 = canto inferior esquerdo)\r\n" +
                    "view=0.20,0.10\r\n" +
                    "# height = altura do personagem em fracao da tela\r\n" +
                    "height=0.55\r\n" +
                    "# dist = distancia da camera (so afeta a perspectiva)\r\n" +
                    "dist=5\r\n" +
                    "# yaw = giro extra em graus (use 180 se ele estiver de costas)\r\n" +
                    "yaw=0\r\n" +
                    "# arms = 1 baixa os bracos, 0 deixa em T\r\n" +
                    "arms=1\r\n" +
                    "# bone.NOME=x,y,z  (rotacao extra de um osso)\r\n",
                    new UTF8Encoding(false));
            }
            DateTime stamp = File.GetLastWriteTimeUtc(path);
            if (stamp == _iniStamp) return;
            _iniStamp = stamp;

            BoneOffsets.Clear();
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string[] parts = line.Substring(eq + 1).Split(',');
                try
                {
                    if (key == "view" && parts.Length == 2) _view = new Vector2(F(parts[0]), F(parts[1]));
                    else if (key == "height" && parts.Length == 1) _height = F(parts[0]);
                    else if (key == "dist" && parts.Length == 1) _dist = F(parts[0]);
                    else if (key == "yaw" && parts.Length == 1) _yaw = F(parts[0]);
                    else if (key == "arms" && parts.Length == 1) _armsDown = F(parts[0]) > 0.5f;
                    else if (key == "headfix" && parts.Length == 1) _headFix = F(parts[0]) > 0.5f;
                    else if (key == "headanim" && parts.Length == 1) _headAnim = F(parts[0]) > 0.5f;
                    else if (key == "pose") _poseBind = !parts[0].Trim().ToLowerInvariant().StartsWith("anim");
                    else if (key.StartsWith("bone.") && parts.Length == 3)
                        BoneOffsets[key.Substring(5)] = new Vector3(F(parts[0]), F(parts[1]), F(parts[2]));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[MSC Coop] menu-char.ini line ignored: " + line + " (" + ex.Message + ")");
                }
            }
            Rebuild();
            Debug.Log("[MSC Coop] Menu character placement: view=" + _view.x + "," + _view.y + " height=" + _height + " dist=" + _dist + " yaw=" + _yaw + " arms=" + _armsDown);
        }

        private static T FirstOf<T>() where T : Component
        {
            T[] all = _clone.GetComponentsInChildren<T>(true);
            return all.Length > 0 ? all[0] : null;
        }
        private static int DepthOf(Transform t)
        {
            int d = 0;
            while (t != null && t.parent != null && d < 64) { t = t.parent; d++; }
            return d;
        }

        /// <summary>
        /// Stops the seated "breathe" animation and puts every bone back into the mesh's own
        /// bind pose (the pose it was modelled in), then applies per-bone rotation offsets
        /// from menu-char.ini (bone.NAME=x,y,z).
        /// </summary>
        private static void ApplyPose()
        {
            if (_clone == null) return;
            Animation anim = FirstOf<Animation>();
            SkinnedMeshRenderer r = FirstOf<SkinnedMeshRenderer>();
            if (!_poseBind)
            {
                if (anim != null) { anim.enabled = true; anim.Play(); }
                return;
            }
            if (anim != null) { anim.Stop(); anim.enabled = false; }
            if (r == null || r.sharedMesh == null) return;

            Transform[] bones = r.bones;
            Matrix4x4[] bp = r.sharedMesh.bindposes;
            if (bones.Length != bp.Length) return;

            int[] keys = new int[bones.Length];
            int[] order = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++) { keys[i] = DepthOf(bones[i]); order[i] = i; }
            Array.Sort(keys, order);

            Matrix4x4 rendererToWorld = r.transform.localToWorldMatrix;
            for (int k = 0; k < order.Length; k++)
            {
                int idx = order[k];
                Transform b = bones[idx];
                if (b == null) continue;
                Matrix4x4 m = rendererToWorld * bp[idx].inverse;
                Vector3 fwd = (Vector3)m.GetColumn(2);
                Vector3 up = (Vector3)m.GetColumn(1);
                if (fwd.sqrMagnitude < 0.0001f || up.sqrMagnitude < 0.0001f) continue;
                b.position = (Vector3)m.GetColumn(3);
                b.rotation = Quaternion.LookRotation(fwd, up);
            }
        }

        private static void ApplyOffsets()
        {
            SkinnedMeshRenderer r = FirstOf<SkinnedMeshRenderer>();
            if (r == null) return;
            Transform[] bones = r.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                Vector3 off;
                if (BoneOffsets.TryGetValue(bones[i].name.ToLowerInvariant(), out off))
                    bones[i].localRotation = bones[i].localRotation * Quaternion.Euler(off);
            }
        }

        private static void LogBonesAndTextures()
        {
            SkinnedMeshRenderer r = FirstOf<SkinnedMeshRenderer>();
            if (r == null) return;
            StringBuilder sb = new StringBuilder();
            Transform[] bones = r.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                sb.AppendLine("  " + bones[i].name + " <- " +
                    (bones[i].parent != null ? bones[i].parent.name : "null") +
                    " localEuler=" + V(bones[i].localEulerAngles));
            }
            Debug.Log("[MSC Coop] Menu character bones (after pose):\n" + sb);

            try
            {
                string dir = Path.Combine(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MSC-Coop"), "char-tex");
                Directory.CreateDirectory(dir);
                Material[] ms = r.sharedMaterials;
                for (int j = 0; j < ms.Length; j++)
                {
                    if (ms[j] == null || ms[j].mainTexture == null) continue;
                    SavePng(ms[j].mainTexture, Path.Combine(dir, ms[j].mainTexture.name + ".png"));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Texture dump failed: " + ex.Message);
            }
        }

        private static void SavePng(Texture tex, string path)
        {
            if (File.Exists(path)) return;
            RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0);
            Graphics.Blit(tex, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D t2 = new Texture2D(tex.width, tex.height, TextureFormat.ARGB32, false);
            t2.ReadPixels(new Rect(0f, 0f, tex.width, tex.height), 0, 0);
            t2.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(path, t2.EncodeToPNG());
            UnityEngine.Object.Destroy(t2);
        }
        private static float F(string s)
        {
            return float.Parse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture);
        }

        private static Color32[] _shirtPx;
        private static int _shirtW;
        private static int _shirtH;
        private static Texture2D _shirtGen;

        private static Texture2D ReadableCopy(Texture tex)
        {
            RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0);
            Graphics.Blit(tex, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D t2 = new Texture2D(tex.width, tex.height, TextureFormat.ARGB32, false);
            t2.ReadPixels(new Rect(0f, 0f, tex.width, tex.height), 0, 0);
            t2.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return t2;
        }

        // Turns the game's bare-skin torso texture into a plain t-shirt of the given colour.
        // The two hand areas of the texture keep their skin.
        private static Texture2D MakeShirt(Color shirt)
        {
            int w = _shirtW, h = _shirtH;
            Color32[] px = new Color32[_shirtPx.Length];
            for (int y = 0; y < h; y++)
            {
                float vTop = 1f - (y / (float)h);
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    float u = x / (float)w;
                    Color32 s = _shirtPx[i];
                    bool hand = (u > 0.60f && u < 0.93f && vTop < 0.23f) ||
                                (u > 0.66f && u < 0.97f && vTop > 0.64f);
                    if (hand) { px[i] = s; continue; }
                    float lum = (s.r + s.g + s.b) / 765f;
                    float k = 0.55f + 0.6f * lum;
                    px[i] = new Color32(
                        (byte)Mathf.Clamp(shirt.r * k * 255f, 0f, 255f),
                        (byte)Mathf.Clamp(shirt.g * k * 255f, 0f, 255f),
                        (byte)Mathf.Clamp(shirt.b * k * 255f, 0f, 255f), 255);
                }
            }
            if (_shirtGen != null) UnityEngine.Object.Destroy(_shirtGen);
            Texture2D t = new Texture2D(w, h, TextureFormat.ARGB32, false);
            t.SetPixels32(px);
            t.Apply();
            _shirtGen = t;
            return t;
        }

        private static void ApplySkin(string key)
        {
            Color shirt = new Color(0.10f, 0.42f, 0.95f);
            Color pants = Color.white;
            switch (key)
            {
                case "mechanic": shirt = new Color(0.95f, 0.55f, 0.10f); pants = new Color(0.60f, 0.65f, 0.85f); break;
                case "rally": shirt = new Color(0.85f, 0.12f, 0.10f); pants = new Color(0.45f, 0.45f, 0.55f); break;
                case "casual": shirt = new Color(0.25f, 0.75f, 0.30f); pants = new Color(1.00f, 0.90f, 0.70f); break;
                case "dark": shirt = new Color(0.14f, 0.14f, 0.16f); pants = new Color(0.22f, 0.22f, 0.25f); break;
            }

            SkinnedMeshRenderer[] rs = _clone.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                Material[] ms = rs[i].materials;
                for (int j = 0; j < ms.Length; j++)
                {
                    if (ms[j] == null) continue;
                    string n = ms[j].name.ToLowerInvariant();
                    if (n.IndexOf("shirt") >= 0)
                    {
                        if (_shirtPx == null && ms[j].mainTexture != null)
                        {
                            Texture2D src = ReadableCopy(ms[j].mainTexture);
                            _shirtPx = src.GetPixels32();
                            _shirtW = src.width;
                            _shirtH = src.height;
                            UnityEngine.Object.Destroy(src);
                        }
                        if (_shirtPx != null)
                        {
                            ms[j].mainTexture = MakeShirt(shirt);
                            ms[j].color = Color.white;
                        }
                        else ms[j].color = shirt;
                    }
                    else if (n.IndexOf("pants") >= 0) ms[j].color = pants;
                }
            }
            _appliedSkin = key;
            Debug.Log("[MSC Coop] Menu character skin: " + key);
        }
    }
    /// <summary>
    /// Suppresses third-party IMGUI on the title screen while SummerLink owns the menu.
    /// SummerLink wraps its own drawing in an allow-scope, so its controls remain visible.
    /// </summary>
    internal static class SummerLinkMenuGuiFilter
    {
        private static HarmonyInstance _harmony;
        private static bool _active;
        private static bool _menuButtonsActive;
        private static bool _drawingSummerLinkUi;
        private static bool _ready;
        private static int _patchCount;

        public static void SetActive(bool active, bool filterMainMenuButtons)
        {
            _active = active;
            _menuButtonsActive = active && filterMainMenuButtons;
            if (active) EnsurePatched();
        }

        public static void BeginSummerLinkUi()
        {
            _drawingSummerLinkUi = true;
        }

        public static void EndSummerLinkUi()
        {
            _drawingSummerLinkUi = false;
        }

        private static bool ShouldAllowGuiElement()
        {
            return !_active || !_menuButtonsActive || _drawingSummerLinkUi;
        }

        private static void EnsurePatched()
        {
            if (_ready) return;
            try
            {
                _harmony = HarmonyInstance.Create("SummerLink.MainMenuFilter.0227");
                MethodInfo prefix = typeof(SummerLinkMenuGuiFilter).GetMethod(
                    "ExternalGuiElementPrefix", BindingFlags.Static | BindingFlags.NonPublic);

                string[] guiMethods = new string[] {
                    "Button", "Label", "Box", "TextArea", "TextField", "PasswordField",
                    "Toggle", "SelectionGrid", "Toolbar", "RepeatButton", "Window",
                    "DrawTexture", "DrawTextureWithTexCoords", "DrawPreviewTexture",
                    "HorizontalSlider", "VerticalSlider", "HorizontalScrollbar", "VerticalScrollbar"
                };
                for (int i = 0; i < guiMethods.Length; i++)
                {
                    PatchAllOverloads(typeof(GUI), guiMethods[i], prefix);
                    PatchAllOverloads(typeof(GUILayout), guiMethods[i], prefix);
                }

                _ready = true;
                Debug.Log("[SummerLink] Main-menu UI isolation ready. Patched " +
                    _patchCount + " Unity GUI overload(s).");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[SummerLink] Main-menu UI isolation initialization failed: " + ex.Message);
            }
        }

        private static void PatchAllOverloads(Type owner, string name, MethodInfo prefix)
        {
            if (prefix == null) return;
            MethodInfo[] methods = owner.GetMethods(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (!String.Equals(method.Name, name, StringComparison.Ordinal)) continue;
                try
                {
                    _harmony.Patch(method, new HarmonyMethod(prefix), null, null);
                    _patchCount++;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SummerLink] Could not filter " + owner.Name + "." +
                        name + ": " + ex.Message);
                }
            }
        }

        private static bool ExternalGuiElementPrefix()
        {
            return ShouldAllowGuiElement();
        }

        public static bool IsBrandingForSceneFilter(string text)
        {
            return IsExternalMultiplayerBranding(text);
        }

        private static bool IsExternalMultiplayerBranding(string text)
        {
            if (String.IsNullOrEmpty(text)) return false;
            string value = NormalizeMenuText(text);
            return value.IndexOf("WRECKMP", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("PUBLIC TEST BRANCH", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("MACEEIKO DEVELOPMENT", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("FEATURES MAY BE MISSING OR BROKEN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("MSCLOADER", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("MODS FOLDER:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("MOP:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("CHANGELOG (V.", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("IMPORTAR ARQUIVOS DE MUSICAS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("MUSIC FILES", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("NAO IMPORTADO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   value.IndexOf("NOT IMPORTED", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string NormalizeMenuText(string text)
        {
            if (String.IsNullOrEmpty(text)) return String.Empty;
            string decomposed;
            try { decomposed = text.Trim().Normalize(NormalizationForm.FormD); }
            catch { return text.Trim().ToUpperInvariant(); }
            StringBuilder result = new StringBuilder(decomposed.Length);
            for (int i = 0; i < decomposed.Length; i++)
            {
                char c = decomposed[i];
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    result.Append(c);
            }
            return result.ToString().ToUpperInvariant();
        }
    }
    /// <summary>
    /// Hides WreckMP branding rendered as in-scene TextMesh labels, including
    /// the status/footer text that otherwise reappears after entering gameplay.
    /// </summary>
    internal static class SummerLinkSceneBrandingHider
    {
        private static readonly List<Renderer> Renderers = new List<Renderer>();
        private static readonly List<bool> RendererStates = new List<bool>();
        private static readonly Dictionary<Behaviour, bool> TextBehaviours =
            new Dictionary<Behaviour, bool>();
        private static readonly string[] TextComponentTypeNames = new string[]
        {
            "UnityEngine.UI.Text",
            "TMPro.TMP_Text",
            "TMPro.TextMeshPro",
            "TMPro.TextMeshProUGUI"
        };
        private static float _nextScan;

        public static void Apply(bool hide)
        {
            if (!hide)
            {
                Restore();
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (now < _nextScan) return;
            _nextScan = now + 0.25f;

            TextMesh[] meshes = UnityEngine.Object.FindObjectsOfType<TextMesh>();
            for (int i = 0; i < meshes.Length; i++)
            {
                TextMesh mesh = meshes[i];
                if (mesh == null ||
                    !SummerLinkMenuGuiFilter.IsBrandingForSceneFilter(mesh.text))
                    continue;

                Renderer renderer = mesh.GetComponent<Renderer>();
                if (renderer == null) continue;
                if (!Renderers.Contains(renderer))
                {
                    Renderers.Add(renderer);
                    RendererStates.Add(renderer.enabled);
                }
                renderer.enabled = false;
            }

            HideUnityTextComponents();
        }

        private static void HideUnityTextComponents()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int n = 0; n < TextComponentTypeNames.Length; n++)
            {
                Type textType = null;
                for (int a = 0; a < assemblies.Length && textType == null; a++)
                {
                    try { textType = assemblies[a].GetType(TextComponentTypeNames[n], false); }
                    catch { }
                }

                if (textType == null && n == 0)
                {
                    try { textType = Assembly.Load("UnityEngine.UI").GetType(TextComponentTypeNames[n], false); }
                    catch { }
                }
                if (textType == null) continue;

                PropertyInfo textProperty = textType.GetProperty("text",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (textProperty == null || !textProperty.CanRead ||
                    textProperty.PropertyType != typeof(string))
                    continue;

                UnityEngine.Object[] objects = null;
                try { objects = Resources.FindObjectsOfTypeAll(textType); }
                catch { }
                if (objects == null) continue;

                for (int i = 0; i < objects.Length; i++)
                {
                    Behaviour behaviour = objects[i] as Behaviour;
                    if (behaviour == null) continue;
                    string value = null;
                    try { value = textProperty.GetValue(behaviour, null) as string; }
                    catch { }
                    if (!SummerLinkMenuGuiFilter.IsBrandingForSceneFilter(value)) continue;

                    if (!TextBehaviours.ContainsKey(behaviour))
                        TextBehaviours.Add(behaviour, behaviour.enabled);
                    behaviour.enabled = false;
                }
            }
        }

        private static void Restore()
        {
            for (int i = 0; i < Renderers.Count; i++)
                if (Renderers[i] != null) Renderers[i].enabled = RendererStates[i];
            Renderers.Clear();
            RendererStates.Clear();

            foreach (KeyValuePair<Behaviour, bool> item in TextBehaviours)
                if (item.Key != null) item.Key.enabled = item.Value;
            TextBehaviours.Clear();
            _nextScan = 0f;
        }
    }
    /// <summary>
    /// Discreet in-game identity and beta notice for the SummerLink project.
    /// </summary>
    internal static class SummerLinkBrandingOverlay
    {
        private static GUIStyle _titleStyle;
        private static GUIStyle _betaStyle;
        private static bool _ready;

        public static void Draw(bool visible)
        {
            if (!visible || Screen.width < 240 || Screen.height < 160) return;
            EnsureStyles();
            float scale = Mathf.Clamp(Screen.width / 1440f, 0.68f, 1.20f);
            float width = Mathf.Min(420f * scale, Screen.width - 16f);
            float x = (Screen.width - width) * 0.5f;
            float y = Screen.height - 38f * scale;
            Matrix4x4 previousMatrix = GUI.matrix;
            Color previousColor = GUI.color;
            GUI.matrix = Matrix4x4.identity;
            GUI.color = Color.white;
            GUI.Label(new Rect(x, y, width, 17f * scale), "SUMMERLINK", _titleStyle);
            GUI.Label(new Rect(x, y + 17f * scale, width, 13f * scale),
                "BETA  |  IN DEVELOPMENT", _betaStyle);
            GUI.color = previousColor;
            GUI.matrix = previousMatrix;
        }

        private static void EnsureStyles()
        {
            if (_ready) return;
            _titleStyle = new GUIStyle(GUI.skin.label);
            _titleStyle.alignment = TextAnchor.MiddleCenter;
            _titleStyle.fontStyle = FontStyle.Bold;
            _titleStyle.fontSize = 12;
            _titleStyle.normal.textColor = new Color(0.94f, 0.93f, 0.89f, 0.78f);
            _betaStyle = new GUIStyle(GUI.skin.label);
            _betaStyle.alignment = TextAnchor.MiddleCenter;
            _betaStyle.fontStyle = FontStyle.Bold;
            _betaStyle.fontSize = 9;
            _betaStyle.normal.textColor = new Color(0.91f, 0.68f, 0.36f, 0.78f);
            _ready = true;
        }
    }
    /// <summary>
    /// Hides the original My Summer Car main-menu entries (CONTINUE, NEW GAME,
    /// CREDITS, QUIT) while the MSC Coop menu is drawn, and restores them afterwards.
    /// Only renderers/colliders are toggled; nothing is destroyed or deactivated.
    /// </summary>
    internal static class OriginalMenuHider
    {
        private static readonly string[] Labels = new string[] { "CONTINUE", "NEW GAME", "CREDITS", "QUIT", "PLAY", "NEWS", "CONTINUAR", "NOVO JOGO", "CREDITOS", "SAIR", "JOGAR", "NOTICIAS", "CONFIGURACOES", "OPCOES" };
        private static readonly List<Renderer> Renderers = new List<Renderer>();
        private static readonly List<bool> RendererStates = new List<bool>();
        private static readonly List<Collider> Colliders = new List<Collider>();
        private static readonly List<bool> ColliderStates = new List<bool>();
        private static bool _hidden;
        private static float _nextScan;

        public static void Apply(bool hide)
        {
            if (!hide)
            {
                MenuCharacter.Hide();
                if (_hidden) Restore();
                return;
            }

            float now = Time.realtimeSinceStartup;
            if (_hidden && now < _nextScan) return;
            _nextScan = now + 0.5f;
            _hidden = true;
            try { Scan(); }
            catch (Exception ex) { Debug.LogWarning("[MSC Coop] Original menu hide: " + ex.Message); }
        }

        private static bool IsOriginalLabel(string text)
        {
            string normalized = NormalizeMenuText(text);
            if (String.IsNullOrEmpty(normalized)) return false;
            for (int i = 0; i < Labels.Length; i++)
            {
                if (String.Equals(normalized, Labels[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string NormalizeMenuText(string text)
        {
            if (String.IsNullOrEmpty(text)) return String.Empty;
            string decomposed;
            try { decomposed = text.Trim().Normalize(NormalizationForm.FormD); }
            catch { return text.Trim().ToUpperInvariant(); }
            StringBuilder result = new StringBuilder(decomposed.Length);
            for (int i = 0; i < decomposed.Length; i++)
            {
                char c = decomposed[i];
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    result.Append(c);
            }
            return result.ToString().ToUpperInvariant();
        }
        private static void Scan()
        {
            TextMesh[] meshes = UnityEngine.Object.FindObjectsOfType<TextMesh>();
            for (int i = 0; i < meshes.Length; i++)
            {
                TextMesh mesh = meshes[i];
                if (mesh == null || !IsOriginalLabel(mesh.text)) continue;

                HideRenderer(mesh.GetComponent<Renderer>(), mesh);
                HideCollider(mesh.GetComponent<Collider>());
                Transform parent = mesh.transform.parent;
                if (parent != null) HideCollider(parent.GetComponent<Collider>());
            }
        }

        private static void HideRenderer(Renderer r, TextMesh source)
        {
            if (r == null) return;
            int index = Renderers.IndexOf(r);
            if (index < 0)
            {
                Renderers.Add(r);
                RendererStates.Add(r.enabled);
                Debug.Log("[MSC Coop] Hiding original menu item: " + PathOf(source.transform) + " (" + source.text + ")");
            }
            r.enabled = false;
        }

        private static void HideCollider(Collider c)
        {
            if (c == null) return;
            int index = Colliders.IndexOf(c);
            if (index < 0)
            {
                Colliders.Add(c);
                ColliderStates.Add(c.enabled);
            }
            c.enabled = false;
        }

        private static void Restore()
        {
            for (int i = 0; i < Renderers.Count; i++)
            {
                if (Renderers[i] != null) Renderers[i].enabled = RendererStates[i];
            }
            for (int i = 0; i < Colliders.Count; i++)
            {
                if (Colliders[i] != null) Colliders[i].enabled = ColliderStates[i];
            }
            Renderers.Clear();
            RendererStates.Clear();
            Colliders.Clear();
            ColliderStates.Clear();
            _hidden = false;
        }

        private static string PathOf(Transform t)
        {
            string p = t.name;
            int guard = 0;
            while (t.parent != null && guard++ < 12)
            {
                t = t.parent;
                p = t.name + "/" + p;
            }
            return p;
        }
    }
}

