using System;
using System.IO;
using System.Text;

namespace LarpLauncher
{
    // Local evidence written only after verifying a GitHub release asset and its extracted pair.
    internal sealed class OfficialRuntimeIdentity
    {
        internal const string FileName = ".larp-official-full";
        internal readonly string Tag, PackageHash, ExeHash, ScriptHash;

        internal OfficialRuntimeIdentity(string tag, string packageHash, string exeHash, string scriptHash)
        {
            Tag = tag;
            PackageHash = packageHash;
            ExeHash = exeHash;
            ScriptHash = scriptHash;
        }

        internal bool Matches(string exeHash, string scriptHash)
        {
            return StableWindows.Eq(ExeHash, exeHash) && StableWindows.Eq(ScriptHash, scriptHash);
        }

        internal static OfficialRuntimeIdentity Read(string path)
        {
            if (!RuntimeBundle.Exists(path)) return null;
            var file = new FileInfo(path);
            if (!file.Exists || file.Length < 1 || file.Length > 512) return null;
            RuntimeBundle.EnsureUnlinked(path);
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length != 4 ||
                !StableWindows.Eq(ReleaseCatalog.FutureFullTag("larp-" + lines[0] + "-windows-FULL.zip"), lines[0]) ||
                !ReleaseCatalog.Sha256(lines[1]) || !ReleaseCatalog.Sha256(lines[2]) || !ReleaseCatalog.Sha256(lines[3]))
                return null;
            return new OfficialRuntimeIdentity(lines[0], lines[1], lines[2], lines[3]);
        }

        internal void Write(string path)
        {
            File.WriteAllLines(path, new[] { Tag, PackageHash, ExeHash, ScriptHash }, new UTF8Encoding(false));
        }
    }
}
