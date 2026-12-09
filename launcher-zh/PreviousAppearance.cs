using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace LarpLauncher
{
    // Opt-in only: callers pass an appearance.ini selected by the user. No directory enumeration,
    // guessed installation locations, game files, network lookups or writes to the source directory.
    internal sealed class PreviousAppearance
    {
        internal readonly string ThemeId, BaseTheme, ImagePath, Warning, GalleryId;
        internal readonly int Strength;
        internal readonly bool FullCover,Matched;
        internal readonly ImageSource Image;
        private const string Folder = ".larp-launcher-appearance";
        private static readonly Regex CacheName = new Regex(@"\Abackground-(?<hash>[0-9a-f]{64})\.(png|jpg)\z", RegexOptions.CultureInvariant);
        private PreviousAppearance(string theme, int strength, string path, ImageSource image, string galleryId, bool fullCover,string baseTheme,bool matched)
        { ThemeId = theme;BaseTheme=baseTheme;Matched=matched; Strength = strength; FullCover=fullCover; ImagePath = path; Image = image; Warning = ""; GalleryId = galleryId; }

        public static PreviousAppearance ReadLocal(string selectedConfig)
        {
            try
            {
                string full = LocalPath(selectedConfig);
                string dir = Path.GetDirectoryName(full);
                if (dir == null || !Eq(Path.GetFileName(full),"appearance.ini") || !Eq(Path.GetFileName(dir),Folder))
                    throw new InvalidDataException(UiText.T("请选择旧版启动器目录中 .larp-launcher-appearance 文件夹内的 appearance.ini。"));
                var pairs = new Dictionary<string,string>(StringComparer.Ordinal);
                using (var file = OpenKnown(full,4096,UiText.T("外观配置")))
                using (var reader = new StreamReader(file,new UTF8Encoding(false,true),true))
                {
                    string line;
                    while ((line=reader.ReadLine())!=null)
                    {
                        if (line.Length==0) continue;
                        int eq=line.IndexOf('=');
                        if (eq<=0) throw new InvalidDataException(UiText.T("外观配置格式有误；本次没有导入任何内容。"));
                        string key=line.Substring(0,eq), value=line.Substring(eq+1);
                        if (pairs.ContainsKey(key) || !(key=="version"||key=="theme"||key=="strength"||key=="opacity"||key=="image"||key=="gallery"||key=="linkMono"||key=="fullCover"||key=="baseTheme"||key=="paletteMode"))
                            throw new InvalidDataException(UiText.T("外观配置含重复或不受支持的字段，未导入。"));
                        pairs.Add(key,value);
                    }
                }
                string version,theme,image;
                if (!pairs.TryGetValue("version",out version) || (version!="1" && version!="2") || !pairs.TryGetValue("theme",out theme) || !pairs.TryGetValue("image",out image))
                    throw new InvalidDataException(UiText.T("无法识别外观配置版本或缺少必要字段，本次没有导入。"));
                if (!LauncherWindow.IsKnownTheme(theme)) throw new InvalidDataException(UiText.T("不支持所选外观的主题，当前外观未改变。"));
                int level=LauncherWindow.ReadStrength(pairs,version,theme);
                string gallery,cover,baseTheme,mode;
                if(!pairs.TryGetValue("baseTheme",out baseTheme))baseTheme=theme;
                if(!pairs.TryGetValue("paletteMode",out mode))mode="manual";
                if(!LauncherWindow.IsKnownTheme(baseTheme)||(mode!="manual"&&mode!="matched"))throw new InvalidDataException(UiText.T("无法识别原外观的手动配色或跟随模式。"));
                if(!pairs.TryGetValue("fullCover",out cover))cover="0";
                if(cover!="0" && cover!="1")throw new InvalidDataException(UiText.T("背景覆盖模式无效。"));
                if(pairs.TryGetValue("gallery",out gallery) && gallery.Length!=0) {
                    if(image.Length!=0 || !GalleryAssets.Known(gallery))throw new InvalidDataException(UiText.T("图库背景设置不明确或无法识别，未导入。"));
                    return new PreviousAppearance(theme,level,"",GalleryAssets.Get(gallery,false),gallery,cover=="1",baseTheme,mode=="matched");
                }
                if (image.Length==0) return new PreviousAppearance(theme,level,"",null,"",cover=="1",baseTheme,mode=="matched");
                var match=CacheName.Match(image);
                if(!match.Success) throw new InvalidDataException(UiText.T("配置引用的不是受管背景缓存；不会读取其他位置的图片。"));
                string p=Path.Combine(dir,"images",image);
                using(var hold=OpenKnown(p,LauncherBackground.MaxFileBytes,UiText.T("旧版背景缓存")))
                {
                    CheckDigest(hold,match.Groups["hash"].Value);
                    return new PreviousAppearance(theme,level,p,LauncherBackground.LoadLocal(p),"",cover=="1",baseTheme,mode=="matched");
                }
            }
            catch (Exception e) { throw Explain(e); }
        }
        public static string ImportForSave(string source,string assetsDirectory)
        {
            try
            {
                string p=LocalPath(source), dir=Path.GetDirectoryName(p);
                var match=CacheName.Match(Path.GetFileName(p));
                if(match.Success && dir!=null && Eq(Path.GetFileName(dir),"images") && Eq(Path.GetFileName(Path.GetDirectoryName(dir)),Folder))
                {
                    // The managed origin may have changed between preview and Save. Pin the exact
                    // validated bytes while the existing content-addressed importer snapshots them.
                    using(var hold=OpenKnown(p,LauncherBackground.MaxFileBytes,UiText.T("旧版背景缓存")))
                    {
                        CheckDigest(hold,match.Groups["hash"].Value);
                        return LauncherBackground.ImportLocal(p,assetsDirectory);
                    }
                }
                return LauncherBackground.ImportLocal(p,assetsDirectory);
            }
            catch(Exception e) { throw Explain(e); }
        }
        private static void CheckDigest(Stream stream,string expected)
        {
            string actual;
            using(var sha=SHA256.Create()) actual=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
            if(!Eq(actual,expected)) throw new InvalidDataException(UiText.T("旧版背景缓存已变化或损坏。请在旧版重新保存外观，或手动选择原图。"));
        }
        private static bool Eq(string a,string b) { return String.Equals(a,b,StringComparison.OrdinalIgnoreCase); }
        private static string LocalPath(string input)
        {
            if (String.IsNullOrWhiteSpace(input) || !Regex.IsMatch(input,@"^[A-Za-z]:[\\/]") || input.IndexOf(':',2)>=0 ||
                input.IndexOfAny(new[]{'\0','\r','\n'})>=0)
                throw new InvalidDataException(UiText.T("只支持本机磁盘的绝对路径，不接受网络共享、网址或设备路径。"));
            string path=Path.GetFullPath(input), root=Path.GetPathRoot(path);
            var type=new DriveInfo(root).DriveType;
            if(type!=DriveType.Fixed && type!=DriveType.Removable && type!=DriveType.Ram)
                throw new InvalidDataException(UiText.T("不接受网络映射盘；请使用本机上的旧版外观配置。"));
            foreach(var piece in path.Substring(root.Length).Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries))
            {
                string stem=piece.Split('.')[0].TrimEnd(' ','.');
                if(Regex.IsMatch(stem,@"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])\z",RegexOptions.CultureInvariant|RegexOptions.IgnoreCase))
                    throw new InvalidDataException(UiText.T("不接受设备路径。"));
            }
            return path;
        }
        private static FileStream OpenKnown(string full,int max,string label)
        {
            string root=Path.GetPathRoot(full),current=root;
            string[] parts=full.Substring(root.Length).Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries);
            for(int i=0;i<parts.Length;i++)
            {
                current=Path.Combine(current,parts[i]);
                var a=File.GetAttributes(current);
                if((a&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Device))!=0)
                    throw new InvalidDataException(label+UiText.T("位于链接或云占位路径中，不会读取。请使用已下载的普通本机文件。"));
                if(((a&FileAttributes.Directory)!=0)!=(i<parts.Length-1)) throw new InvalidDataException(label+UiText.T("不是预期的普通文件。"));
            }
            var f=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(f.Length<1 || f.Length>max){f.Dispose();throw new InvalidDataException(label+UiText.T("为空或超过大小上限，未导入。"));}
            return f;
        }
        private static IOException Explain(Exception e)
        {
            if(e is InvalidDataException) return new IOException(e.Message,e);
            if(e is FileNotFoundException||e is DirectoryNotFoundException) return new IOException(UiText.T("找不到所选旧版配置或它保存的背景缓存，没有覆盖当前外观。"),e);
            if(e is DecoderFallbackException) return new IOException(UiText.T("旧外观配置编码有误，未导入。"),e);
            if(e is UnauthorizedAccessException || e is System.Security.SecurityException) return new IOException(UiText.T("没有权限读取旧外观或写入新版缓存，请检查本地文件权限。"),e);
            var io=e as IOException;
            if(io!=null)return io;
            return new IOException(UiText.T("外观导入失败。请选择旧版启动器保存的本地配置。"),e);
        }
    }
}