using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PathOfVrising.Progression;

// Identity comes from the running servers resolved save directory, not its display name.
internal static class WorldProgressionPath
{
    internal static string Resolve(string modRoot, string runtimeSaveDirectory)
    {
        if (string.IsNullOrWhiteSpace(runtimeSaveDirectory) || !Path.IsPathFullyQualified(runtimeSaveDirectory))
            throw new InvalidOperationException("ServerRuntimeSettings.SaveDirectoryPath is not an absolute world path yet.");

        var identity = Path.TrimEndingDirectorySeparator(Path.GetFullPath(runtimeSaveDirectory));
        if (identity == Path.GetPathRoot(identity))
            throw new InvalidOperationException("Refusing a filesystem root as world identity.");
        if (OperatingSystem.IsWindows()) identity = identity.ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        // Keep mod JSON outside the game saves; never create or change the source directory.
        return Path.Combine(modRoot, "PathOfVrising", "progression", "worlds", key);
    }
}
