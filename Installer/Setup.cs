using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("SummerLink Setup")]
[assembly: AssemblyDescription("Installer for SummerLink multiplayer for My Summer Car.")]
[assembly: AssemblyCompany("SummerLink Project")]
[assembly: AssemblyProduct("SummerLink")]
[assembly: AssemblyCopyright("Copyright (c) 2026 SummerLink contributors.")]
[assembly: AssemblyTrademark("SummerLink")]
[assembly: AssemblyVersion("0.2.35.0")]
[assembly: AssemblyFileVersion("0.2.35.0")]
[assembly: AssemblyInformationalVersion("0.2.35")]

namespace MscCoop.Setup
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool test = false;
            for (int i = 0; i < args.Length; i++)
                if (String.Equals(args[i], "--selftest", StringComparison.OrdinalIgnoreCase)) test = true;
            Application.Run(new SetupForm(test));
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly bool _test;
        private TextBox _path;
        private Label _status;
        private ProgressBar _progress;
        private RichTextBox _log;
        private Button _install;
        private Button _browse;
        private Button _close;
        private bool _running;

        public SetupForm(bool test)
        {
            _test = test;
            Text = "SummerLink Setup";
            try
            {
                using (Stream iconStream = typeof(SetupForm).Assembly.GetManifestResourceStream("SummerLink-icon.ico"))
                    if (iconStream != null) Icon = new Icon(iconStream);
            }
            catch { }
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(860, 560);
            BackColor = Color.FromArgb(16, 23, 32);
            ForeColor = Color.FromArgb(239, 243, 248);
            Font = new Font("Segoe UI", 9f);

            Panel brand = new Panel();
            brand.Location = new Point(0, 0);
            brand.Size = new Size(276, 560);
            brand.BackColor = Color.FromArgb(10, 16, 23);
            Controls.Add(brand);

            PictureBox logo = new PictureBox();
            logo.Location = new Point(24, 76);
            logo.Size = new Size(228, 228);
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            try
            {
                using (Stream stream = typeof(SetupForm).Assembly.GetManifestResourceStream("SummerLink-logo.png"))
                    if (stream != null) using (Image image = Image.FromStream(stream)) logo.Image = new Bitmap(image);
            }
            catch { }
            brand.Controls.Add(logo);

            Label brandName = new Label();
            brandName.Text = "SUMMERLINK";
            brandName.Font = new Font("Segoe UI", 19f, FontStyle.Bold);
            brandName.ForeColor = Color.White;
            brandName.TextAlign = ContentAlignment.MiddleCenter;
            brandName.Location = new Point(18, 326);
            brandName.Size = new Size(240, 38);
            brand.Controls.Add(brandName);

            Label brandSub = new Label();
            brandSub.Text = "MY SUMMER CAR MULTIPLAYER";
            brandSub.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            brandSub.ForeColor = Color.FromArgb(255, 211, 54);
            brandSub.TextAlign = ContentAlignment.MiddleCenter;
            brandSub.Location = new Point(18, 366);
            brandSub.Size = new Size(240, 24);
            brand.Controls.Add(brandSub);

            Label free = new Label();
            free.Text = "FREE  •  INDEPENDENT PROJECT";
            free.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            free.ForeColor = Color.FromArgb(155, 172, 190);
            free.TextAlign = ContentAlignment.MiddleCenter;
            free.Location = new Point(18, 416);
            free.Size = new Size(240, 24);
            brand.Controls.Add(free);

            Label beta = new Label();
            beta.Text = "BETA VERSION";
            beta.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            beta.ForeColor = Color.FromArgb(255, 176, 74);
            beta.TextAlign = ContentAlignment.MiddleCenter;
            beta.Location = new Point(18, 444);
            beta.Size = new Size(240, 24);
            brand.Controls.Add(beta);
            Label title = new Label();
            title.Text = "SUMMERLINK";
            title.Font = new Font("Segoe UI", 25f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(255, 211, 54);
            title.Location = new Point(316, 28);
            title.Size = new Size(500, 42);
            Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = test ? "Teste do instalador unificado (sem modificar o jogo)." :
                "Instalacao do SummerLink para My Summer Car.";
            subtitle.Location = new Point(318, 76);
            subtitle.Size = new Size(500, 28);
            subtitle.ForeColor = Color.FromArgb(166, 176, 188);
            Controls.Add(subtitle);

            Label pathLabel = new Label();
            pathLabel.Text = "MY SUMMER CAR INSTALLATION FOLDER";
            pathLabel.Location = new Point(318, 132);
            pathLabel.Size = new Size(500, 22);
            Controls.Add(pathLabel);

            _path = new TextBox();
            _path.Location = new Point(318, 160);
            _path.Size = new Size(400, 34);
            _path.BackColor = Color.FromArgb(29, 39, 51);
            _path.ForeColor = Color.White;
            _path.BorderStyle = BorderStyle.FixedSingle;
            _path.Text = Installer.FindGameDirectory() ?? String.Empty;
            Controls.Add(_path);

            _browse = new Button();
            _browse.Text = "BROWSE";
            _browse.Location = new Point(730, 159);
            _browse.Size = new Size(100, 36);
            _browse.FlatStyle = FlatStyle.Flat;
            _browse.BackColor = Color.FromArgb(44, 60, 77);
            _browse.ForeColor = Color.White;
            _browse.Click += BrowseClick;
            Controls.Add(_browse);

            _status = new Label();
            _status.Text = test ? "Preparando teste..." : "Pronto para instalar.";
            _status.Location = new Point(318, 214);
            _status.Size = new Size(510, 26);
            _status.ForeColor = Color.FromArgb(255, 211, 54);
            Controls.Add(_status);

            _progress = new ProgressBar();
            _progress.Location = new Point(318, 246);
            _progress.Size = new Size(512, 18);
            _progress.Style = ProgressBarStyle.Marquee;
            _progress.MarqueeAnimationSpeed = 0;
            Controls.Add(_progress);

            _log = new RichTextBox();
            _log.Location = new Point(318, 280);
            _log.Size = new Size(512, 174);
            _log.ReadOnly = true;
            _log.BorderStyle = BorderStyle.FixedSingle;
            _log.BackColor = Color.FromArgb(11, 17, 24);
            _log.ForeColor = Color.FromArgb(187, 201, 216);
            _log.Font = new Font("Consolas", 8.5f);
            Controls.Add(_log);

            _install = new Button();
            _install.Text = test ? "RUN TEST" : "INSTALL SUMMERLINK";
            _install.Location = new Point(548, 482);
            _install.Size = new Size(174, 42);
            _install.FlatStyle = FlatStyle.Flat;
            _install.BackColor = Color.FromArgb(181, 112, 32);
            _install.ForeColor = Color.White;
            _install.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _install.Click += InstallClick;
            Controls.Add(_install);

            _close = new Button();
            _close.Text = "CLOSE";
            _close.Location = new Point(734, 482);
            _close.Size = new Size(96, 42);
            _close.FlatStyle = FlatStyle.Flat;
            _close.BackColor = Color.FromArgb(44, 60, 77);
            _close.ForeColor = Color.White;
            _close.Click += delegate { if (!_running) Close(); };
            Controls.Add(_close);

            if (test)
            {
                _path.Enabled = false;
                _browse.Enabled = false;
                Shown += delegate { BeginInstall(); };
            }
        }

        private void BrowseClick(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Selecione a pasta que contem mysummercar.exe.";
                if (Directory.Exists(_path.Text)) dialog.SelectedPath = _path.Text;
                if (dialog.ShowDialog(this) == DialogResult.OK) _path.Text = dialog.SelectedPath;
            }
        }

        private void InstallClick(object sender, EventArgs e) { BeginInstall(); }

        private void BeginInstall()
        {
            if (_running) return;
            string target;
            if (_test)
                target = Path.Combine(Path.GetTempPath(), "MSC-Coop-Setup-Test-" + Guid.NewGuid().ToString("N"));
            else
            {
                target = (_path.Text ?? String.Empty).Trim().Trim('"');
                if (!Installer.IsGameFolder(target))
                {
                    MessageBox.Show(this, "Selecione a pasta correta do My Summer Car (ela precisa conter mysummercar.exe).",
                        "MSC Coop", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (Process.GetProcessesByName("mysummercar").Length > 0)
                {
                    MessageBox.Show(this, "Feche My Summer Car antes de instalar.", "MSC Coop",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            if (!_test)
            {
                try
                {
                    if (Installer.RequiresRemoteRuntime())
                    {
                        DialogResult consent = MessageBox.Show(this,
                            "Se for necessário baixar um pacote multiplayer personalizado, este instalador enviará o identificador MachineGuid do Windows aos servidores usados pelo WreckMP (maceeiko.dev ou mcos.b-cdn.net), por HTTPS. Esse identificador será enviado diretamente a esses servidores de terceiros, não aos servidores do SummerLink.\n\nSe não autorizar, a instalação será cancelada. Deseja continuar?",
                            "Download de componente de terceiros",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                        if (consent != DialogResult.Yes) return;
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Não foi possível verificar o pacote multiplayer deste computador. Nenhum download foi iniciado.\n\n" + ex.Message,
                        "Verificação de segurança", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            _running = true;
            _install.Enabled = false;
            _browse.Enabled = false;
            _path.Enabled = false;
            _close.Enabled = false;
            _close.Text = "Aguarde";
            _progress.MarqueeAnimationSpeed = 24;

            Thread worker = new Thread(delegate()
            {
                try
                {
                    Installer.Run(target, _test, Report);
                    Report(_test
                        ? "TESTE APROVADO. Nenhum arquivo do jogo ou save foi alterado."
                        : "INSTALACAO CONCLUIDA. Abra pelo atalho MSC Coop.");
                    Finish(true, null);
                }
                catch (Exception ex)
                {
                    Installer.WriteLog("ERRO: " + ex.ToString());
                    Report("Falha: " + System.Text.RegularExpressions.Regex.Replace(ex.Message ?? String.Empty, "Wreck\\s*-?\\s*MP", "componente multiplayer", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
                    Finish(false, ex);
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void Report(string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(Report), message); } catch { }
                return;
            }
            _status.Text = message;
            _log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        }

        private void Finish(bool ok, Exception error)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<bool, Exception>(Finish), ok, error); } catch { }
                return;
            }
            _running = false;
            _progress.MarqueeAnimationSpeed = 0;
            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Value = ok ? 100 : 0;
            _close.Enabled = true;
            _close.Text = "Fechar";
            if (ok)
            {
                _status.ForeColor = Color.FromArgb(102, 216, 110);
                _install.Text = _test ? "Teste aprovado" : "Instalado";
                _install.Enabled = false;
            }
            else
            {
                _status.ForeColor = Color.FromArgb(239, 103, 92);
                _install.Text = "Tentar novamente";
                _install.Enabled = true;
                _browse.Enabled = !_test;
                _path.Enabled = !_test;
                if (error != null && !_test)
                    MessageBox.Show(this, System.Text.RegularExpressions.Regex.Replace(error.Message ?? String.Empty, "Wreck\\s*-?\\s*MP", "componente multiplayer", System.Text.RegularExpressions.RegexOptions.IgnoreCase) + Environment.NewLine + Environment.NewLine +
                        "Backups ficam em AppData\\Local\\MSC-Coop\\Backups.",
                        "Falha na instalacao", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class Installer
    {
        public const string Version = "0.2.35";
        private const string LoaderHash = "aa160136dac36771140ac3024b29411291367980b7ddfe639d7cb789535b39ef";
        private const string RuntimeVersionEndpoint = "mods/ver?modid=BeerMPpublicrelease";
        private const string RuntimeDownloadEndpoint = "mods/BeerMPpublicrelease/download/";
        private const string RuntimeExpectedVersion = "0.2.15";
        private const string RuntimePackageHash = "a36d4b1ab736cfda67183fc6ea1099097ae725cec5e85d075b759e3d5fb4791e";
        private static string _logPath;
        private static Action<string> _report;

        public static bool IsGameFolder(string p)
        {
            return !String.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, "mysummercar.exe")) &&
                Directory.Exists(Path.Combine(p, "mysummercar_Data"));
        }

        public static string FindGameDirectory()
        {
            List<string> roots = new List<string>();
            try
            {
                object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (v != null) roots.Add(v.ToString().Replace('/', '\\'));
            }
            catch { }
            try
            {
                object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null);
                if (v != null) roots.Add(v.ToString());
            }
            catch { }
            roots.Add(@"C:\Program Files (x86)\Steam");
            roots.Add(@"C:\Program Files\Steam");

            List<string> libraries = new List<string>();
            for (int i = 0; i < roots.Count; i++)
            {
                if (String.IsNullOrEmpty(roots[i])) continue;
                libraries.Add(roots[i]);
                try
                {
                    string vdf = Path.Combine(roots[i], Path.Combine("steamapps", "libraryfolders.vdf"));
                    if (!File.Exists(vdf)) continue;
                    string[] lines = File.ReadAllLines(vdf);
                    for (int j = 0; j < lines.Length; j++)
                    {
                        int t = lines[j].IndexOf("\"path\"", StringComparison.OrdinalIgnoreCase);
                        if (t < 0) continue;
                        int q1 = lines[j].IndexOf('"', t + 6);
                        int q2 = q1 < 0 ? -1 : lines[j].IndexOf('"', q1 + 1);
                        if (q2 <= q1) continue;
                        string lib = lines[j].Substring(q1 + 1, q2 - q1 - 1).Replace("\\\\", "\\");
                        if (!String.IsNullOrEmpty(lib)) libraries.Add(lib);
                    }
                }
                catch { }
            }
            for (int i = 0; i < libraries.Count; i++)
            {
                string candidate = Path.Combine(libraries[i], Path.Combine("steamapps", Path.Combine("common", "My Summer Car")));
                if (IsGameFolder(candidate)) return Path.GetFullPath(candidate);
            }
            return null;
        }

        public static void Run(string game, bool test, Action<string> report)
        {
            _report = report;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appDir = test ? Path.Combine(game, "MSC-Coop-App") : Path.Combine(local, "MSC-Coop");
            Directory.CreateDirectory(appDir);
            _logPath = Path.Combine(appDir, test ? "selftest.log" : "setup.log");
            File.WriteAllText(_logPath, "MSC Coop Setup " + Version + Environment.NewLine, new UTF8Encoding(false));

            if (test)
            {
                Directory.CreateDirectory(Path.Combine(game, Path.Combine("mysummercar_Data", "Managed")));
                Directory.CreateDirectory(Path.Combine(game, Path.Combine("mysummercar_Data", "Plugins")));
                Directory.CreateDirectory(Path.Combine(game, "Mods"));
                File.WriteAllText(Path.Combine(game, "mysummercar.exe"), "TEST ONLY");
                File.WriteAllText(Path.Combine(game, "doorstop_config.ini"),
                    "[General]" + Environment.NewLine +
                    "enabled = true" + Environment.NewLine +
                    "target_assembly = mysummercar_Data\\Managed\\MSCLoader.Preloader.dll" + Environment.NewLine +
                    "[MSCLoader]" + Environment.NewLine +
                    "mods = GF" + Environment.NewLine +
                    "skipIntro = true" + Environment.NewLine +
                    "skipConfigScreen = true" + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            else if (!IsGameFolder(game))
                throw new InvalidOperationException("Pasta do My Summer Car invalida.");

            string work = Path.Combine(Path.GetTempPath(), "MSC-Coop-Setup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            string backup = test ? Path.Combine(work, "backup-test") :
                Path.Combine(local, Path.Combine("MSC-Coop", Path.Combine("Backups", "Pre-0.2.17-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"))));
            Directory.CreateDirectory(backup);

            try
            {
                Report("Preparando MSCLoader 1.4.2 (incluido neste instalador)...");
                string loaderZip = Path.Combine(work, "MSCLoader.zip");
                ExtractEmbedded("MSCLoader.zip", loaderZip);
                string h = Sha256(loaderZip);
                if (!String.Equals(h, LoaderHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("O hash do MSCLoader 1.4.2 embutido nao confere.");
                Log("MSCLoader_SHA256=" + h);

                string loaderRoot = Path.Combine(work, "MSCLoader");
                ExtractZip(loaderZip, loaderRoot, null, null, false, null);
                string savedSkipIntro = ReadIni(Path.Combine(game, "doorstop_config.ini"), "MSCLoader", "skipIntro");
                string savedSkipConfig = ReadIni(Path.Combine(game, "doorstop_config.ini"), "MSCLoader", "skipConfigScreen");
                InstallMscloader(game, loaderRoot, backup);
                CopyLoaderLicense(loaderRoot, appDir);

                string runtimeVersion = RuntimeExpectedVersion;
                string runtimeArchive = Path.Combine(work, "WreckMP-public.zip");
                string machineGuid = null;
                bool embeddedMatches = false;
                if (!test)
                {
                    machineGuid = GetMachineGuid();
                    Guid parsedMachineGuid;
                    if (String.IsNullOrEmpty(machineGuid) || !Guid.TryParse(machineGuid, out parsedMachineGuid))
                        throw new InvalidOperationException("O identificador local necessÃ¡rio para o pacote multiplayer estÃ¡ ausente ou invÃ¡lido.");
                    string embeddedBinding = GetEmbeddedMachineGuidHash();
                    string localBinding = Sha256Text("MSC-Coop-WreckMP-Installer|" + machineGuid);
                    embeddedMatches = String.Equals(localBinding, embeddedBinding, StringComparison.OrdinalIgnoreCase);
                    Log("WRECKMP_EMBEDDED_BINDING_MATCH=" + (embeddedMatches ? "TRUE" : "FALSE"));
                }
                else
                {
                    Log("SELFTEST_MACHINE_IDENTIFIER_ACCESS=FALSE");
                }

                // Sempre valida o WreckMP que esta dentro do executavel, para que
                // a integracao nao seja perdida silenciosamente em uma compilacao.
                ExtractEmbedded("WreckMP-Public.zip", runtimeArchive);
                string embeddedHash = Sha256(runtimeArchive);
                if (!String.Equals(embeddedHash, RuntimePackageHash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("A verificacao do componente multiplayer integrado falhou.");
                ValidateRuntimePackage(runtimeArchive, true);
                Log("WRECKMP_EMBEDDED_RESOURCE=PASS");

                string runtimePackageSource = null;
                string versionMismatch = null;
                if (test || embeddedMatches)
                {
                    Report(test
                        ? "Self-test: usando somente o pacote integrado; nenhuma conexão externa será iniciada."
                        : "Preparando o componente multiplayer do SummerLink...");
                    runtimePackageSource = test ? "selftest-embedded" : "embutido";
                }
                else
                {
                    // O WreckMP usa um pacote personalizado por computador. Em outra maquina,
                    // o instalador baixa a copia correspondente, sem exigir outro launcher/mod.
                    Report("Preparando o componente multiplayer " + runtimeVersion + " para este PC...");
                    try
                    {
                        string online = GetRuntimeVersion();
                        if (!String.Equals(online, runtimeVersion, StringComparison.OrdinalIgnoreCase))
                            versionMismatch = online;
                        else
                        {
                            Log("WRECKMP_MACHINE_GUID_TRANSFER_ATTEMPTED_OVER_HTTPS=TRUE");
                            DownloadRuntimePackage(machineGuid, runtimeArchive);
                            runtimePackageSource = "download";
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("Download do WreckMP falhou: " + ex.Message);
                        try { if (File.Exists(runtimeArchive)) File.Delete(runtimeArchive); } catch { }
                    }
                    if (versionMismatch != null)
                        throw new InvalidOperationException("O servidor do componente multiplayer publica a versao " + versionMismatch +
                            ", mas este MSC Coop foi testado com a " + runtimeVersion + ". Peca um setup atualizado.");
                    if (runtimePackageSource == null)
                    {
                        if (embeddedMatches)
                        {
                            Report("Download indisponivel; restaurando o componente multiplayer integrado...");
                            ExtractEmbedded("WreckMP-Public.zip", runtimeArchive);
                            runtimePackageSource = "embutido";
                        }
                        else
                        {
                            throw new InvalidOperationException("O pacote multiplayer deste computador nao pode ser obtido. Verifique a conexao com a internet e tente novamente.");
                        }
                    }
                }
                string runtimePackageHash = Sha256(runtimeArchive);
                Log("WreckMP_PACKAGE_SOURCE=" + runtimePackageSource);
                Log("WreckMP_PACKAGE_SHA256=" + runtimePackageHash);
                InstallRuntimePackage(game, runtimeArchive, backup);

                Report("Instalando MSC Coop...");
                string mods = Path.Combine(game, "Mods");
                Directory.CreateDirectory(mods);
                Directory.CreateDirectory(Path.Combine(mods, "References"));
                CopyResource("MscCoop.Plugin.dll", Path.Combine(mods, "MscCoop.dll"), game, backup);
                CopyResource("MscCoop.Protocol.dll", Path.Combine(mods, Path.Combine("References", "MscCoop.Protocol.dll")), game, backup);
                SetDoorstopConfig(game, backup, savedSkipIntro, savedSkipConfig);
                InstallLauncher(appDir, test);
                InstallLauncherIcon(appDir);
                InstallUpdater(appDir);
                WriteNotices(appDir, runtimeVersion);
                VerifyInstallation(game);
                if (test &&
                    (!String.Equals(ReadIni(Path.Combine(game, "doorstop_config.ini"), "MSCLoader", "skipIntro"), "true", StringComparison.OrdinalIgnoreCase) ||
                     !String.Equals(ReadIni(Path.Combine(game, "doorstop_config.ini"), "MSCLoader", "skipConfigScreen"), "true", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Self-test: as preferencias existentes do MSCLoader nao foram preservadas.");

                string info = "version=" + Version + Environment.NewLine +
                    "MSCLoader=1.4.2" + Environment.NewLine +
                    "WreckMP=" + runtimeVersion + Environment.NewLine +
                    "WreckMP_SHA256=" + runtimePackageHash + Environment.NewLine +
                    "SAVES_MODIFIED=FALSE" + Environment.NewLine;
                File.WriteAllText(Path.Combine(appDir, "install-info.txt"), info, new UTF8Encoding(false));
                Log("INSTALL_VERIFICATION=PASS");
                Log("SAVES_MODIFIED=FALSE");
                Log("BACKUP=" + backup);
                if (!test) CreateShortcuts(Path.Combine(appDir, "MSC-Coop-Launcher.exe"));
                Report("Instalacao verificada. " + (test ? "Teste em pasta temporaria." : "Backup salvo em AppData."));
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }

        private static void ExtractEmbedded(string resource, string path)
        {
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            {
                if (input == null) throw new InvalidOperationException("Recurso ausente no instalador: " + resource);
                using (FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                    input.CopyTo(output);
            }
        }

        private static void InstallMscloader(string game, string root, string backup)
        {
            string managed = Path.Combine(game, Path.Combine("mysummercar_Data", "Managed"));
            string mods = Path.Combine(game, "Mods");
            Directory.CreateDirectory(managed);
            Directory.CreateDirectory(mods);

            string oldMods = GetExistingModsPath(game);
            if (!String.IsNullOrEmpty(oldMods) &&
                !String.Equals(Path.GetFullPath(oldMods).TrimEnd('\\'), Path.GetFullPath(mods).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                MergeDirectoryNoOverwrite(oldMods, mods);

            Report("Instalando arquivos-base do MSCLoader...");
            ExtractZip(Path.Combine(root, "core64.pack"), game, backup, game, true, null);
            ExtractZip(Path.Combine(root, "main_ref.pack"), managed, backup, game, true, null);

            string nested = Path.Combine(root, "MainMSC");
            ExtractZip(Path.Combine(root, "main_msc.pack"), nested, null, null, false, null);
            string managedZip = Path.Combine(nested, "Managed.zip");
            string modsZip = Path.Combine(nested, "Mods.zip");
            if (!File.Exists(managedZip) || !File.Exists(modsZip))
                throw new InvalidOperationException("Pacote do MSCLoader incompleto (Managed.zip/Mods.zip ausente).");
            ExtractZip(managedZip, managed, backup, game, true, null);
            ExtractZip(modsZip, mods, backup, game, true, delegate(string rel)
            {
                return rel.StartsWith("Assets/MSCLoader_Console/", StringComparison.OrdinalIgnoreCase) ||
                       rel.StartsWith("Assets/MSCLoader_Settings/", StringComparison.OrdinalIgnoreCase);
            });
            Directory.CreateDirectory(Path.Combine(mods, "References"));
        }

        private static string GetExistingModsPath(string game)
        {
            string config = Path.Combine(game, "doorstop_config.ini");
            string mode = ReadIni(config, "MSCLoader", "mods");
            if (String.Equals(mode, "MD", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Path.Combine("MySummerCar", "Mods"));
            if (String.Equals(mode, "AD", StringComparison.OrdinalIgnoreCase))
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string low = Path.GetFullPath(Path.Combine(local, Path.Combine("..", Path.Combine("LocalLow", Path.Combine("Amistech", "My Summer Car")))));
                return Path.Combine(low, "Mods");
            }
            return Path.Combine(game, "Mods");
        }

        private static string ReadIni(string path, string section, string key)
        {
            if (!File.Exists(path)) return null;
            string current = "";
            string[] lines = File.ReadAllLines(path);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    current = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }
                if (!String.Equals(current, section, StringComparison.OrdinalIgnoreCase)) continue;
                int p = line.IndexOf('=');
                if (p > 0 && String.Equals(line.Substring(0, p).Trim(), key, StringComparison.OrdinalIgnoreCase))
                    return line.Substring(p + 1).Trim();
            }
            return null;
        }

        private static void MergeDirectoryNoOverwrite(string source, string dest)
        {
            if (String.IsNullOrEmpty(source) || !Directory.Exists(source)) return;
            Directory.CreateDirectory(dest);
            string[] dirs = Directory.GetDirectories(source);
            for (int i = 0; i < dirs.Length; i++)
                MergeDirectoryNoOverwrite(dirs[i], Path.Combine(dest, Path.GetFileName(dirs[i])));
            string[] files = Directory.GetFiles(source);
            for (int i = 0; i < files.Length; i++)
            {
                string target = Path.Combine(dest, Path.GetFileName(files[i]));
                if (!File.Exists(target)) File.Copy(files[i], target, false);
            }
        }

        private static void InstallRuntimePackage(string game, string archivePath, string backup)
        {
            string managed = Path.Combine(game, Path.Combine("mysummercar_Data", "Managed"));
            string plugins = Path.Combine(game, Path.Combine("mysummercar_Data", "Plugins"));
            Directory.CreateDirectory(managed);
            Directory.CreateDirectory(plugins);
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            map.Add("0Harmony.dll", Path.Combine(managed, "0Harmony.dll"));
            map.Add("WreckMP", Path.Combine(managed, "wreckmp_debug_handler"));
            map.Add("WreckMP.Preloader.dll", Path.Combine(managed, "WreckMP.Preloader.dll"));
            map.Add("discord_game_sdk.dll", Path.Combine(plugins, "discord_game_sdk.dll"));
            map.Add("opus.dll", Path.Combine(plugins, "opus.dll"));
            map.Add("winhttp.dll", Path.Combine(game, "winhttp.dll"));
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            using (FileStream fs = File.OpenRead(archivePath))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, false))
            {
                for (int i = 0; i < zip.Entries.Count; i++)
                {
                    ZipArchiveEntry entry = zip.Entries[i];
                    string name = entry.FullName.Replace('\\', '/');
                    if (!map.ContainsKey(name))
                        throw new InvalidDataException("Arquivo inesperado no pacote WreckMP: " + name);
                    if (seen.ContainsKey(name))
                        throw new InvalidDataException("Entrada duplicada no pacote WreckMP: " + name);
                    seen.Add(name, true);
                    if (String.Equals(name, "winhttp.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        // O pacote do WreckMP traz Doorstop 3.x, que nao le o doorstop_config.ini
                        // ([General]) usado pelo MSC Coop. Mantem o Doorstop 4.x instalado pelo MSCLoader.
                        Log("winhttp.dll do WreckMP (Doorstop 3.x) ignorado; mantendo o Doorstop 4.x do MSCLoader.");
                        continue;
                    }
                    if (name == "WreckMP" && entry.Length < 10000000)
                        throw new InvalidDataException("Payload WreckMP incompleto.");
                    if (name == "WreckMP.Preloader.dll" && entry.Length < 100000)
                        throw new InvalidDataException("Preloader WreckMP incompleto.");
                    string target = map[name];
                    BackupFile(game, target, backup);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (Stream input = entry.Open())
                    using (FileStream output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                }
            }
            string[] required = new string[] { "0Harmony.dll", "WreckMP", "WreckMP.Preloader.dll", "discord_game_sdk.dll", "opus.dll" };
            for (int i = 0; i < required.Length; i++)
                if (!seen.ContainsKey(required[i])) throw new InvalidDataException("Pacote WreckMP sem " + required[i]);
            string oldRuntimeAssembly = Path.Combine(managed, "WreckMP.dll");
            if (File.Exists(oldRuntimeAssembly)) BackupAndDelete(game, oldRuntimeAssembly, backup);
        }

        public static bool RequiresRemoteRuntime()
        {
            string machineGuid = GetMachineGuid();
            Guid parsedMachineGuid;
            if (String.IsNullOrEmpty(machineGuid) || !Guid.TryParse(machineGuid, out parsedMachineGuid))
                throw new InvalidOperationException("O identificador local necessário para o pacote multiplayer está ausente ou inválido.");
            string embeddedBinding = GetEmbeddedMachineGuidHash();
            string localBinding = Sha256Text("MSC-Coop-WreckMP-Installer|" + machineGuid);
            return !String.Equals(localBinding, embeddedBinding, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetMachineGuid()
        {
            object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null);
            return v == null ? null : v.ToString();
        }

        private static string GetEmbeddedMachineGuidHash()
        {
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream("WreckMP-MachineBinding.sha256"))
            {
                if (input == null) throw new InvalidOperationException("Identificador do pacote WreckMP integrado ausente.");
                using (StreamReader reader = new StreamReader(input, Encoding.ASCII))
                {
                    string hash = reader.ReadToEnd().Trim().ToLowerInvariant();
                    if (hash.Length != 64) throw new InvalidDataException("Identificador do pacote WreckMP integrado invalido.");
                    for (int i = 0; i < hash.Length; i++)
                        if (!Uri.IsHexDigit(hash[i])) throw new InvalidDataException("Identificador do pacote WreckMP integrado invalido.");
                    return hash;
                }
            }
        }

        private static string Sha256Text(string value)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? String.Empty));
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
        }
        private static string GetRuntimeVersion()
        {
            string[] bases = new string[] { "https://maceeiko.dev:2443/", "https://mcos.b-cdn.net/" };
            for (int i = 0; i < bases.Length; i++)
            {
                try
                {
                    string value = DownloadText(bases[i] + RuntimeVersionEndpoint).Trim();
                    if (IsVersion(value)) return value;
                    Log("Resposta de versao ignorada: " + value);
                }
                catch (Exception ex) { Log("WreckMP versao host " + bases[i] + ": " + ex.Message); }
            }
            throw new InvalidOperationException("Nao foi possivel consultar a versao do componente multiplayer.");
        }

        private static void DownloadRuntimePackage(string machineGuid, string target)
        {
            string[] bases = new string[] { "https://maceeiko.dev:2443/", "https://mcos.b-cdn.net/" };
            Exception last = null;
            for (int i = 0; i < bases.Length; i++)
            {
                try
                {
                    string url = bases[i] + RuntimeDownloadEndpoint + Uri.EscapeDataString(machineGuid);
                    DownloadFile(url, target);
                    ValidateRuntimePackage(target);
                    return;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Log("WreckMP download host " + bases[i] + ": " + ex.Message);
                    try { if (File.Exists(target)) File.Delete(target); } catch { }
                }
            }
            throw new InvalidOperationException("O download do componente multiplayer falhou: " + (last == null ? "erro desconhecido" : last.Message));
        }

        private static void ValidateRuntimePackage(string path)
        {
            ValidateRuntimePackage(path, false);
        }

        private static void ValidateRuntimePackage(string path, bool allowLegacyDoorstopProxyOmission)
        {
            const long maxArchiveBytes = 120L * 1024L * 1024L;
            FileInfo archiveInfo = new FileInfo(path);
            if (!archiveInfo.Exists || archiveInfo.Length < 1024 || archiveInfo.Length > maxArchiveBytes)
                throw new InvalidDataException("Tamanho do pacote multiplayer fora dos limites permitidos.");

            Dictionary<string, long> minSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
            {
                { "0Harmony.dll", 100000L },
                { "WreckMP", 10000000L },
                { "WreckMP.Preloader.dll", 100000L },
                { "discord_game_sdk.dll", 500000L },
                { "opus.dll", 100000L },
                { "winhttp.dll", 10000L }
            };
            Dictionary<string, long> maxSizes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
            {
                { "0Harmony.dll", 1024L * 1024L },
                { "WreckMP", 40L * 1024L * 1024L },
                { "WreckMP.Preloader.dll", 8L * 1024L * 1024L },
                { "discord_game_sdk.dll", 10L * 1024L * 1024L },
                { "opus.dll", 2L * 1024L * 1024L },
                { "winhttp.dll", 1L * 1024L * 1024L }
            };

            if (allowLegacyDoorstopProxyOmission)
            {
                minSizes.Remove("winhttp.dll");
                maxSizes.Remove("winhttp.dll");
            }

            long totalExpanded = 0;
            using (FileStream fs = File.OpenRead(path))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, false))
            {
                if (zip.Entries.Count != minSizes.Count)
                    throw new InvalidDataException("O pacote multiplayer contém uma quantidade inesperada de arquivos.");

                Dictionary<string, bool> found = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < zip.Entries.Count; i++)
                {
                    ZipArchiveEntry entry = zip.Entries[i];
                    string name = entry.FullName;
                    if (String.IsNullOrEmpty(name) || name.Contains("/") || name.Contains("\\") ||
                        name == "." || name == "..")
                        throw new InvalidDataException("Caminho não permitido no pacote multiplayer.");
                    if (found.ContainsKey(name) || !minSizes.ContainsKey(name))
                        throw new InvalidDataException("Arquivo inesperado ou duplicado no pacote multiplayer: " + name);

                    if (entry.Length < minSizes[name] || entry.Length > maxSizes[name])
                        throw new InvalidDataException("Tamanho não permitido para o arquivo multiplayer: " + name);

                    totalExpanded += entry.Length;
                    if (totalExpanded > 60L * 1024L * 1024L)
                        throw new InvalidDataException("O conteúdo expandido do pacote excede o limite de segurança.");

                    using (Stream input = entry.Open())
                    using (SHA256 sha = SHA256.Create())
                    {
                        byte[] buffer = new byte[65536];
                        long actualLength = 0;
                        int read;
                        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            actualLength += read;
                            if (actualLength > maxSizes[name])
                                throw new InvalidDataException("Arquivo excedeu o tamanho permitido durante a extração: " + name);
                            sha.TransformBlock(buffer, 0, read, buffer, 0);
                        }
                        sha.TransformFinalBlock(new byte[0], 0, 0);
                        if (actualLength != entry.Length)
                            throw new InvalidDataException("Tamanho real divergente no arquivo multiplayer: " + name);

                        StringBuilder digest = new StringBuilder();
                        for (int j = 0; j < sha.Hash.Length; j++) digest.Append(sha.Hash[j].ToString("x2"));
                        Log("WRECKMP_ENTRY_SHA256 " + name + "=" + digest.ToString());
                    }

                    if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                        ValidatePortableExecutable(entry, name);

                    found.Add(name, true);
                }

                foreach (KeyValuePair<string, long> item in minSizes)
                    if (!found.ContainsKey(item.Key))
                        throw new InvalidDataException("Pacote multiplayer incompleto: " + item.Key);
            }
        }

        private static void ValidatePortableExecutable(ZipArchiveEntry entry, string name)
        {
            using (Stream input = entry.Open())
            using (MemoryStream image = new MemoryStream())
            {
                input.CopyTo(image);
                if (image.Length != entry.Length || image.Length < 68)
                    throw new InvalidDataException("Tamanho de executável inválido: " + name);

                image.Position = 0;
                byte[] dosHeader = new byte[64];
                int read = image.Read(dosHeader, 0, dosHeader.Length);
                if (read != dosHeader.Length || dosHeader[0] != (byte)'M' || dosHeader[1] != (byte)'Z')
                    throw new InvalidDataException("Arquivo não é um executável PE válido: " + name);

                int peOffset = BitConverter.ToInt32(dosHeader, 0x3c);
                if (peOffset < 64 || peOffset > image.Length - 4)
                    throw new InvalidDataException("Cabeçalho PE inválido: " + name);

                image.Position = peOffset;
                byte[] signature = new byte[4];
                read = image.Read(signature, 0, signature.Length);
                if (read != signature.Length || signature[0] != (byte)'P' || signature[1] != (byte)'E' ||
                    signature[2] != 0 || signature[3] != 0)
                    throw new InvalidDataException("Assinatura PE inválida: " + name);
            }
        }

        private static bool IsVersion(string value)
        {
            if (String.IsNullOrEmpty(value) || value.Length > 32) return false;
            string[] p = value.Split('.');
            if (p.Length < 3 || p.Length > 4) return false;
            for (int i = 0; i < p.Length; i++)
            {
                int n;
                if (!Int32.TryParse(p[i], out n) || n < 0 || n > 9999) return false;
            }
            return true;
        }

        private static string DownloadText(string url)
        {
            HttpWebRequest req = Request(url);
            using (HttpWebResponse response = (HttpWebResponse)req.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new InvalidOperationException("Servidor de versão respondeu HTTP " + (int)response.StatusCode + ".");
                if (response.ContentLength > 1024)
                    throw new InvalidDataException("Resposta de versão excedeu o limite de tamanho.");

                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.ASCII))
                {
                    StringBuilder value = new StringBuilder(128);
                    char[] buffer = new char[64];
                    int read;
                    while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (value.Length + read > 128)
                            throw new InvalidDataException("Resposta de versão excedeu 128 caracteres.");
                        value.Append(buffer, 0, read);
                    }
                    if (value.Length == 0)
                        throw new InvalidDataException("Resposta de versão vazia.");
                    return value.ToString();
                }
            }
        }

        private static void DownloadFile(string url, string path)
        {
            HttpWebRequest req = Request(url);
            using (HttpWebResponse response = (HttpWebResponse)req.GetResponse())
            {
                if (response.StatusCode != HttpStatusCode.OK)
                    throw new InvalidOperationException("Servidor de pacotes respondeu HTTP " + (int)response.StatusCode + ". Redirecionamentos não são seguidos automaticamente.");
                const long maxDownloadBytes = 120L * 1024L * 1024L;
                if (response.ContentLength > maxDownloadBytes)
                    throw new InvalidDataException("Download excede o limite de 120 MB.");

                using (Stream input = response.GetResponseStream())
                using (FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buffer = new byte[131072];
                    long total = 0;
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += read;
                        if (total > maxDownloadBytes)
                            throw new InvalidDataException("Download excedeu o limite de 120 MB.");
                        output.Write(buffer, 0, read);
                    }

                    if (total == 0 || (response.ContentLength >= 0 && total != response.ContentLength))
                        throw new InvalidDataException("Download vazio ou truncado; o pacote não será instalado.");
                }
            }
        }

        private static HttpWebRequest Request(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) ||
                !String.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) ||
                !String.IsNullOrEmpty(uri.UserInfo) || !String.IsNullOrEmpty(uri.Fragment))
                throw new InvalidOperationException("O endereço do download não passou pela validação HTTPS.");

            bool officialHost = String.Equals(uri.Host, "maceeiko.dev", StringComparison.OrdinalIgnoreCase) && uri.Port == 2443;
            bool fallbackHost = String.Equals(uri.Host, "mcos.b-cdn.net", StringComparison.OrdinalIgnoreCase) && uri.Port == 443;
            if (!officialHost && !fallbackHost)
                throw new InvalidOperationException("O download foi solicitado a um servidor não autorizado.");

            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(uri);
            req.Method = "GET";
            req.UserAgent = "SummerLink-Setup/" + Version;
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;
            req.KeepAlive = false;
            req.AllowAutoRedirect = false;
            return req;
        }

        private static string Sha256(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static void ExtractZip(string zipPath, string destination, string backupRoot,
            string gameRoot, bool overwrite, Func<string, bool> filter)
        {
            Directory.CreateDirectory(destination);
            using (FileStream fs = File.OpenRead(zipPath))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read, false))
            {
                for (int i = 0; i < zip.Entries.Count; i++)
                {
                    ZipArchiveEntry entry = zip.Entries[i];
                    string rel = entry.FullName.Replace('\\', '/');
                    string safe = rel.Replace('/', Path.DirectorySeparatorChar);
                    string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    string full = Path.GetFullPath(Path.Combine(destination, safe));
                    if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) &&
                        !String.Equals(full, Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Caminho ZIP invalido: " + rel);

                    if (String.IsNullOrEmpty(entry.Name))
                    {
                        Directory.CreateDirectory(full);
                        continue;
                    }
                    if (filter != null && !filter(rel) && File.Exists(full)) continue;
                    if (filter == null && !overwrite && File.Exists(full)) continue;
                    if (!String.IsNullOrEmpty(backupRoot) && !String.IsNullOrEmpty(gameRoot))
                        BackupFile(gameRoot, full, backupRoot);
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    using (Stream input = entry.Open())
                    using (FileStream output = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None))
                        input.CopyTo(output);
                }
            }
        }

        private static void SetDoorstopConfig(string game, string backup, string savedSkipIntro, string savedSkipConfig)
        {
            string path = Path.Combine(game, "doorstop_config.ini");
            BackupFile(game, path, backup);
            List<string> lines = new List<string>();
            if (File.Exists(path)) lines.AddRange(File.ReadAllLines(path));
            SetIni(lines, "General", "enabled", "true");
            SetIni(lines, "General", "target_assembly", @"mysummercar_Data\Managed\MSCLoader.Preloader.dll");
            SetIni(lines, "General", "redirect_output_log", "true");
            SetIni(lines, "General", "ignore_disable_switch", "true");

            SetIni(lines, "MSCLoader", "mods", "GF");
            SetIni(lines, "MSCLoader", "skipIntro", String.IsNullOrEmpty(savedSkipIntro) ? "false" : savedSkipIntro);
            SetIni(lines, "MSCLoader", "skipConfigScreen", String.IsNullOrEmpty(savedSkipConfig) ? "false" : savedSkipConfig);
            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
        }

        private static void SetIni(List<string> lines, string section, string key, string value)
        {
            int start = -1;
            int end = lines.Count;
            string current = "";
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    if (String.Equals(current, section, StringComparison.OrdinalIgnoreCase))
                    {
                        end = i;
                        break;
                    }
                    current = t.Substring(1, t.Length - 2).Trim();
                    if (String.Equals(current, section, StringComparison.OrdinalIgnoreCase)) start = i;
                }
            }
            if (start < 0)
            {
                if (lines.Count > 0 && lines[lines.Count - 1].Length > 0) lines.Add("");
                lines.Add("[" + section + "]");
                lines.Add(key + " = " + value);
                return;
            }
            for (int i = start + 1; i < end; i++)
            {
                int p = lines[i].IndexOf('=');
                if (p > 0 && String.Equals(lines[i].Substring(0, p).Trim(), key, StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = key + " = " + value;
                    return;
                }
            }
            lines.Insert(end, key + " = " + value);
        }

        private static void BackupAndDelete(string game, string path, string backup)
        {
            BackupFile(game, path, backup);
            if (File.Exists(path)) File.Delete(path);
        }

        private static void BackupFile(string gameRoot, string source, string backupRoot)
        {
            if (!File.Exists(source) || String.IsNullOrEmpty(backupRoot)) return;
            string root = Path.GetFullPath(gameRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(source);
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;
            string relative = full.Substring(root.Length);
            string backup = Path.Combine(backupRoot, relative);
            if (File.Exists(backup)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(backup));
            File.Copy(full, backup, true);
        }

        private static void CopyResource(string name, string path, string gameRoot, string backup)
        {
            BackupFile(gameRoot, path, backup);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (input == null) throw new InvalidOperationException("Recurso ausente no instalador: " + name);
                using (FileStream output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                    input.CopyTo(output);
            }
        }

        private static void InstallLauncher(string appDir, bool test)
        {
            Directory.CreateDirectory(appDir);
            string launcher = Path.Combine(appDir, "MSC-Coop-Launcher.exe");
            if (File.Exists(launcher))
            {
                string backup = Path.Combine(appDir, "Backups");
                Directory.CreateDirectory(backup);
                string old = Path.Combine(backup, "MSC-Coop-Launcher-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".exe");
                File.Copy(launcher, old, true);
            }
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream("MSC-Coop-Launcher.exe"))
            {
                if (input == null) throw new InvalidOperationException("Launcher nao encontrado dentro do instalador.");
                using (FileStream output = new FileStream(launcher, FileMode.Create, FileAccess.Write, FileShare.None))
                    input.CopyTo(output);
            }
        }

        private static void InstallLauncherIcon(string appDir)
        {
            string target = Path.Combine(appDir, "SummerLink-icon-" + Version + ".ico");
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream("SummerLink-icon.ico"))
            {
                if (input == null) throw new InvalidOperationException("Icone do launcher nao encontrado dentro do instalador.");
                using (FileStream output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                    input.CopyTo(output);
            }
        }

        private static void InstallUpdater(string appDir)
        {
            string target = Path.Combine(appDir, "SummerLinkUpdater.exe");
            using (Stream input = Assembly.GetExecutingAssembly().GetManifestResourceStream("SummerLinkUpdater.exe"))
            {
                if (input == null) throw new InvalidOperationException("Auxiliar de atualizacao nao encontrado dentro do instalador.");
                string temp = target + ".new";
                using (FileStream output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    input.CopyTo(output);
                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
            }
        }
        private static void CopyLoaderLicense(string loaderRoot, string appDir)
        {
            string source = Path.Combine(loaderRoot, "License.txt");
            if (!File.Exists(source)) throw new InvalidOperationException("License.txt do MSCLoader nao foi encontrado no pacote oficial.");
            string targetDir = Path.Combine(appDir, "ThirdParty");
            Directory.CreateDirectory(targetDir);
            File.Copy(source, Path.Combine(targetDir, "MSCLoader-License.txt"), true);
        }
        private static void WriteNotices(string dir, string runtimeVersion)
        {
            string text = "MSC COOP - AVISOS DE TERCEIROS" + Environment.NewLine +
                "MSCLoader 1.4.2: GNU GPL v3.0. License incluida em ThirdParty\\MSCLoader-License.txt. Release e codigo-fonte: https://github.com/piotrulos/MSCModLoader" + Environment.NewLine +
                "WreckMP " + runtimeVersion + ": baixado diretamente do servidor oficial Maceeiko Development." + Environment.NewLine +
                "Projeto WreckMP: https://maceeiko.dev/projects/view?id=wreckmp" + Environment.NewLine +
                "Privacidade: quando um pacote personalizado e necessario, o MachineGuid do Windows e enviado por HTTPS aos servidores usados pelo WreckMP para gerar o pacote. O identificador nao e enviado aos servidores SummerLink." + Environment.NewLine +
                "MSC Coop e um projeto independente, nao afiliado aos autores do MSCLoader ou WreckMP." + Environment.NewLine;
            File.WriteAllText(Path.Combine(dir, "ThirdPartyNotices.txt"), text, new UTF8Encoding(false));
        }

        private static void CreateShortcuts(string launcher)
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            string iconPath = Path.Combine(Path.GetDirectoryName(launcher), "SummerLink-icon-" + Version + ".ico");
            string desktopShortcut = Path.Combine(desktop, "SummerLink.lnk");
            CreateShortcut(desktopShortcut, launcher, iconPath);
            if (ShortcutTargetsLauncher(desktopShortcut, launcher))
                RemoveLegacyShortcutIfOwned(Path.Combine(desktop, "MSC Coop.lnk"), launcher);

            string menu = Path.Combine(programs, "SummerLink");
            Directory.CreateDirectory(menu);
            string startMenuShortcut = Path.Combine(menu, "SummerLink Launcher.lnk");
            CreateShortcut(startMenuShortcut, launcher, iconPath);
            if (ShortcutTargetsLauncher(startMenuShortcut, launcher))
            {
                string oldMenu = Path.Combine(programs, "MSC Coop");
                RemoveLegacyShortcutIfOwned(Path.Combine(oldMenu, "MSC Coop Launcher.lnk"), launcher);
                try
                {
                    if (Directory.Exists(oldMenu) && Directory.GetFileSystemEntries(oldMenu).Length == 0)
                        Directory.Delete(oldMenu, false);
                }
                catch { }
            }
        }

        private static void CreateShortcut(string link, string target, string iconPath)
        {
            try
            {
                if (File.Exists(link) && !ShortcutTargetsLauncher(link, target)) return;
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { link });
                Type type = sc.GetType();
                type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
                type.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { Path.GetFileNameWithoutExtension(link) });
                type.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconPath + ",0" });
                type.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, new object[0]);
            }
            catch { }
        }

        private static bool ShortcutTargetsLauncher(string link, string launcher)
        {
            object shell = null;
            object shortcut = null;
            try
            {
                if (!File.Exists(link)) return false;
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod,
                    null, shell, new object[] { link });
                object value = shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty,
                    null, shortcut, new object[0]);
                string target = Convert.ToString(value);
                return !String.IsNullOrEmpty(target) &&
                    String.Equals(Path.GetFullPath(target), Path.GetFullPath(launcher), StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
            finally
            {
                try { if (shortcut != null && Marshal.IsComObject(shortcut)) Marshal.FinalReleaseComObject(shortcut); } catch { }
                try { if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell); } catch { }
            }
        }

        private static void RemoveLegacyShortcutIfOwned(string link, string launcher)
        {
            try
            {
                if (ShortcutTargetsLauncher(link, launcher))
                    File.Delete(link);
            }
            catch { }
        }

        private static void VerifyInstallation(string game)
        {
            string[] files = new string[] {
                "winhttp.dll",
                Path.Combine("mysummercar_Data", Path.Combine("Managed", "MSCLoader.Preloader.dll")),
                Path.Combine("mysummercar_Data", Path.Combine("Managed", "WreckMP.Preloader.dll")),
                Path.Combine("mysummercar_Data", Path.Combine("Managed", "wreckmp_debug_handler")),
                Path.Combine("mysummercar_Data", Path.Combine("Managed", "0Harmony.dll")),
                Path.Combine("mysummercar_Data", Path.Combine("Managed", "MSCLoader.dll")),
                Path.Combine("mysummercar_Data", Path.Combine("Plugins", "discord_game_sdk.dll")),
                Path.Combine("mysummercar_Data", Path.Combine("Plugins", "opus.dll")),
                Path.Combine("Mods", "MscCoop.dll"),
                Path.Combine("Mods", Path.Combine("References", "MscCoop.Protocol.dll")),
                "doorstop_config.ini"
            };
            for (int i = 0; i < files.Length; i++)
                if (!File.Exists(Path.Combine(game, files[i])))
                    throw new InvalidOperationException("Verificacao final falhou: " + files[i]);
            System.Diagnostics.FileVersionInfo doorstop = System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(game, "winhttp.dll"));
            if (doorstop.FileMajorPart < 4)
                throw new InvalidOperationException("Verificacao final falhou: winhttp.dll e Doorstop " + doorstop.FileVersion + " (precisa ser 4.x). O jogo abriria sem MSCLoader/WreckMP.");
            Log("DOORSTOP_VERSION=" + doorstop.FileVersion);
        }


        private static void Log(string text)
        {
            try { if (!String.IsNullOrEmpty(_logPath)) File.AppendAllText(_logPath, DateTime.Now.ToString("s") + " " + text + Environment.NewLine, new UTF8Encoding(false)); } catch { }
        }
        private static string BrandMessage(string text) { return System.Text.RegularExpressions.Regex.Replace(text ?? String.Empty, "Wreck\\s*-?\\s*MP", "componente multiplayer", System.Text.RegularExpressions.RegexOptions.IgnoreCase); }
        private static void Report(string text) { string safe = BrandMessage(text); Log(safe); if (_report != null) _report(safe); }
        public static void WriteLog(string text) { Log(text); }
    }
}


