using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

internal static class PrepareInstallerArchives
{
    private sealed class ArchiveSpec
    {
        public string SourceName;
        public string OutputName;
        public string ExpectedSourceHash;
        public string ExpectedOutputHash;
        public string[] RequiredEntries;
        public string[] ForbiddenEntries;
    }

    private static readonly ArchiveSpec[] Specs = new ArchiveSpec[]
    {
        new ArchiveSpec
        {
            SourceName = @"Dependencies\MSCLoader-1.4.2.zip",
            OutputName = @"Dependencies\MSCLoader-1.4.2-SummerLink.zip",
            ExpectedSourceHash = "1ee948c0ccb83bf54f1fae775cc000cc78c77bbf108eb6ced52b1f43e9418ae5",
            ExpectedOutputHash = "aa160136dac36771140ac3024b29411291367980b7ddfe639d7cb789535b39ef",
            RequiredEntries = new string[] { "core64.pack", "main_ref.pack", "main_msc.pack", "License.txt" },
            ForbiddenEntries = new string[] { "MSCLInstaller.exe" }
        },
        new ArchiveSpec
        {
            SourceName = @"Dependencies\WreckMP-Public-0.2.15.zip",
            OutputName = @"Dependencies\WreckMP-Public-0.2.15-SummerLink.zip",
            ExpectedSourceHash = "a318bc056feaa0772fb4710608e99fb5564d4d08f71858d6d73119e52d272a6b",
            ExpectedOutputHash = "a36d4b1ab736cfda67183fc6ea1099097ae725cec5e85d075b759e3d5fb4791e",
            RequiredEntries = new string[]
            {
                "0Harmony.dll",
                "WreckMP",
                "WreckMP.Preloader.dll",
                "discord_game_sdk.dll",
                "opus.dll"
            },
            ForbiddenEntries = new string[] { "winhttp.dll" }
        }
    };

    private static string Sha256(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
            return Hex(sha.ComputeHash(stream));
    }

    private static string Hex(byte[] bytes)
    {
        StringBuilder value = new StringBuilder(bytes.Length * 2);
        for (int i = 0; i < bytes.Length; i++)
            value.Append(bytes[i].ToString("x2"));
        return value.ToString();
    }

    private static void CreateSubset(string root, ArchiveSpec spec)
    {
        string source = Path.Combine(root, spec.SourceName);
        string output = Path.Combine(root, spec.OutputName);
        if (!File.Exists(source))
            throw new FileNotFoundException("Required official source archive is missing.", source);

        string sourceHash = Sha256(source);
        if (!String.Equals(sourceHash, spec.ExpectedSourceHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Official source archive SHA-256 mismatch for " +
                spec.SourceName + ". Expected " + spec.ExpectedSourceHash + ", got " + sourceHash + ".");

        if (File.Exists(output))
            File.Delete(output);

        using (FileStream sourceStream = File.OpenRead(source))
        using (ZipArchive sourceZip = new ZipArchive(sourceStream, ZipArchiveMode.Read, false))
        {
            Dictionary<string, ZipArchiveEntry> entries =
                new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);

            for (int i = 0; i < sourceZip.Entries.Count; i++)
            {
                ZipArchiveEntry entry = sourceZip.Entries[i];
                if (entries.ContainsKey(entry.FullName))
                    throw new InvalidDataException("Duplicate source archive entry: " + entry.FullName);
                entries.Add(entry.FullName, entry);
            }

            for (int i = 0; i < spec.RequiredEntries.Length; i++)
                if (!entries.ContainsKey(spec.RequiredEntries[i]))
                    throw new InvalidDataException("Required source entry is missing: " + spec.RequiredEntries[i]);

            for (int i = 0; i < spec.ForbiddenEntries.Length; i++)
                if (!entries.ContainsKey(spec.ForbiddenEntries[i]))
                    throw new InvalidDataException("Expected unused upstream entry is missing: " + spec.ForbiddenEntries[i]);

            using (FileStream outputStream = new FileStream(output, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (ZipArchive outputZip = new ZipArchive(outputStream, ZipArchiveMode.Create, false))
            {
                for (int i = 0; i < spec.RequiredEntries.Length; i++)
                {
                    ZipArchiveEntry sourceEntry = entries[spec.RequiredEntries[i]];
                    ZipArchiveEntry targetEntry = outputZip.CreateEntry(
                        sourceEntry.FullName, CompressionLevel.Optimal);
                    targetEntry.LastWriteTime = sourceEntry.LastWriteTime;

                    using (Stream input = sourceEntry.Open())
                    using (Stream target = targetEntry.Open())
                        input.CopyTo(target);
                }
            }
        }

        using (FileStream verifyStream = File.OpenRead(output))
        using (ZipArchive verifyZip = new ZipArchive(verifyStream, ZipArchiveMode.Read, false))
        {
            if (verifyZip.Entries.Count != spec.RequiredEntries.Length)
                throw new InvalidDataException("Curated archive has an unexpected entry count: " + spec.OutputName);

            Dictionary<string, bool> found = new Dictionary<string, bool>(StringComparer.Ordinal);
            for (int i = 0; i < verifyZip.Entries.Count; i++)
                found.Add(verifyZip.Entries[i].FullName, true);

            for (int i = 0; i < spec.RequiredEntries.Length; i++)
                if (!found.ContainsKey(spec.RequiredEntries[i]))
                    throw new InvalidDataException("Curated archive is missing: " + spec.RequiredEntries[i]);

            for (int i = 0; i < spec.ForbiddenEntries.Length; i++)
                if (found.ContainsKey(spec.ForbiddenEntries[i]))
                    throw new InvalidDataException("Forbidden entry remains in curated archive: " + spec.ForbiddenEntries[i]);
        }

        string outputHash = Sha256(output);
        if (!String.Equals(outputHash, spec.ExpectedOutputHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Curated archive SHA-256 mismatch for " +
                spec.OutputName + ". Expected " + spec.ExpectedOutputHash + ", got " + outputHash + ".");

        FileInfo info = new FileInfo(output);
        Console.WriteLine("SOURCE_SHA256=" + sourceHash);
        Console.WriteLine("CURATED_ARCHIVE=" + output);
        Console.WriteLine("CURATED_ENTRIES=" + String.Join(", ", spec.RequiredEntries));
        Console.WriteLine("CURATED_SIZE=" + info.Length);
        Console.WriteLine("CURATED_SHA256=" + outputHash);
        Console.WriteLine("CURATED_ARCHIVE_VERIFICATION=PASS");
    }

    private static int Main(string[] args)
    {
        try
        {
            if (args == null || args.Length != 1 || !Directory.Exists(args[0]))
                throw new ArgumentException("Usage: PrepareInstallerArchives <repository-root>");

            string root = Path.GetFullPath(args[0]);
            for (int i = 0; i < Specs.Length; i++)
                CreateSubset(root, Specs[i]);

            Console.WriteLine("INSTALLER_ARCHIVES=PASS");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("INSTALLER_ARCHIVES=FAIL");
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }
}
