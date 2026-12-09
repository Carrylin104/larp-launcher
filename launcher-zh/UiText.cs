using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LarpLauncher
{
    internal static partial class UiText
    {
        internal const string PreferenceName = "launcher-ui-language.txt";
        private static readonly string PreferencePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, PreferenceName);
        internal static readonly bool English = ReadLanguage() == "en";
        private static readonly Lazy<Dictionary<string, string>> EnglishStrings =
            new Lazy<Dictionary<string, string>>(BuildEnglishStrings);

        private static string ReadLanguage()
        {
            try
            {
                var info = new FileInfo(PreferencePath);
                if (info.Exists && info.Length <= 32 && (info.Attributes & FileAttributes.ReparsePoint) == 0)
                    return File.ReadAllText(PreferencePath, Encoding.UTF8).Trim();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return "zh-Hans";
        }

        internal static void WriteLanguage(bool english)
        {
            if (File.Exists(PreferencePath) && (File.GetAttributes(PreferencePath) & FileAttributes.ReparsePoint) != 0)
                throw new IOException(English ? "The launcher language file is a link." : "启动器语言文件是链接，无法写入。");
            string temp = PreferencePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, english ? "en" : "zh-Hans", new UTF8Encoding(false));
                if (File.Exists(PreferencePath)) File.Replace(temp, PreferencePath, null);
                else File.Move(temp, PreferencePath);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static string T(string chinese)
        {
            string english;
            return English && EnglishStrings.Value.TryGetValue(chinese, out english) ? english : chinese;
        }
    }
}
