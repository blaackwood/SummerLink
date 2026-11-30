using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class SummerLinkUpdater
{
    private static int Main(string[] args)
    {
        string stage = null;
        string backup = null;
        try
        {
            if (args.Length == 2 && args[0] == "--verify") { VerifyPackage(args[1]); return 0; }
            if (args.Length != 5 || args[0] != "--apply")
                throw new ArgumentException("Uso: --apply <zip> <game-dir> <launcher-path> <launcher-pid>");
            string zip = Path.GetFullPath(args[1]);
            string game = Path.GetFullPath(args[2]);
            string launcher = Path.GetFullPath(args[3]);
            int launcherPid = Int32.Parse(args[4]);
            if (!File.Exists(zip) || !Directory.Exists(game))
                throw new IOException("Pacote ou pasta do jogo nao encontrados.");
            WaitForLauncher(launcherPid);
            if (Process.GetProcessesByName("mysummercar").Length > 0)
                throw new InvalidOperationException("Feche My Summer Car antes de atualizar.");

            VerifyPackage(zip);
            string root = Path.Combine(Path.GetTempPath(), "SummerLinkUpdate-" + Guid.NewGuid().ToString("N"));
            stage = Path.Combine(root, "stage");
            backup = Path.Combine(root, "backup");
            Directory.CreateDirectory(stage);
            Directory.CreateDirectory(backup);
            ZipFile.ExtractToDirectory(zip, stage);

            string[] relative = new string[] {
                Path.Combine("Mods", "MscCoop.dll"),
                Path.Combine("Mods", Path.Combine("References", "MscCoop.Protocol.dll")),
                Path.Combine("Launcher", "MSC-Coop-Launcher.exe")
            };
            string manifest = Path.Combine(stage, "manifest.sha256");
            if (!File.Exists(manifest)) throw new InvalidDataException("Manifesto de integridade ausente.");
            string[] lines = File.ReadAllLines(manifest);
            for (int i = 0; i < relative.Length; i++)
            {
                string source = Path.Combine(stage, relative[i]);
                if (!File.Exists(source)) throw new InvalidDataException("Arquivo ausente no pacote: " + relative[i]);
                string expected = FindHash(lines, relative[i].Replace('\\', '/'));
                if (expected == null || !String.Equals(expected, Hash(source), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Falha na verificacao SHA-256: " + relative[i]);
            }

            string[] targets = new string[] {
                Path.Combine(game, relative[0]),
                Path.Combine(game, relative[1]),
                launcher
            };
            for (int i = 0; i < targets.Length; i++)
            {
                if (!File.Exists(targets[i])) throw new IOException("Instalacao incompleta; arquivo alvo ausente: " + targets[i]);
                string old = Path.Combine(backup, i.ToString() + ".bak");
                File.Copy(targets[i], old, true);
            }

            try
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(targets[i]));
                    string temp = targets[i] + ".summerlink-new";
                    File.Copy(Path.Combine(stage, relative[i]), temp, true);
                    if (File.Exists(targets[i])) File.Delete(targets[i]);
                    File.Move(temp, targets[i]);
                }
            }
            catch
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    string old = Path.Combine(backup, i.ToString() + ".bak");
                    if (File.Exists(old))
                    {
                        if (File.Exists(targets[i])) File.Delete(targets[i]);
                        File.Copy(old, targets[i], true);
                    }
                }
                throw;
            }

            Process.Start(new ProcessStartInfo(launcher) { UseShellExecute = true });
            try { Directory.Delete(root, true); } catch { }
            try { File.Delete(zip); } catch { }
            return 0;
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "SummerLink-update-error.txt"),
                DateTime.Now.ToString("s") + Environment.NewLine + ex.ToString(), new UTF8Encoding(false)); } catch { }
            MessageBoxFallback(ex.Message);
            return 1;
        }
    }

    private static void VerifyPackage(string zipPath)
    {
        string[] allowed = new string[] { "Mods/MscCoop.dll", "Mods/References/MscCoop.Protocol.dll", "Launcher/MSC-Coop-Launcher.exe", "manifest.sha256" };
        using (FileStream fs = File.OpenRead(zipPath))
        using (ZipArchive archive = new ZipArchive(fs, ZipArchiveMode.Read, false))
        {
            for (int i = 0; i < archive.Entries.Count; i++)
            {
                string name = archive.Entries[i].FullName.Replace('\\', '/');
                bool isDirectory = name.EndsWith("/");
                if (isDirectory) name = name.TrimEnd('/');
                bool found = false;
                for (int j = 0; j < allowed.Length; j++) if (String.Equals(name, allowed[j], StringComparison.Ordinal)) found = true;
                if (!found) throw new InvalidDataException("Arquivo nao permitido no pacote: " + name);
                if (name.Contains("..") || name.StartsWith("/")) throw new InvalidDataException("Caminho ZIP inseguro.");
            }
            string temp = Path.Combine(Path.GetTempPath(), "SummerLink-verify-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                ZipFile.ExtractToDirectory(zipPath, temp);
                string[] relative = new string[] { Path.Combine("Mods", "MscCoop.dll"), Path.Combine("Mods", Path.Combine("References", "MscCoop.Protocol.dll")), Path.Combine("Launcher", "MSC-Coop-Launcher.exe") };
                string[] lines = File.ReadAllLines(Path.Combine(temp, "manifest.sha256"));
                for (int i = 0; i < relative.Length; i++)
                {
                    string expected = FindHash(lines, relative[i].Replace('\\', '/'));
                    string file = Path.Combine(temp, relative[i]);
                    if (!File.Exists(file) || expected == null || !String.Equals(expected, Hash(file), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("SHA-256 invalido: " + relative[i]);
                }
            }
            finally { try { Directory.Delete(temp, true); } catch { } }
        }
    }
    private static void WaitForLauncher(int pid)
    {
        try
        {
            Process p = Process.GetProcessById(pid);
            if (!p.WaitForExit(30000)) throw new TimeoutException("O launcher anterior ainda esta em execucao.");
        }
        catch (ArgumentException) { }
    }

    private static string FindHash(string[] lines, string name)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            string[] parts = lines[i].Trim().Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && String.Equals(parts[1].TrimStart('*'), name, StringComparison.OrdinalIgnoreCase))
                return parts[0];
        }
        return null;
    }

    private static string Hash(string path)
    {
        using (SHA256 sha = SHA256.Create())
        using (FileStream stream = File.OpenRead(path))
        {
            byte[] bytes = sha.ComputeHash(stream);
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < bytes.Length; i++) b.Append(bytes[i].ToString("x2"));
            return b.ToString();
        }
    }

    private static void MessageBoxFallback(string message)
    {
        try { MessageBox.Show(message, "SummerLink - atualizacao", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
    }
}



