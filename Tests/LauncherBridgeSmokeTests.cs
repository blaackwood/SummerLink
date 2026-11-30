using System;
using System.IO;
using System.Text;
using MscCoop.Plugin;

namespace UnityEngine
{
    public static class Debug
    {
        public static void LogWarning(string value) { }
        public static void Log(string value) { }
    }
}

internal static class LauncherBridgeSmokeTests
{
    private static int _passed;

    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        _passed++;
        Console.WriteLine("PASS: " + name);
    }

    private static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "MSC-Coop-IPC-Test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Inbox"));
            File.WriteAllText(Path.Combine(root, "profile.ini"), "skin=rally" + Environment.NewLine,
                new UTF8Encoding(false));

            LauncherBridge bridge = new LauncherBridge(root);
            Assert(bridge.SelectedSkin == "rally", "launcher profile skin is loaded");
            Assert(bridge.SetSelectedSkin("mechanic"), "in-game skin selector can persist a valid selection");
            Assert(File.ReadAllText(Path.Combine(root, "profile.ini")).IndexOf("skin=mechanic", StringComparison.Ordinal) >= 0,
                "in-game skin selection is saved to profile");
            Assert(!bridge.SetSelectedSkin("not-a-skin") && bridge.SelectedSkin == "mechanic",
                "invalid skin selection is rejected without overwriting profile");

            bool newWorld;
            int playerLimit;
            Assert(LauncherBridge.TryParseCreateLobbyCommand("CREATE_SUMMERLINK_LOBBY", out newWorld, out playerLimit) &&
                !newWorld && playerLimit == 4, "legacy lobby command keeps the default player limit");
            Assert(LauncherBridge.TryParseCreateLobbyCommand("CREATE_SUMMERLINK_LOBBY|8", out newWorld, out playerLimit) &&
                !newWorld && playerLimit == 8, "continue-world lobby command carries its selected player limit");
            Assert(LauncherBridge.TryParseCreateLobbyCommand("CREATE_SUMMERLINK_LOBBY_NEW|5", out newWorld, out playerLimit) &&
                newWorld && playerLimit == 5, "new-world lobby command carries its selected player limit");
            string inGameMenuCommand = LauncherBridge.BuildCreateLobbyCommand(12);
            Assert(inGameMenuCommand == "CREATE_SUMMERLINK_LOBBY|12",
                "in-game menu selection builds a lobby command with the chosen player limit");
            Assert(LauncherBridge.TryParseCreateLobbyCommand(inGameMenuCommand, out newWorld, out playerLimit) &&
                !newWorld && playerLimit == 12, "in-game menu player limit reaches the lobby command parser");
            Assert(LauncherBridge.BuildCreateLobbyCommand(2) == "CREATE_SUMMERLINK_LOBBY|2" &&
                LauncherBridge.BuildCreateLobbyCommand(200) == "CREATE_SUMMERLINK_LOBBY|200",
                "in-game menu command builder supports both player-limit boundaries");
            bool invalidPlayerLimitRejected = false;
            try { LauncherBridge.BuildCreateLobbyCommand(201); }
            catch (ArgumentOutOfRangeException) { invalidPlayerLimitRejected = true; }
            Assert(invalidPlayerLimitRejected, "in-game menu command builder rejects out-of-range player limits");
            Assert(!LauncherBridge.TryParseCreateLobbyCommand("CREATE_SUMMERLINK_LOBBY|1", out newWorld, out playerLimit),
                "lobby player limit below Steam minimum is rejected");
            Assert(!LauncherBridge.TryParseCreateLobbyCommand("CREATE_SUMMERLINK_LOBBY|201", out newWorld, out playerLimit),
                "lobby player limit above WreckMP maximum is rejected");
            Assert(!LauncherBridge.TryParseCreateLobbyCommand("CREATE_SUMMERLINK_LOBBY|4|5", out newWorld, out playerLimit),
                "malformed lobby player limit is rejected");

            string commandFile = Path.Combine(Path.Combine(root, "Inbox"), "0001-create.cmd");
            File.WriteAllText(commandFile, "CREATE_LOBBY", new UTF8Encoding(false));

            string received = String.Empty;
            bridge.Poll(0.25f, delegate(string command) { received = command; });
            Assert(received == "CREATE_LOBBY", "launcher command reaches registered handler");
            Assert(!File.Exists(commandFile), "processed launcher command is consumed");

            bridge.PublishStatus("Private lobby created", "Test Account", "123456789",
                "Host", "Friend", true, String.Empty);
            string status = File.ReadAllText(Path.Combine(root, "status.ini"));
            Assert(status.IndexOf("status=Private lobby created", StringComparison.Ordinal) >= 0,
                "session status is published for launcher");
            Assert(status.IndexOf("lobby_id=123456789", StringComparison.Ordinal) >= 0,
                "Steam lobby ID is published for direct joining");
            Assert(status.IndexOf("connected=1", StringComparison.Ordinal) >= 0,
                "peer connection state is published");

            File.WriteAllText(Path.Combine(root, "profile.ini"), "skin=dark" + Environment.NewLine,
                new UTF8Encoding(false));
            bridge.Poll(0.25f, delegate(string command) { });
            Assert(bridge.SelectedSkin == "dark", "live skin profile changes are detected");

            File.WriteAllText(Path.Combine(root, "profile.ini"), "skin=invalid-value" + Environment.NewLine,
                new UTF8Encoding(false));
            bridge.Poll(0.25f, delegate(string command) { });
            Assert(bridge.SelectedSkin == "classic", "unknown skin keys safely fall back to classic");

            Console.WriteLine("Completed: " + _passed + " launcher IPC checks passed.");
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}