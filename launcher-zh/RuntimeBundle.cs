using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    internal sealed class RuntimeBundle
    {
        public const string WorkDirectory = ".larp-bundle-swap";
        public const string BackupDirectory = ".larp-bundle-backup";
        private const string PlanFile = "plan.txt";
        private const string CommitFile = "committed";
        public static readonly string[] AssetDirectories = { "shader-replace", "D3D12", "dlss", "fsr" };
        public static readonly string[] AssetFiles = { "SDL3.dll", "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" };
        private static readonly string[] Managed = AssetDirectories.Concat(AssetFiles).Concat(new[]
        {
            "launch.ps1", "larp.exe", "larp.previous.bak", ".larp-releases.ini", OfficialRuntimeIdentity.FileName, BackupDirectory
        }).ToArray();
        private readonly string bin, work, incoming, displaced;
        private readonly string[] managed;
        private readonly bool runtimeBundle;

        public RuntimeBundle(string bin) : this(bin, WorkDirectory, Managed)
        {
        }

        internal RuntimeBundle(string bin, string workDirectory, string[] managed)
        {
            this.bin = bin;
            this.managed = managed;
            runtimeBundle = ReferenceEquals(managed, Managed);
            work = Path.Combine(bin, workDirectory);
            incoming = Path.Combine(work, "incoming");
            displaced = Path.Combine(work, "displaced");
        }

        public bool Pending { get { return Exists(work); } }

        internal static bool IsRuntimeDll(string name)
        {
            // A future package can introduce a DLL directly in bin. Never accept paths in the swap plan.
            return Regex.IsMatch(name, @"\A[a-z0-9_][a-z0-9_.-]{0,63}\.dll\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) && RuntimeUpdate.ArchivePath(name) != null;
        }
        public string Active(string name) { return Path.Combine(bin, name); }
        public string Staged(string name) { return Path.Combine(incoming, name); }

        public void Begin()
        {
            EnsureUnlinked(bin);
            Recover();
            Directory.CreateDirectory(incoming);
            Directory.CreateDirectory(displaced);
        }

        public void Commit(IEnumerable<string> names)
        {
            var plan = names.Select(name => new SwapEntry(name, Exists(Active(name)))).ToArray();
            foreach (var item in plan)
            {
                CheckTree(Active(item.Name));
                CheckTree(Staged(item.Name));
            }
            WriteMarker(Path.Combine(work, PlanFile), String.Join("\n",
                plan.Select(item => (item.HadOriginal ? "1 " : "0 ") + item.Name)));
            foreach (var item in plan)
            {
                if (item.HadOriginal) Move(Active(item.Name), Path.Combine(displaced, item.Name));
                if (Exists(Staged(item.Name))) Move(Staged(item.Name), Active(item.Name));
            }
            WriteMarker(Path.Combine(work, CommitFile), "");
        }

        public void Recover()
        {
            if (!Pending) return;
            EnsureUnlinked(bin);
            CheckTree(work);
            string planPath = Path.Combine(work, PlanFile);
            if (File.Exists(planPath) && !File.Exists(Path.Combine(work, CommitFile)))
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var plan = new List<SwapEntry>();
                foreach (string line in File.ReadAllLines(planPath, Encoding.UTF8))
                {
                    if (line.Length < 3 || (line[0] != '0' && line[0] != '1') || line[1] != ' ' ||
                        (!managed.Contains(line.Substring(2), StringComparer.Ordinal) &&
                        !(runtimeBundle && IsRuntimeDll(line.Substring(2)))) || !seen.Add(line.Substring(2)))
                        throw new IOException(UiText.T("上一次更新的恢复记录无效。"));
                    plan.Add(new SwapEntry(line.Substring(2), line[0] == '1'));
                }
                foreach (var item in Enumerable.Reverse(plan))
                {
                    string original = Path.Combine(displaced, item.Name);
                    string active = Active(item.Name);
                    if (!Exists(original) && item.HadOriginal) continue;
                    if (Exists(active))
                    {
                        CheckTree(active);
                        Move(active, Path.Combine(work, "failed-" + item.Name));
                    }
                    if (Exists(original)) Move(original, active);
                }
            }
            // Once recovery or commit is complete, discard the plan before any scratch files.
            File.Delete(planPath);
            foreach (string file in Directory.EnumerateFiles(work, "*", SearchOption.AllDirectories))
            {
                var attributes = File.GetAttributes(file);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
            }
            Directory.Delete(work, true);
        }

        public static bool Exists(string path) { return File.Exists(path) || Directory.Exists(path); }

        public static void Copy(string source, string destination)
        {
            if (!Exists(source)) return;
            CheckTree(source);
            if (File.Exists(source))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(source, destination, true);
                return;
            }
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(destination, file.Substring(source.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }
        }

        public static bool SameContents(string first, string second)
        {
            CheckTree(first);
            CheckTree(second);
            if (!Exists(first) || !Exists(second)) return !Exists(first) && !Exists(second);
            if (File.Exists(first))
                return File.Exists(second) && SameFile(first, second);
            if (!Directory.Exists(second)) return false;
            string[] files = Directory.GetFiles(first, "*", SearchOption.AllDirectories);
            if (files.Length != Directory.GetFiles(second, "*", SearchOption.AllDirectories).Length) return false;
            return files.All(file =>
            {
                string other = Path.Combine(second, file.Substring(first.Length + 1));
                return File.Exists(other) && SameFile(file, other);
            });
        }

        private static bool SameFile(string first, string second)
        {
            return new FileInfo(first).Length == new FileInfo(second).Length &&
                RuntimeUpdate.Fingerprint(first) == RuntimeUpdate.Fingerprint(second);
        }

        private static void Move(string source, string destination)
        {
            if (Directory.Exists(source)) Directory.Move(source, destination);
            else File.Move(source, destination);
        }

        internal static void CheckTree(string path)
        {
            if (!Exists(path)) return;
            EnsureUnlinked(path);
            if (Directory.Exists(path))
                foreach (var child in Directory.EnumerateFileSystemEntries(path))
                    CheckTree(child);
        }

        internal static void EnsureUnlinked(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(UiText.T("更新目录含链接，无法安全替换 ") + Path.GetFileName(path) + "。");
        }

        private static void WriteMarker(string path, string text)
        {
            string next = path + ".next";
            using (var stream = new FileStream(next, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var data = Encoding.UTF8.GetBytes(text);
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
            File.Move(next, path);
        }

        private sealed class SwapEntry
        {
            public readonly string Name;
            public readonly bool HadOriginal;
            public SwapEntry(string name, bool hadOriginal) { Name = name; HadOriginal = hadOriginal; }
        }
    }
}
