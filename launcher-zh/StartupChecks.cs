using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace LarpLauncher
{
    internal sealed partial class GameFiles
    {
        private static readonly string[] LaunchKeys = { "frame_rate", "stream_budget", "prompt_style", "save_profile" };
        private static readonly string[] LaunchDefaults = { "default", "default", "auto", "default" };

        // Mirror bin\launch.ps1: keys and values are case-insensitive, comments start at ; or #,
        // and the last duplicate wins. Diagnose malformed/unknown lines instead of invoking PowerShell.
        private Dictionary<string, string> ReadLaunchOptions(List<string> issues, ScriptKind script, bool stable124)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var lineFor = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < LaunchKeys.Length; i++) values[LaunchKeys[i]] = LaunchDefaults[i];
            bool stock=StableWindows.Stock(script);
            if(stock)values["frame_rate"]="60";
            using (var lines = new StringReader(ReadText(OptionsPath)))
            {
                int lineNo = 0;
                string line;
                while ((line = lines.ReadLine()) != null)
                {
                    lineNo++;
                    int comment = line.IndexOfAny(new[] { ';', '#' });
                    if (comment >= 0) line = line.Substring(0, comment);
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    int equals = line.IndexOf('=');
                    string key = equals < 0 ? "" : line.Substring(0, equals).Trim().ToLowerInvariant();
                    if (equals < 0 || !values.ContainsKey(key) || (stock && !String.Equals(key,"frame_rate",StringComparison.OrdinalIgnoreCase) && !String.Equals(key,"stream_budget",StringComparison.OrdinalIgnoreCase)))
                    {
                        if (StableWindows.ModernStock(script)) continue; // upstream warns and skips unknown/malformed lines
                        issues.Add(UiText.T("options.ini 第 ") + lineNo + UiText.T(" 行：") + (equals < 0 ?
                            UiText.T("应写成 选项名 = 值；注释请以 ; 开头。") :
                            UiText.T("不支持“") + Ellipsis(key, 36) + UiText.T("”；支持 ") + String.Join("、", stock?new[]{"frame_rate","stream_budget"}:LaunchKeys) + "。"));
                        continue;
                    }
                    values[key] = line.Substring(equals + 1).Trim().ToLowerInvariant();
                    lineFor[key] = lineNo;
                }
            }
            Action<string, bool, string> validate = delegate(string key, bool valid, string expected)
            {
                if (!valid)
                    issues.Add(UiText.T("options.ini 第 ") + lineFor[key] + UiText.T(" 行：") + key + UiText.T(" 应为 ") + expected +
                        UiText.T("，当前为“") + Ellipsis(values[key], 24) + "”。");
            };
            validate("frame_rate", LaunchFrameRates(script).Contains(values["frame_rate"]), stock?UiText.T("30、40 或 60（官方标准脚本不接受 default）"):UiText.T("default、30、40 或 60"));
            validate("stream_budget", ValidLaunchBudget(values["stream_budget"], false), UiText.T("default 或 1–9999999 的整数（MB）"));
            if(stable124 && ValidLaunchBudget(values["stream_budget"], false) && !ValidLaunchBudget(values["stream_budget"], true))
                issues.Add(EditorField.L("stream_budget 超出已识别运行库的 1–1048576 MB 范围，未修改配置。","stream_budget is outside this runtime’s 1–1048576 MB range. No changes made."));
            validate("prompt_style", PromptStyles.Contains(values["prompt_style"]), UiText.T("auto、xbox、playstation 或 keys"));
            bool validId = SaveLibrary.IsId(values["save_profile"]);
            validate("save_profile", validId, UiText.T("default 或 32 位十六进制档案编号"));
            if (validId && !Saves.Ready(values["save_profile"])) issues.Add(UiText.T("所选存档档案不存在或不完整，请在“存档管理”切换到现有档案。"));
            return values;
        }
        private static string Ellipsis(string text, int limit)
        {
            text = Regex.Replace(text, @"[\p{C}]", "?");
            return text.Length <= limit ? text : text.Substring(0, limit) + "…";
        }
        public string CheckBeforeLaunch(string selectedFolder, bool needsSeparateChineseRuntime)
        {
            var issues = new List<string>();
            var remedy = LaunchRemedy.None;
            if (!ValidGame(selectedFolder)) issues.Add(UiText.T("游戏目录无效。用“选择游戏目录”定位到含 ") + Title + UiText.T(" 的文件夹。"));
            if (!File.Exists(ScriptPath)) issues.Add(UiText.T("缺少 bin\\launch.ps1。请核对启动器所在目录与安装包。"));
            if (!File.Exists(RuntimePath(needsSeparateChineseRuntime)))
                issues.Add(UiText.T("缺少 bin\\") + RuntimeName(needsSeparateChineseRuntime) + UiText.T("。请核对“运行库”选择或安装目录。"));
            var script=DetectScript();
            if(script==ScriptKind.Unverified)issues.Add(UiText.T("启动脚本指纹未核验，不传入参数。请核对文件来源，恢复已验证的脚本后重新读取。"));
            if(StableWindows.Stock(script) && needsSeparateChineseRuntime)issues.Add(UiText.T("官方标准脚本不接受中文版启动参数；请用运行库默认语言或已核验的增强脚本。"));
            var opt = ReadLaunchOptions(issues,script,UsesStable124(needsSeparateChineseRuntime));
            if (issues.Count != 0)
            {
                if (!ValidGame(selectedFolder)) remedy = LaunchRemedy.GameFolder;
                else if (script == ScriptKind.Missing || script == ScriptKind.Unverified || !File.Exists(RuntimePath(false))) remedy = LaunchRemedy.Runtime;
                else if (needsSeparateChineseRuntime && (StableWindows.Stock(script) || !File.Exists(RuntimePath(true)))) remedy = LaunchRemedy.Language;
                else if (!SaveLibrary.IsId(opt["save_profile"]) || !Saves.Ready(opt["save_profile"])) remedy = LaunchRemedy.Save;
                else remedy = LaunchRemedy.Options;
                string rest = issues.Count > 6 ? UiText.T("\n另有 ") + (issues.Count - 6) + UiText.T(" 项；修复后可重新检查。") : "";
                throw new LaunchCheckError(remedy, String.Join("\n", issues.Take(6).Select(s => "• " + s)) + rest + UiText.T("\n启动器目录：") + Root);
            }
            string frame = opt["frame_rate"] == "default" ? UiText.T("由 F10 / 画面配置控制") : opt["frame_rate"] + " FPS";
            string budget = opt["stream_budget"] == "default" ? UiText.T("运行库默认") : opt["stream_budget"] + " MB";
            string prompt = opt["prompt_style"] == "auto" ? UiText.T("自动") : opt["prompt_style"];
            return UiText.T("已找到所选游戏文件、启动脚本和运行库；存档档案选择和 options.ini 格式通过检查。") +
                UiText.T("\n启动入口：")+StableWindows.Describe(script)+UiText.T("\n帧率：") + frame + UiText.T("　流送预算：") + budget + UiText.T("　按键提示：") + prompt + UiText.T("\n启动器目录：") + Root;
        }

        private string ActiveGraphicsPath(out string id)
        {
            id = SaveProfileId;
            if (!SaveLibrary.IsId(id) || !Saves.Ready(id))
                throw new IOException(UiText.T("当前存档档案失效，未改动画面配置。请先在“存档管理”选择有效档案。"));
            return Path.Combine(Saves.TitleDirectory(id), "settings.ini");
        }
        private string UndoPath(string id)
        {
            return Path.Combine(Root, ".larp-launcher", "graphics-undo", id + ".undo");
        }
        private static string Digest(byte[] bytes)
        {
            using (var hash = SHA256.Create()) return Convert.ToBase64String(hash.ComputeHash(bytes));
        }
        private static byte[] RawOrNull(string path)
        {
            try { return File.ReadAllBytes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
        private static bool EqualRaw(byte[] a, byte[] b)
        {
            return a == null || b == null ? a == null && b == null : a.SequenceEqual(b);
        }
        private static string DecodeRaw(byte[] bytes)
        {
            if (bytes == null) return "";
            using (var reader = new StreamReader(new MemoryStream(bytes), Utf8, true)) return reader.ReadToEnd();
        }
        // Atomically replace only the previously observed version. If the file changed in
        // the short pre-replace window, retain the superseded bytes as a separate recovery copy.
        private static void SwapObserved(string path, byte[] expected, byte[] next)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string previous = path + "." + Guid.NewGuid().ToString("N") + ".recovery";
            try
            {
                File.WriteAllBytes(temp, next);
                if (!EqualRaw(RawOrNull(path), expected)) throw new IOException(UiText.T("配置文件已被其他程序修改，未覆盖。请重新读取。"));
                if (expected == null) { File.Move(temp, path); return; }
                File.Replace(temp, path, previous, true);
                if (!EqualRaw(RawOrNull(previous), expected))
                    throw new IOException(UiText.T("保存时发生并发修改。替换前的文件已保留在：") + previous);
                File.Delete(previous);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        private void WithGraphicsLock(string id, Action operation)
        {
            string lockPath = UndoPath(id) + ".lock";
            Directory.CreateDirectory(Path.GetDirectoryName(lockPath));
            FileStream held;
            try { held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) { throw new IOException(UiText.T("另一项操作正在写入该档案，或配置目录不可写。请稍后重试。")); }
            using (held) operation();
        }
        private void SaveRecoverable(string path, string id, string expectedText, string nextText)
        {
            if (String.Equals(expectedText, nextText, StringComparison.Ordinal)) return;
            byte[] previous = RawOrNull(path);
            if (!String.Equals(DecodeRaw(previous), expectedText, StringComparison.Ordinal))
                throw new IOException(UiText.T("配置文件已被其他程序修改，未保存。请重新读取。"));
            byte[] next = Utf8.GetBytes(nextText);
            string undo = UndoPath(id);
            // Bind the receipt to both exact byte sequences, including any original UTF BOM.
            string record = "larp-graphics/1\n" + Digest(next) + "\n" + (previous == null ? "absent" : Digest(previous)) + "\n" +
                (previous == null ? "" : Convert.ToBase64String(previous));
            string oldRecord = ReadText(undo);
            WriteText(undo, oldRecord, record);
            try { SwapObserved(path, previous, next); }
            catch
            {
                // Retain a valid receipt if the OS committed the write before reporting an error.
                if (!EqualRaw(RawOrNull(path), next)) WriteText(undo, record, oldRecord);
                throw;
            }
        }
        public void UndoGraphics()
        {
            string id;
            string path = ActiveGraphicsPath(out id);
            if (!File.Exists(UndoPath(id))) throw new IOException(UiText.T("此档案没有可撤销的画面保存。只记录用此版本保存的最近一次。"));
            WithGraphicsLock(id, delegate { UndoGraphicsLocked(path, id); });
        }
        private void UndoGraphicsLocked(string path, string id)
        {
            string undo = UndoPath(id);
            string receipt = ReadText(undo);
            if (receipt.Length == 0) throw new IOException(UiText.T("此档案没有可撤销的画面保存。只记录用此版本保存的最近一次。"));
            string[] part = receipt.Split('\n');
            if (part.Length != 4 || part[0] != "larp-graphics/1") throw new IOException(UiText.T("撤销记录格式不正确，未修改画面配置。"));
            byte[] current = RawOrNull(path);
            if (current == null || part[1] != Digest(current))
                throw new IOException(UiText.T("配置文件在上次保存后又被修改或移走，未覆盖。请重新读取当前配置。"));
            if (part[2] == "absent")
            {
                if (part[3].Length != 0) throw new IOException(UiText.T("撤销记录不完整，未修改画面配置。"));
                // Original was absent. Keep the undone file separate; do not remove other files.
                string archived = Path.Combine(Path.GetDirectoryName(undo), id + "." + Guid.NewGuid().ToString("N") + ".undone");
                File.Move(path, archived);
                if (!EqualRaw(RawOrNull(archived), current))
                {
                    if (!File.Exists(path)) File.Move(archived, path);
                    throw new IOException(UiText.T("配置文件同时被其他程序修改。已保留该版本，请重新读取。"));
                }
                File.Delete(archived);
            }
            else
            {
                byte[] original;
                try { original = Convert.FromBase64String(part[3]); }
                catch (FormatException) { throw new IOException(UiText.T("撤销记录损坏，未修改画面配置。")); }
                if (Digest(original) != part[2]) throw new IOException(UiText.T("撤销记录校验失败，未修改画面配置。"));
                SwapObserved(path, current, original);
            }
            // Stale records cannot be replayed against a new file version.
            WriteText(undo, receipt, "");
        }
    }

    internal sealed partial class LauncherWindow
    {
        private void CheckLaunchAction()
        {
            try
            {
                string report = RunSetupPreflight();
                if (report == null) { ShowLaunchActivity(); return; }
                Say(UiText.T("启动前检查通过。没有启动游戏。"), false);
                MessageBox.Show(this, report + UiText.T("\n\n此次检查没有启动游戏，也不代表实机运行已验证。"), UiText.T("启动前检查 · 通过"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception error)
            {
                SetLaunchIssue(error);
                ShowLaunchActivity();
            }
        }
        private void UndoGraphicsAction()
        {
            RequireIdle();
            if (updating || backingUpSave) throw new IOException(UiText.T("请等待当前操作完成后再撤销。"));
            if (pending.Count != 0) throw new IOException(UiText.T("有未保存的修改。请先保存，或点击“重新读取”放弃草稿，再撤销上次保存。"));
            if (MessageBox.Show(this, UiText.T("将恢复本档案上一次保存画面设置之前的状态，不改动存档进度。继续？"),
                UiText.T("撤销上次画面保存"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            game.UndoGraphics();
            baseline = game.ReadGraphics();
            SelectTab(tab);
            UpdateControls();
            Say(UiText.T("已撤销本档案上次画面保存。存档进度未改动。"), false);
        }
    }
}
