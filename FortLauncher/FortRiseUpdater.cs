using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Microsoft.Extensions.Logging;

namespace FortLauncher;

internal static class FortRiseUpdater
{
    private const string UpdateFolder = "FortRiseUpdate";
    private const string CleanupFile = "cleanup.txt";

    public static void ApplyPendingUpdate(string baseDirectory, ILogger logger)
    {
        var updateDirectory = Path.Combine(baseDirectory, UpdateFolder);
        CleanupReplacedFiles(updateDirectory, logger);

        var zipPath = Path.Combine(updateDirectory, "update.zip");
        if (!File.Exists(zipPath))
        {
            return;
        }

        logger.LogInformation("Installing pending FortRise update from {zipPath}.", zipPath);

        List<string> replaced = [];
        try
        {
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var entry in zip.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name) || !TryGetDestination(baseDirectory, entry.FullName, out string destination))
                    {
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    if (File.Exists(destination))
                    {
                        try
                        {
                            File.Delete(destination);
                        }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                        {
                            // files in use (like this launcher on Windows) can be renamed but not deleted
                            File.Move(destination, destination + ".old", true);
                            replaced.Add(destination + ".old");
                        }
                    }

                    entry.ExtractToFile(destination, false);
                }
            }

            File.Delete(zipPath);
            logger.LogInformation("FortRise update installed.");
        }
        catch (Exception e)
        {
            logger.LogError("Failed to install the FortRise update: {error}", e);
            File.Move(zipPath, Path.Combine(updateDirectory, "update.failed.zip"), true);
        }

        if (replaced.Count > 0)
        {
            File.WriteAllLines(Path.Combine(updateDirectory, CleanupFile), replaced);
        }
    }

    private static bool TryGetDestination(string baseDirectory, string entryPath, out string destination)
    {
        destination = "";
        var normalized = entryPath.Replace('\\', '/');
        int slash = normalized.IndexOf('/');
        if (slash < 0)
        {
            return false;
        }

        string root = normalized[..slash];
        string relative = normalized[(slash + 1)..];

        // win/linux zips have a top "FortRise/" folder, the osx zip has "FortRise.app/" and the launcher runs from Contents/MacOS
        string targetRoot = root switch
        {
            "FortRise" => baseDirectory,
            "FortRise.app" => Path.GetFullPath(Path.Combine(baseDirectory, "..", "..")),
            _ => ""
        };

        if (string.IsNullOrEmpty(targetRoot))
        {
            return false;
        }

        targetRoot = Path.GetFullPath(targetRoot);
        destination = Path.GetFullPath(Path.Combine(targetRoot, relative));
        return destination.StartsWith(Path.TrimEndingDirectorySeparator(targetRoot) + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static void CleanupReplacedFiles(string updateDirectory, ILogger logger)
    {
        var cleanupPath = Path.Combine(updateDirectory, CleanupFile);
        if (!File.Exists(cleanupPath))
        {
            return;
        }

        List<string> remaining = [];
        foreach (var file in File.ReadAllLines(cleanupPath))
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                logger.LogDebug("Could not remove {file} yet: {error}", file, e.Message);
                remaining.Add(file);
            }
        }

        if (remaining.Count > 0)
        {
            File.WriteAllLines(cleanupPath, remaining);
        }
        else
        {
            File.Delete(cleanupPath);
        }
    }
}
