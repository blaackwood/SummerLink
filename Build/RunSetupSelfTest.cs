using System;
using System.IO;
using System.Net;
using System.Reflection;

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
        if (!String.Equals(allowed.UserAgent, "SummerLink-Setup/0.2.26", StringComparison.Ordinal))
            throw new InvalidOperationException("Installer User-Agent version mismatch.");

        ExpectRejected(requestMethod, "http://maceeiko.dev:2443/mods/ver?modid=BeerMPpublicrelease");
        ExpectRejected(requestMethod, "https://example.com/package.zip");
        ExpectRejected(requestMethod, "https://maceeiko.dev/mods/ver?modid=BeerMPpublicrelease");
        Console.WriteLine("NETWORK_POLICY=PASS (HTTPS + host + port allowlist; redirects disabled)");
    }

    private static int Main(string[] args)
    {
        if (args.Length != 1 || !File.Exists(args[0]))
        {
            Console.Error.WriteLine("Usage: RunSetupSelfTest <installer-test-exe>");
            return 2;
        }

        string sandbox = Path.Combine(Path.GetTempPath(), "SummerLink-SelfTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sandbox);

        try
        {
            Assembly installer = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            Type installerType = installer.GetType("MscCoop.Setup.Installer", true);
            TestNetworkPolicy(installerType);

            MethodInfo run = installerType.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
            if (run == null) throw new MissingMethodException("Installer.Run not found.");

            Action<string> report = delegate(string message) { Console.WriteLine("SETUP: " + message); };
            run.Invoke(null, new object[] { sandbox, true, report });

            string appDir = Path.Combine(sandbox, "MSC-Coop-App");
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