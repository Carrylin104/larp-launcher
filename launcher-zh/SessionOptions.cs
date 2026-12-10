using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace LarpLauncher
{
    internal sealed class LaunchOptionEdit
    {
        internal readonly GameFiles.EditableIni File;
        internal readonly ScriptKind Script;
        internal readonly bool Stable124;
        internal readonly string FrameRate, StreamBudget;

        internal LaunchOptionEdit(GameFiles.EditableIni file, ScriptKind script, bool stable124)
        {
            File = file;
            Script = script;
            Stable124 = stable124;
            FrameRate = (file.Document.GetEntry("frame_rate") ?? (StableWindows.Stock(script) ? "60" : "default")).ToLowerInvariant();
            StreamBudget = file.Document.Get("stream_budget").ToLowerInvariant();
        }
    }

    internal sealed partial class GameFiles
    {
        internal sealed class EditableIni
        {
            internal readonly string Path;
            internal readonly byte[] Bytes;
            internal readonly IniDocument Document;
            private readonly Encoding encoding;

            internal EditableIni(string path)
            {
                Path = path;
                Bytes = RawOrNull(path);
                using (var reader = new StreamReader(new MemoryStream(Bytes ?? new byte[0]), Utf8, true))
                {
                    Document = new IniDocument(reader.ReadToEnd(), true);
                    encoding = reader.CurrentEncoding;
                }
            }

            internal void Write(IniDocument changed)
            {
                string next = changed.Text();
                if (String.Equals(next, Document.Original, StringComparison.Ordinal)) return;
                WriteObservedText(Path, next, encoding, delegate { return EqualRaw(RawOrNull(Path), Bytes); });
            }
        }

        private void WithSessionConfigLock(Action operation)
        {
            string path = Path.Combine(Root, ".larp-launcher", "session-config.lock");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            FileStream held;
            try { held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { throw new IOException(UiText.T("另一项操作正在写入启动配置，或配置目录不可写。请稍后重试。")); }
            using (held)
            {
                if (IsGameRunning()) throw new IOException(UiText.T("游戏正在运行。请关闭游戏后再保存或重新启动。"));
                operation();
            }
        }

        internal static string[] LaunchFrameRates(ScriptKind script)
        {
            return StableWindows.Stock(script) ? new[] { "30", "40", "60" } : new[] { "default", "30", "40", "60" };
        }

        internal static int LaunchBudgetLimit(bool stable124) { return stable124 ? 1048576 : 9999999; }

        internal static bool ValidLaunchBudget(string value, bool stable124)
        {
            if (value == "default") return true;
            int mb;
            return Regex.IsMatch(value, @"\A[1-9][0-9]{0,6}\z") &&
                Int32.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out mb) && mb <= LaunchBudgetLimit(stable124);
        }

        private bool UsesStable124(bool separateChineseRuntime)
        {
            var hash=RuntimeUpdate.Fingerprint(RuntimePath(separateChineseRuntime));
            return StableWindows.Eq(hash, StableWindows.CurrentExe) || StableWindows.ModernExe(hash) ||
                VerifiedOfficialIdentity(hash) != null;
        }

        internal LaunchOptionEdit LoadLaunchOptionEdit(bool separateChineseRuntime)
        {
            ScriptKind script = DetectScript();
            if (!StableWindows.Stock(script) && script != ScriptKind.Enhanced)
                throw new IOException(UiText.T("需要已核验的 Larp 启动脚本来编辑启动参数。"));
            return new LaunchOptionEdit(new EditableIni(OptionsPath), script, UsesStable124(separateChineseRuntime));
        }

        internal LaunchOptionEdit CheckPresetFrame(LaunchOptionEdit original, string frameRate, bool separateChineseRuntime)
        {
            var current = LoadLaunchOptionEdit(separateChineseRuntime);
            if (current.Script != original.Script || !LaunchFrameRates(current.Script).Contains(frameRate))
                throw new IOException(UiText.T("启动脚本已变化。请重新读取后再选预设。"));
            if (current.FrameRate != original.FrameRate && current.FrameRate != frameRate)
                throw new IOException(UiText.T("启动帧率上限已被修改。请重新读取，或在启动参数里确认要使用的值。"));
            return current;
        }

        internal void SavePresetFrame(LaunchOptionEdit original, string frameRate, bool separateChineseRuntime)
        {
            WithSessionConfigLock(delegate
            {
                var current = CheckPresetFrame(original, frameRate, separateChineseRuntime);
                var changed = new IniDocument(current.File.Document.Original, true);
                if (changed.GetEntry("frame_rate") == frameRate) return;
                changed.Set(null, "frame_rate", frameRate);
                current.File.Write(changed);
            });
        }

        internal bool SaveLaunchOptionEdit(LaunchOptionEdit edit, string frameRate, string streamBudget, bool separateChineseRuntime)
        {
            streamBudget = streamBudget.Trim().ToLowerInvariant();
            if (streamBudget.Length == 0) streamBudget = "default";
            if (!LaunchFrameRates(edit.Script).Contains(frameRate))
                throw new IOException(UiText.T("请选择这个启动脚本支持的帧率选项。"));
            if (!ValidLaunchBudget(streamBudget, edit.Stable124))
                throw new IOException(UiText.T("流送预算请输入 default 或以下范围内的整数（MB）") + " 1–" +
                    LaunchBudgetLimit(edit.Stable124).ToString(CultureInfo.InvariantCulture));
            if (frameRate == edit.FrameRate && streamBudget == edit.StreamBudget) return false;

            WithSessionConfigLock(delegate
            {
                if (DetectScript() != edit.Script || UsesStable124(separateChineseRuntime) != edit.Stable124)
                    throw new IOException(UiText.T("启动脚本或运行库已变化。请重新打开编辑窗口。"));
                var changed = new IniDocument(edit.File.Document.Original, true);
                if (frameRate != edit.FrameRate) changed.Set(null, "frame_rate", frameRate);
                if (streamBudget != edit.StreamBudget) changed.Set(null, "stream_budget", streamBudget);
                edit.File.Write(changed);
            });
            return true;
        }
    }
}
