using System;
using System.IO;
using System.Text;
using System.Globalization;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Small, local-only IPC bridge between the Windows launcher and the in-game mod.
    /// Steam itself stays inside My Summer Car; the launcher only queues requests.
    /// </summary>
    public sealed class LauncherBridge
    {
        private readonly string _root;
        private readonly string _inbox;
        private readonly string _statusPath;
        private readonly string _profilePath;
        private float _pollTimer;

        public string SelectedSkin { get; private set; }

        public const int DefaultLobbyPlayerLimit = 4;

        public static string BuildCreateLobbyCommand(int playerLimit)
        {
            if (playerLimit < 2 || playerLimit > 200)
                throw new ArgumentOutOfRangeException("playerLimit", "Lobby limit must be between 2 and 200.");
            return "CREATE_SUMMERLINK_LOBBY|" + playerLimit.ToString(CultureInfo.InvariantCulture);
        }

        public static bool TryParseCreateLobbyCommand(string command, out bool newWorld, out int playerLimit)
        {
            newWorld = false;
            playerLimit = DefaultLobbyPlayerLimit;
            if (String.IsNullOrEmpty(command) || command.Trim().Length == 0) return false;

            string value;
            const string continuePrefix = "CREATE_SUMMERLINK_LOBBY";
            const string newWorldPrefix = "CREATE_SUMMERLINK_LOBBY_NEW";

            string normalized = command.Trim();
            if (String.Equals(normalized, continuePrefix, StringComparison.OrdinalIgnoreCase))
                return true;
            if (String.Equals(normalized, newWorldPrefix, StringComparison.OrdinalIgnoreCase))
            {
                newWorld = true;
                return true;
            }

            if (normalized.StartsWith(newWorldPrefix + "|", StringComparison.OrdinalIgnoreCase))
            {
                newWorld = true;
                value = normalized.Substring(newWorldPrefix.Length + 1);
            }
            else if (normalized.StartsWith(continuePrefix + "|", StringComparison.OrdinalIgnoreCase))
            {
                value = normalized.Substring(continuePrefix.Length + 1);
            }
            else
            {
                return false;
            }

            if (value.Length == 0) return false;
            for (int i = 0; i < value.Length; i++)
                if (value[i] < '0' || value[i] > '9') return false;

            int parsed;
            if (!Int32.TryParse(value, out parsed) || parsed < 2 || parsed > 200)
                return false;

            playerLimit = parsed;
            return true;
        }

        public LauncherBridge()
            : this(null)
        {
        }

        public LauncherBridge(string rootOverride)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            _root = String.IsNullOrEmpty(rootOverride)
                ? Path.Combine(local, "MSC-Coop")
                : Path.GetFullPath(rootOverride);
            _inbox = Path.Combine(_root, "Inbox");
            _statusPath = Path.Combine(_root, "status.ini");
            _profilePath = Path.Combine(_root, "profile.ini");
            Directory.CreateDirectory(_inbox);
            SelectedSkin = ReadSelectedSkin();
        }

        public void Poll(float deltaTime, Action<string> handler)
        {
            if (handler == null) return;
            _pollTimer += deltaTime;
            if (_pollTimer < 0.20f) return;
            _pollTimer = 0f;

            string[] commands;
            try
            {
                commands = Directory.GetFiles(_inbox, "*.cmd");
                Array.Sort(commands, StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[MSC Coop] Launcher inbox: " + ex.Message);
                return;
            }

            int processed = 0;
            for (int i = 0; i < commands.Length && processed < 8; i++)
            {
                string file = commands[i];
                try
                {
                    FileInfo info = new FileInfo(file);
                    if (info.Length > 256)
                    {
                        File.Delete(file);
                        continue;
                    }

                    string command = File.ReadAllText(file, Encoding.UTF8).Trim();
                    File.Delete(file);
                    if (command.Length == 0) continue;

                    handler(command);
                    processed++;
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[MSC Coop] Launcher command failed: " + ex.Message);
                    try { if (File.Exists(file)) File.Delete(file); } catch { }
                }
            }

            string skin = ReadSelectedSkin();
            if (!String.Equals(skin, SelectedSkin, StringComparison.Ordinal))
            {
                SelectedSkin = skin;
                UnityEngine.Debug.Log("[MSC Coop] Launcher profile changed. Selected skin: " + skin);
            }
        }

        public void PublishStatus(string status, string account, string lobbyId,
            string role, string peer, bool connected, string lastError)
        {
            try
            {
                Directory.CreateDirectory(_root);
                string temp = _statusPath + ".tmp";
                StringBuilder builder = new StringBuilder();
                builder.AppendLine("version=0.2.16-dev");
                builder.AppendLine("status=" + Clean(status));
                builder.AppendLine("account=" + Clean(account));
                builder.AppendLine("lobby_id=" + Clean(lobbyId));
                builder.AppendLine("role=" + Clean(role));
                builder.AppendLine("peer=" + Clean(peer));
                builder.AppendLine("connected=" + (connected ? "1" : "0"));
                builder.AppendLine("skin=" + Clean(SelectedSkin));
                builder.AppendLine("last_error=" + Clean(lastError));
                File.WriteAllText(temp, builder.ToString(), new UTF8Encoding(false));

                if (File.Exists(_statusPath)) File.Delete(_statusPath);
                File.Move(temp, _statusPath);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[MSC Coop] Could not publish launcher status: " + ex.Message);
            }
        }

        public bool SetSelectedSkin(string value)
        {
            string skin = String.IsNullOrEmpty(value) ? String.Empty : value.Trim().ToLowerInvariant();
            if (skin != "classic" && skin != "mechanic" && skin != "rally" &&
                skin != "casual" && skin != "dark")
            {
                return false;
            }

            try
            {
                Directory.CreateDirectory(_root);
                string temp = _profilePath + ".tmp";
                File.WriteAllText(temp, "skin=" + skin + Environment.NewLine,
                    new UTF8Encoding(false));
                if (File.Exists(_profilePath)) File.Delete(_profilePath);
                File.Move(temp, _profilePath);
                SelectedSkin = skin;
                UnityEngine.Debug.Log("[MSC Coop] Player skin profile set to " + skin + ".");
                return true;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[MSC Coop] Could not save selected skin: " + ex.Message);
                return false;
            }
        }
        private string ReadSelectedSkin()
        {
            try
            {
                if (!File.Exists(_profilePath)) return "classic";
                string[] lines = File.ReadAllLines(_profilePath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (!line.StartsWith("skin=", StringComparison.OrdinalIgnoreCase)) continue;
                    string value = line.Substring(5).Trim().ToLowerInvariant();
                    if (value == "classic" || value == "mechanic" ||
                        value == "rally" || value == "casual" || value == "dark")
                    {
                        return value;
                    }
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[MSC Coop] Could not read launcher profile: " + ex.Message);
            }
            return "classic";
        }

        private static string Clean(string value)
        {
            if (String.IsNullOrEmpty(value)) return String.Empty;
            return value.Replace("\r", " ").Replace("\n", " ").Replace("=", ":");
        }
    }
}

