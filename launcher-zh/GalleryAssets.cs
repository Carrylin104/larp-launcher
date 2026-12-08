using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LarpLauncher
{
    internal static class GalleryAssets
    {
        public static readonly string[] Ids = { "abyss-glow", "dusk-shore", "quiet-blueprint" };
        public static readonly string[] Names = { "深海微光", "暮色海岸", "低对比蓝图" };
        public static readonly string[] Descriptions = { "墨蓝海水和细微荧光", "梅紫海岸与珊瑚色潮线", "冷蓝抽象等深线" };
        private static readonly Dictionary<string, ImageSource> thumbs=new Dictionary<string,ImageSource>();
        private static readonly Dictionary<string, ImageSource> images=new Dictionary<string,ImageSource>();
        public static bool Known(string id){return Array.IndexOf(Ids,id)>=0;}
        public static string Name(string id){int i=Array.IndexOf(Ids,id);return i<0?"":Names[i];}
        public static ImageSource Get(string id,bool thumbnail){
            if(!Known(id))throw new InvalidDataException("没有找到这款内置背景。");
            var cache=thumbnail?thumbs:images;ImageSource found;
            if(cache.TryGetValue(id,out found))return found;
            using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("Larp.Gallery."+id+".jpg")){
                if(src==null)throw new InvalidDataException("内置图库不完整。请使用完整的图库预览版本。");
                var pic=new BitmapImage();pic.BeginInit();pic.CacheOption=BitmapCacheOption.OnLoad;pic.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
                if(thumbnail)pic.DecodePixelWidth=224;pic.StreamSource=src;pic.EndInit();pic.Freeze();found=pic;
            }
            cache.Add(id,found);return found;
        }
    }
}