using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LarpLauncher
{
    // A local-only background image. In particular, never feed a user-controlled URI to WPF.
    internal static class LauncherBackground
    {
        internal const int MaxFileBytes = 16 * 1024 * 1024, MaxSide = 8192, RenderSide = 2048;
        internal const long MaxPixels = 20L * 1000 * 1000;
        private static readonly byte[] PngMagic = { 137, 80, 78, 71, 13, 10, 26, 10 };
        private static readonly uint[] CrcTable = MakeCrcTable();

        private sealed class Picture
        {
            public byte[] Data; public string Extension; public int Width, Height;
        }

        public static ImageSource LoadLocal(string path)
        {
            try { return Decode(ReadPicture(path)); }
            catch (Exception e) { throw Explain(e); }
        }
        public static string ImportLocal(string path, string assetsDirectory)
        {
            try
            {
                var picture = ReadPicture(path);
                Decode(picture); // Validate the exact snapshot we persist, not just the file name/header.
                string dir = LocalPath(assetsDirectory);
                CheckFolders(dir, true);
                Directory.CreateDirectory(dir);
                CheckFolders(dir, false);
                string hash;
                using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(picture.Data)).Replace("-", "").ToLowerInvariant();
                string target = Path.Combine(dir, "background-" + hash + picture.Extension);
                if (File.Exists(target)) { VerifyExisting(target, picture.Data); return target; }
                string tmp = Path.Combine(dir, "." + Guid.NewGuid().ToString("N") + ".tmp");
                bool own = false;
                try
                {
                    using (var file = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        own = true; file.Write(picture.Data, 0, picture.Data.Length); file.Flush(true);
                    }
                    try { File.Move(tmp, target); own = false; }
                    catch (IOException) { if (!File.Exists(target)) throw; VerifyExisting(target, picture.Data); }
                }
                finally { if (own && File.Exists(tmp)) File.Delete(tmp); }
                return target;
            }
            catch (Exception e) { throw Explain(e); }
        }
        public static Brush CreateBrush(ImageSource source)
        {
            if (source == null) return Brushes.Transparent;
            var brush = new ImageBrush(source) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
            if (brush.CanFreeze) brush.Freeze();
            return brush;
        }
        private static void VerifyExisting(string target, byte[] data)
        {
            if (!ReadSnapshot(target).SequenceEqual(data))
                throw new InvalidDataException(UiText.T("背景缓存与选图不一致，未覆盖已有文件。请先重置或更换图片。"));
        }
        private static IOException Explain(Exception e)
        {
            var invalid = e as InvalidDataException;
            if (invalid != null) return new IOException(invalid.Message, invalid);
            if (e is FileNotFoundException || e is DirectoryNotFoundException)
                return new IOException(UiText.T("找不到背景图片或其目录。请重新选择本机上的 PNG 或 JPEG 文件。"), e);
            if (e is UnauthorizedAccessException || e is System.Security.SecurityException)
                return new IOException(UiText.T("无法访问图片或背景缓存目录。请将图片复制到可读取的本机文件夹后重试。"), e);
            if (e is IOException)
                return new IOException(UiText.T("背景图片读取或保存失败。请检查文件是否完整，以及本机磁盘是否可写。"), e);
            if (e is NotSupportedException || e is FileFormatException || e is ArgumentException ||
                e is FormatException || e is OverflowException || e is InvalidOperationException ||
                e is System.Runtime.InteropServices.COMException)
                return new IOException(UiText.T("无法解码这张图片。请重新导出为标准 PNG 或 JPEG 再试。"), e);
            return new IOException(UiText.T("未能载入背景，原有外观未改变。请换一张本机 PNG 或 JPEG 图片。"), e);
        }
        private static string LocalPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || !Regex.IsMatch(path, @"^[A-Za-z]:[\\/]") ||
                path.IndexOf(':', 2) >= 0 || path.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new InvalidDataException(UiText.T("只支持本机磁盘的绝对路径；不支持网址、网络共享或设备路径。"));
            path = Path.GetFullPath(path);
            // DOS special devices may still resolve when they carry a .png extension.
            string root = Path.GetPathRoot(path);
            foreach (string piece in path.Substring(root.Length).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string stem = piece.Split('.')[0].TrimEnd(' ', '.');
                if (Regex.IsMatch(stem, @"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³])\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    throw new InvalidDataException(UiText.T("不支持 Windows 设备文件，请选择普通本机图片。"));
            }
            var drive = new DriveInfo(root);
            if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable && drive.DriveType != DriveType.Ram)
                throw new InvalidDataException(UiText.T("不支持网络映射盘。请先把图片复制到本机磁盘。"));
            return path;
        }
        // Check ancestors from the drive down, so a junction cannot silently redirect a local-looking
        // pathname onto another share. Missing cache subdirectories may be created, never image folders.
        private static void CheckFolders(string path, bool allowMissing)
        {
            string root = Path.GetPathRoot(path), cursor = root;
            foreach (string part in path.Substring(root.Length).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                cursor = Path.Combine(cursor, part);
                FileAttributes a;
                try { a = File.GetAttributes(cursor); }
                catch (FileNotFoundException) { if (allowMissing) return; throw; }
                catch (DirectoryNotFoundException) { if (allowMissing) return; throw; }
                if ((a & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException(UiText.T("不支持符号链接、目录联接或云占位文件。请复制到普通本机文件夹。"));
                if ((a & FileAttributes.Directory) == 0) throw new InvalidDataException(UiText.T("背景路径中的一个目录不是文件夹。"));
            }
        }
        private static byte[] ReadSnapshot(string path)
        {
            CheckFolders(Path.GetDirectoryName(path), false);
            FileAttributes attr = File.GetAttributes(path);
            if ((attr & (FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Offline)) != 0)
                throw new InvalidDataException(UiText.T("请选择已下载到本机的普通图片文件，不支持目录、链接或云占位文件。"));
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                long len = file.Length;
                if (len <= 0 || len > MaxFileBytes) throw new InvalidDataException(UiText.T("背景图片为空或超过 16 MiB，请缩小后再试。"));
                byte[] data = new byte[(int)len];
                int at = 0, n;
                while (at < data.Length && (n = file.Read(data, at, data.Length - at)) > 0) at += n;
                if (at != data.Length || file.ReadByte() != -1) throw new InvalidDataException(UiText.T("图片在读取时发生变化，请重新选择。"));
                return data;
            }
        }
        private static Picture ReadPicture(string raw)
        {
            string path = LocalPath(raw), ext = Path.GetExtension(path).ToLowerInvariant();
            bool png = ext == ".png";
            if (!png && ext != ".jpg" && ext != ".jpeg") throw new InvalidDataException(UiText.T("仅支持 PNG 和 JPEG（.png、.jpg、.jpeg）背景。"));
            byte[] data = ReadSnapshot(path);
            var picture = new Picture { Data = data, Extension = png ? ".png" : ".jpg" };
            if (png) ReadPng(picture); else ReadJpeg(picture);
            return picture;
        }
        private static int U16(byte[] b, int i) { return (b[i] << 8) | b[i+1]; }
        private static uint U32(byte[] b, int i) { return ((uint)b[i] << 24) | ((uint)b[i+1] << 16) | ((uint)b[i+2] << 8) | b[i+3]; }
        private static void Dimensions(Picture pic, long w, long h)
        {
            if (w <= 0 || h <= 0 || w > MaxSide || h > MaxSide || w*h > MaxPixels)
                throw new InvalidDataException(UiText.T("背景图片尺寸过大或无效：单边最多 8192 像素，总计不超过 2000 万像素。"));
            pic.Width = (int)w; pic.Height = (int)h;
        }
        private static uint[] MakeCrcTable()
        {
            var t = new uint[256];
            for (uint i = 0; i < t.Length; i++) { uint c = i; for(int j=0;j<8;j++) c = (c&1)!=0 ? 0xedb88320U^(c>>1) : c>>1; t[i]=c; }
            return t;
        }
        private static void ReadPng(Picture pic)
        {
            byte[] b=pic.Data;
            if(b.Length<45 || !PngMagic.SequenceEqual(b.Take(8))) throw new InvalidDataException(UiText.T("文件内容不是 PNG，或图片不完整。"));
            int off=8, chunks=0; bool idat=false, end=false;
            while(off<=b.Length-12)
            {
                uint n=U32(b,off), kind=U32(b,off+4);
                if(n>b.Length-off-12 || ++chunks>65536) throw new InvalidDataException(UiText.T("PNG 数据块不完整或异常。"));
                int len=(int)n, mark=off+8+len;
                if(chunks==1)
                {
                    if(kind!=0x49484452U || len!=13) throw new InvalidDataException(UiText.T("PNG 文件头不完整。"));
                    Dimensions(pic,U32(b,off+8),U32(b,off+12));
                }
                else if(kind==0x49484452U) throw new InvalidDataException(UiText.T("PNG 图片头重复。"));
                if(kind==0x6163544cU) throw new InvalidDataException(UiText.T("暂不支持动画 PNG。请导出为单张静态图片。"));
                uint crc=0xffffffffU; for(int k=off+4;k<mark;k++) crc=CrcTable[(crc^b[k])&255]^(crc>>8);
                if((crc^0xffffffffU)!=U32(b,mark)) throw new InvalidDataException(UiText.T("PNG 校验失败，图片可能已损坏，请重新导出。"));
                if(kind==0x49444154U && len>0) idat=true;
                off=mark+4;
                if(kind==0x49454e44U) {end=len==0 && off==b.Length; break;}
            }
            if(!end || !idat) throw new InvalidDataException(UiText.T("PNG 图片缺少完整像素数据。"));
        }
        private static void ReadJpeg(Picture pic)
        {
            byte[] b=pic.Data;
            if(b.Length<10 || b[0]!=255 || b[1]!=216 || b[b.Length-2]!=255 || b[b.Length-1]!=217)
                throw new InvalidDataException(UiText.T("文件不是完整的 JPEG，或扩展名与内容不符。"));
            int at=2;
            while(at<b.Length-2)
            {
                if(b[at++]!=255) break; while(at<b.Length && b[at]==255) at++;
                if(at>=b.Length) break;
                int marker=b[at++];
                if(marker==0xda || marker==0xd9) break;
                if(marker==1 || (marker>=0xd0 && marker<=0xd7)) continue;
                if(at>b.Length-2) break;
                int len=U16(b,at);
                if(len<2 || len>b.Length-at) break;
                if(marker==0xc0 || marker==0xc1 || marker==0xc2)
                {
                    if(len<8) break;
                    Dimensions(pic,U16(b,at+5),U16(b,at+3)); return;
                }
                at+=len;
            }
            throw new InvalidDataException(UiText.T("JPEG 缺少可识别的图像尺寸。请导出为标准或渐进式 JPEG。"));
        }
        private static ImageSource Decode(Picture pic)
        {
            using(var stream=new MemoryStream(pic.Data,false))
            {
                var b=new BitmapImage();
                b.BeginInit(); b.CacheOption=BitmapCacheOption.OnLoad;
                b.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
                if(Math.Max(pic.Width,pic.Height)>RenderSide)
                {
                    if(pic.Width>=pic.Height) b.DecodePixelWidth=RenderSide; else b.DecodePixelHeight=RenderSide;
                }
                b.StreamSource=stream; b.EndInit();
                if(b.PixelWidth<=0 || b.PixelHeight<=0 || Math.Max(b.PixelWidth,b.PixelHeight)>RenderSide)
                    throw new InvalidDataException(UiText.T("背景解码尺寸异常。"));
                // Force pixel decoding now rather than deferring errors to a later WPF repaint.
                var pixels=new FormatConvertedBitmap(b,PixelFormats.Pbgra32,null,0);
                var rendered=new WriteableBitmap(pixels); rendered.Freeze(); return rendered;
            }
        }
    }
}