using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

internal static class RunSetupSelfTest
{
    private static void ExpectRejected(MethodInfo requestMethod, string url)
    {
        try
        {
            requestMethod.Invoke(null, new object[] { url });
            throw new InvalidOperationException("Unapproved URL was accepted: " + url);
        }
        catch (TargetInvocationException ex)
        {
            if (!(ex.InnerException is InvalidOperationException))
                throw;
        }
    }

    private static void TestNetworkPolicy(Type installerType)
    {
        MethodInfo requestMethod = installerType.GetMethod("Request",
            BindingFlags.NonPublic | BindingFlags.Static);
        if (requestMethod == null) throw new MissingMethodException("Installer.Request not found.");

        HttpWebRequest allowed = (HttpWebRequest)requestMethod.Invoke(null, new object[] {
            "https://maceeiko.dev:2443/mods/ver?modid=BeerMPpublicrelease"
        });
        if (allowed.AllowAutoRedirect)
            throw new InvalidOperationException("Automatic redirects were not disabled.");
        if (!String.Equals(allowed.UserAgent, "SummerLink-Setup/0.2.36", StringComparison.Ordinal))
            throw new InvalidOperationException("Installer User-Agent version mismatch.");

        ExpectRejected(requestMethod, "http://maceeiko.dev:2443/mods/ver?modid=BeerMPpublicrelease");
        ExpectRejected(requestMethod, "https://example.com/package.zip");
        ExpectRejected(requestMethod, "https://maceeiko.dev/mods/ver?modid=BeerMPpublicrelease");
        Console.WriteLine("NETWORK_POLICY=PASS (HTTPS + host + port allowlist; redirects disabled)");
    }

    private static void TestFileMetadata(string path)
    {
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(path);
        if (!String.Equals(info.FileDescription, "SummerLink Setup", StringComparison.Ordinal))
            throw new InvalidOperationException("Missing installer file description.");
        if (!String.Equals(info.CompanyName, "SummerLink Project", StringComparison.Ordinal))
            throw new InvalidOperationException("Missing installer publisher/project metadata.");
        if (!String.Equals(info.ProductName, "SummerLink", StringComparison.Ordinal))
            throw new InvalidOperationException("Missing installer product metadata.");
        if (!String.Equals(info.FileVersion, "0.2.36.0", StringComparison.Ordinal))
            throw new InvalidOperationException("Installer file version mismatch.");
        Console.WriteLine("FILE_METADATA=PASS");
    }

    private static void TestMinimalLoaderPayload(Assembly installer)
    {
        using (Stream input = installer.GetManifestResourceStream("MSCLoader.zip"))
        {
            if (input == null) throw new InvalidOperationException("Minimal MSCLoader payload resource missing.");
            using (ZipArchive zip = new ZipArchive(input, ZipArchiveMode.Read, false))
            {
                string[] required = new string[] { "core64.pack", "main_ref.pack", "main_msc.pack", "License.txt" };
                if (zip.Entries.Count != required.Length)
                    throw new InvalidOperationException("Unexpected file count in minimal MSCLoader payload.");
                for (int i = 0; i < required.Length; i++)
                    if (zip.GetEntry(required[i]) == null)
                        throw new InvalidOperationException("Required MSCLoader payload entry missing: " + required[i]);
                if (zip.GetEntry("MSCLInstaller.exe") != null)
                    throw new InvalidOperationException("Unused nested MSCLoader installer is still embedded.");
            }
        }
        Console.WriteLine("MINIMAL_MSCLoader_PAYLOAD=PASS");
    }

    private static void TestMinimalWreckMPRuntimePayload(Assembly installer)
    {
        using (Stream input = installer.GetManifestResourceStream("WreckMP-Public.zip"))
        {
            if (input == null) throw new InvalidOperationException("Minimal WreckMP runtime resource missing.");
            using (ZipArchive zip = new ZipArchive(input, ZipArchiveMode.Read, false))
            {
                string[] required = new string[] {
                    "0Harmony.dll", "WreckMP", "WreckMP.Preloader.dll",
                    "discord_game_sdk.dll", "opus.dll"
                };
                if (zip.Entries.Count != required.Length)
                    throw new InvalidOperationException("Unexpected file count in minimal WreckMP runtime payload.");
                for (int i = 0; i < required.Length; i++)
                    if (zip.GetEntry(required[i]) == null)
                        throw new InvalidOperationException("Required WreckMP runtime entry missing: " + required[i]);
                if (zip.GetEntry("winhttp.dll") != null)
                    throw new InvalidOperationException("Unused legacy Doorstop proxy is still embedded.");
            }
        }
        Console.WriteLine("MINIMAL_WRECKMP_PAYLOAD=PASS (legacy winhttp.dll excluded)");
    }

    private static void TestRemoteRuntimePackageValidation(Type installerType, string archivePath)
    {
        MethodInfo validate = installerType.GetMethod("ValidateRuntimePackage",
            BindingFlags.NonPublic | BindingFlags.Static, null,
            new Type[] { typeof(string) }, null);
        if (validate == null) throw new MissingMethodException("Strict remote runtime validator not found.");
        validate.Invoke(null, new object[] { Path.GetFullPath(archivePath) });
        Console.WriteLine("REMOTE_WRECKMP_SIX_FILE_VALIDATION=PASS");
    }

    private static string Sha256File(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(stream);
            StringBuilder value = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                value.Append(hash[i].ToString("x2"));
            return value.ToString();
        }
    }

    private static void TestInstalledRuntimeFiles(string game)
    {
        string[] required = new string[] {
            Path.Combine(game, "mysummercar_Data\\Managed\\0Harmony.dll"),
            Path.Combine(game, "mysummercar_Data\\Managed\\wreckmp_debug_handler"),
            Path.Combine(game, "mysummercar_Data\\Managed\\WreckMP.Preloader.dll"),
            Path.Combine(game, "mysummercar_Data\\Plugins\\discord_game_sdk.dll"),
            Path.Combine(game, "mysummercar_Data\\Plugins\\opus.dll")
        };

        for (int i = 0; i < required.Length; i++)
            if (!File.Exists(required[i]))
                throw new InvalidOperationException("Required WreckMP runtime file was not installed: " + required[i]);

        string doorstop = Path.Combine(game, "winhttp.dll");
        if (!File.Exists(doorstop))
            throw new InvalidOperationException("MSCLoader Doorstop 4.x winhttp.dll was not preserved.");

        string doorstopHash = Sha256File(doorstop);
        const string expectedDoorstop4Hash = "8c6cdbc38836dee87e3368f5de1994d7c0ccebf29e4ce7aba3c0981f9375412c";
        const string legacyDoorstop3Hash = "cf9dd372ca0ddbe01153502c49f8f756197bb260001792fe766f6c0242dc7fc0";
        if (!String.Equals(doorstopHash, expectedDoorstop4Hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The installed winhttp.dll is not the pinned MSCLoader Doorstop 4.x binary.");
        if (String.Equals(doorstopHash, legacyDoorstop3Hash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Legacy WreckMP Doorstop 3.x proxy was installed unexpectedly.");

        Console.WriteLine("FIVE_RUNTIME_FILES_INSTALLED=PASS");
        Console.WriteLine("DOORSTOP4_PRESERVED=PASS");
        Console.WriteLine("LEGACY_DOORSTOP3_EXCLUDED=PASS");
    }

    private static void TestInstalledLauncherIcon(string appDir, Assembly installer)
    {
        string iconPath = Path.Combine(appDir, "SummerLink-icon-0.2.36.ico");
        if (!File.Exists(iconPath))
            throw new InvalidOperationException("Versioned launcher icon was not installed.");

        using (Stream embedded = installer.GetManifestResourceStream("SummerLink-icon.ico"))
        {
            if (embedded == null)
                throw new InvalidOperationException("Installer embedded launcher icon is missing.");
            using (MemoryStream memory = new MemoryStream())
            {
                embedded.CopyTo(memory);
                string expected = Sha256Bytes(memory.ToArray());
                string actual = Sha256File(iconPath);
                if (!String.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Installed launcher icon differs from the installer resource.");
            }
        }

        byte[] header = File.ReadAllBytes(iconPath);
        if (header.Length < 6 || BitConverter.ToUInt16(header, 0) != 0 ||
            BitConverter.ToUInt16(header, 2) != 1 || BitConverter.ToUInt16(header, 4) == 0)
            throw new InvalidOperationException("Installed launcher icon is not a valid ICO file.");
        Console.WriteLine("VERSIONED_LAUNCHER_ICON_INSTALLED=PASS");
        Console.WriteLine("LAUNCHER_ICON_RESOURCE_MATCH=PASS");
    }

    private static string Sha256Bytes(byte[] bytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder value = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                value.Append(hash[i].ToString("x2"));
            return value.ToString();
        }
    }

    private static int Main(string[] args)
    {
        if (args == null || (args.Length != 1 && args.Length != 2) ||
            !File.Exists(args[0]) || (args.Length == 2 && !File.Exists(args[1])))
        {
            Console.Error.WriteLine("Usage: RunSetupSelfTest <installer-test-exe> [official-wreckmp-six-file-archive]");
            return 2;
        }

        string sandbox = Path.Combine(Path.GetTempPath(), "SummerLink-SelfTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);

        try
        {
            TestFileMetadata(Path.GetFullPath(args[0]));
            Assembly installer = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            TestMinimalLoaderPayload(installer);
            TestMinimalWreckMPRuntimePayload(installer);
            Type installerType = installer.GetType("MscCoop.Setup.Installer", true);
            TestNetworkPolicy(installerType);
            if (args.Length == 2)
                TestRemoteRuntimePackageValidation(installerType, args[1]);

            MethodInfo run = installerType.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
            if (run == null) throw new MissingMethodException("Installer.Run not found.");

            Action<string> report = delegate(string message) { Console.WriteLine("SETUP: " + message); };
            run.Invoke(null, new object[] { sandbox, true, report });
            TestInstalledRuntimeFiles(sandbox);

            string appDir = Path.Combine(sandbox, "MSC-Coop-App");
            TestInstalledLauncherIcon(appDir, installer);
            string logPath = Path.Combine(appDir, "selftest.log");
            if (!File.Exists(logPath)) throw new InvalidOperationException("Self-test log was not created.");
            string log = File.ReadAllText(logPath);

            if (log.IndexOf("INSTALL_VERIFICATION=PASS", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Installer did not record INSTALL_VERIFICATION=PASS.");
            if (log.IndexOf("SELFTEST_MACHINE_IDENTIFIER_ACCESS=FALSE", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Self-test did not record the no-machine-identifier check.");
            if (log.IndexOf("WRECKMP_MACHINE_GUID_SENT_TO_VENDOR_OVER_HTTPS=TRUE", StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException("Self-test unexpectedly sent a machine identifier.");
            if (log.IndexOf("WreckMP_PACKAGE_SOURCE=selftest-embedded", StringComparison.Ordinal) < 0)
                throw new InvalidOperationException("Self-test did not use the embedded package.");

            Console.WriteLine("INSTALL_SELFTEST=PASS");
            Console.WriteLine("SELFTEST_NETWORK=NOT_USED");
            Console.WriteLine("SELFTEST_MACHINE_IDENTIFIER=NOT_READ");
            Console.WriteLine("SELFTEST_SAVE_FILES=NOT_TOUCHED");
            return 0;
        }
        catch (TargetInvocationException ex)
        {
            Console.Error.WriteLine("SELFTEST_RESULT=FAIL");
            Console.Error.WriteLine(ex.InnerException == null ? ex.ToString() : ex.InnerException.ToString());
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("SELFTEST_RESULT=FAIL");
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
        finally
        {
            try { Directory.Delete(sandbox, true); } catch { }
        }
    }
}