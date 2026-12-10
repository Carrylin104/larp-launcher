using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LarpLauncher
{
    internal sealed class LiveSwatch : INotifyPropertyChanged
    {
        private Color color;
        public Color Color { get { return color; } set { if(color==value)return; color=value; var h=PropertyChanged; if(h!=null)h(this,new PropertyChangedEventArgs("Color")); } }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    internal sealed partial class LauncherWindow
    {
        private const int AppearanceTab = 5;
        private static readonly string[] PaletteKeys = "Canvas Surface Input Hover Rule ControlBorder ScrollHandle Text Muted Accent AccentInk AccentWash Focus OnAccent Success Error Banner BannerRibbons BrandMark PrimaryHover".Split(' ');
        private static readonly string[][] Palettes = {
            "F1F5F4 FFFFFF FFFFFF E8F4F1 D3DFDE ADBFBD 8BA5A2 183335 496466 006B64 00564F DDEFEA 05756E FFFFFF 13644E A1274A 17353B 72ABA0 166C63 00564F".Split(' '),
            "15232A 203139 253D45 304A52 3D535A 67858A 719497 ECF5F4 B2CBD0 216C68 99E3D4 2C494B A2E4DE FFFFFF A4E6BA FFB8C2 103E44 529388 216D65 185550".Split(' '),
            "292330 352D3F 413649 574555 57465F 8F778B 9B859D F8EFF2 D9C5CD 87465E FFC2C1 533A4B F2B7A7 FFFFFF B4DDB9 FFB4BF 512C43 C88989 8F4564 6A354B".Split(' '),
            "F3F4F5 FFFFFF FFFFFF ECEEF0 D8DCDE ACB3B8 89939A 23272C 414D53 465057 33414A E3E8EA 495C69 FFFFFF 326445 942B46 30383C 78888C 45545D 344047".Split(' '),
            "1E1F22 292B2E 303336 3C3F44 46494B 787D82 838A8F F4F4F5 CCCED0 50555C DADEE2 3B3E43 DADDE2 FFFFFF BDDABF FFADB7 242528 80868B 54595F 41474D".Split(' '),
            "FBF5E8 FFFBF2 FFFCF5 F6E7CA E5D9C0 B6A482 A18B63 392D21 5E4D37 875400 6C4300 F7E6BC 875500 FFFFFF 3D6540 9B3636 4E381B D9AA61 875400 674002".Split(' '),
            "EEF4FC FAFCFF FFFFFF E3EFFD CBD9E9 9EAFCA 839AB6 192D46 3E526F 1C59A5 164777 D9E8FD 1B60B6 FFFFFF 26613E 9B2E4F 183C6D 789FD5 215FA6 12477F".Split(' '),
            "1C271F 27372B 304237 374E3C 415745 748F73 7C9779 EDF3E6 C0CEB5 4D6637 C0DC91 384933 D2E8AA FFFFFF CCE7A3 FFB7AC 32412B 9CBA76 4A6839 364F29".Split(' '),
            "232035 302C46 39344D 494260 514B67 877D9E 9A8FB3 F4F0FF CFC9E5 6649A3 DBBEFA 45365C E8C8FF FFFFFF B8E3C4 FFB8D4 392D5B B197D0 62439A 503481".Split(' '),
            "08090C 111319 171A23 1D212D 1E222D 2B3040 474E61 F2F4F8 858C9E 5E6AD2 A5B0FF 1B1F36 7C88EE FFFFFF 34D399 FB7185 131624 313966 5E6AD2 6E7BE6".Split(' '),
            "07080A 101114 17181C 1E2026 202227 2E3138 4B4F59 F4F5F7 858A94 EDEDEF F4F5F7 1D1F24 A1A7B5 090A0C 34D399 FB7185 141519 363942 EDEDEF FFFFFF".Split(' '),
            "060708 101214 171A1E 1E2228 1E2326 2C3338 495359 F2F5F3 849188 76B900 9EE822 18260E 8AD600 071000 34D399 FB7185 121A10 2E4514 76B900 86D100".Split(' '),
            "121314 181818 1F2024 282D36 2F3540 657188 8290A9 FFFFFF CCCCCC 0070D1 53B1FF 112F4C 9DCFFF FFFFFF 84DCBA FFB0BA 10243C 254B78 0070D1 0064B7".Split(' '),
            "181818 222222 303030 393939 303030 797979 929292 FFFFFF B6B6B6 DA291C FFA8A1 432320 FF978F FFFFFF 95D8B1 FFB3C0 24191D 65312E DA291C B01E0A".Split(' '),
            "F5F5F5 FFFFFF FFFFFF EBEBEB E0E0E0 7A7A7A 767676 000000 616161 000000 036D9E E7F0F4 057DBC FFFFFF 2C634B 9C3241 E0E0E0 507B91 000000 252525".Split(' '),
            "F9F8F8 FFFFFF EBF2F9 E0E9F7 E1E6EE 828FA8 7788A2 1E232C 575757 386BD8 2554A4 E0EAFB 4176E6 FFFFFF 27654D 9E314A BECFEA 9EB9E7 4176E6 2F5EC1".Split(' '),
            "F6F9FC FFFFFF FFFFFF F0EFFF E3E8EE 8298B2 71839D 0D253D 54647C 533AFD 4434D4 EFEBFF 533AFD FFFFFF 226453 9F3051 E2DBFE AE9DF7 533AFD 4434D4".Split(' '),
            "000000 0A0A0A 131313 252525 3A3A3F 707075 8B8B91 FFFFFF CACAD2 F0F0FA FFFFFF 252527 F0F0FA 000000 A5E2B3 FFA9AC 000000 55555A F0F0FA 252525".Split(' '),
            "0B0E11 1E2329 2B3139 343B44 2B3139 707A8A 828D9D EAECEF A9B1BD FCD535 FCD535 363120 FCD535 181A20 57E0AD FF9AA7 181A20 665930 FCD535 F0B90B".Split(' '),
            "F5F5F7 FFFFFF FAFAFC EDEDF2 E0E0E0 8A8A92 7D7D87 1D1D1F 55555B 0066CC 005BB6 E6F0FD 0071E3 FFFFFF 26724A 9F344A F5F5F7 C1D4E9 1D1D1F 005BB6".Split(' '),
            "141415 2E3035 2E3035 3A3F47 2D2F33 737D8F 8590A3 F0F2F5 ADB5C4 00B24B 86BEFF 233653 68AFFF 071A10 67E4A1 FF9CA8 20242A 1D58A2 00B24B 22C469".Split(' ')
        };
        private const int DefaultTheme = 9;
        private static readonly string[] ThemeNames={
            UiText.T("海盐"),UiText.T("深海"),UiText.T("暮色"),UiText.T("雾白"),UiText.T("石墨"),UiText.T("琥珀"),
            UiText.T("蓝图"),UiText.T("苔林"),UiText.T("星紫"),"Linear","Raycast","NVIDIA",
            "PlayStation","Ferrari","WIRED","DeepSeek","Stripe","SpaceX","Binance","Apple","1win"
        };
        private static readonly string[] ThemeKinds={
            UiText.T("浅色"),UiText.T("深色"),UiText.T("暖调深色"),UiText.T("中性浅色"),UiText.T("中性深色"),UiText.T("暖调浅色"),
            UiText.T("冷调浅色"),UiText.T("森林深色"),UiText.T("冷调深色"),EditorField.L("靛紫深色","Indigo dark"),EditorField.L("黑白单色","Monochrome"),EditorField.L("性能绿","Green dark"),
            EditorField.L("深黑 · 亮蓝","Black and blue"),EditorField.L("炭灰 · 竞速红","Charcoal and red"),EditorField.L("黑白 · 蓝墨","Paper and blue ink"),
            EditorField.L("浅蓝玻璃","Frosted blue"),EditorField.L("靛紫渐变","Indigo gradient"),EditorField.L("纯黑 · 白描边","Black and white"),
            EditorField.L("深灰 · 明黄","Charcoal and yellow"),EditorField.L("珍珠白 · 蓝","Pearl and blue"),EditorField.L("深灰 · 蓝绿","Charcoal, blue and green")
        };
        private static readonly string[] ThemeIds={"salt","deep","dusk","mist","graphite","amber","blueprint","grove","violet","obsidian","raycast","nvidia","playstation","ferrari","wired","deepseek","stripe","spacex","binance","apple","1win"};
        private static readonly bool[] LightTheme={true,false,false,true,false,true,true,false,false,false,false,false,false,false,true,true,true,false,false,true,false};

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        internal void ApplyWindowChrome(Window window)
        {
            if (window == null) return;
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;
                int dark = LightTheme[draftTheme] ? 0 : 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref dark, 4) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref dark, 4);
            }
            catch { }
        }

        private const int DefaultStrength=35;
        private bool draftCover, savedCover;
        private int EffectiveStrength { get { return draftArt==null?0:(draftCover?100:draftStrength); } }
        private CheckBox coverBox;
        private Slider strengthSlider;
        private TextBlock strengthValue,strengthHint;
        private int paintedTheme=-1;
        private int paintedLevel=-1;
        private readonly SolidColorBrush wallUnderlay=new SolidColorBrush();
        private static readonly Color[][][] readingRamps=new Color[ThemeIds.Length][][];
        private static readonly Color[][] baseSwatches=new Color[ThemeIds.Length][];
        private int savedManualTheme,draftManualTheme; private bool savedMatched,draftMatched;
        private ImageSource brushSource;
        private Brush cachedPhotoBrush;
        internal static int ReadStrength(Dictionary<string,string> fields,string version,string theme){
            string raw; int n;
            if(version=="2"){
                if(fields.TryGetValue("opacity",out raw)&&Int32.TryParse(raw,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out n)&&n>=0&&n<=100)return n;
                throw new InvalidDataException(UiText.T("背景浓度必须是 0 至 100 的整数。"));
            }
            if(version!="1"||!fields.TryGetValue("strength",out raw)||!Int32.TryParse(raw,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out n)||n<0||n>2)throw new InvalidDataException(UiText.T("无法识别旧版背景浓度。"));
            int i=Array.IndexOf(ThemeIds,theme);
            // Prior levels denoted actual image opacity, not thirds of the slider. Ignore the discarded theme override.
            return (i>=0&&LightTheme[i]?new[]{4,7,10}:new[]{7,13,19})[n];
        }
        private Panel navPlate, footerPlate, appearanceFooter;
        private Border appearanceFooterCard;
        private Border sidePlate,sidePhotoBackdrop;
        private TextBlock pictureLabel;
        private readonly Dictionary<string,LiveSwatch> swatches=new Dictionary<string,LiveSwatch>();
        private string appearanceDir, appearanceWarning="";
        private int draftTheme,savedTheme,draftStrength=DefaultStrength,savedStrength=DefaultStrength;
        private string draftImage="",savedImage="",draftGallery="",savedGallery="";
        private UniformGrid galleryStrip;
        private Button showGallery;
        internal static bool IsKnownTheme(string id){return Array.IndexOf(ThemeIds,id)>=0;}
        private ImageSource draftArt,savedArt;
        private Border wallLayer;
        private TextBlock artTitle,artFile,artStatus;
        private TextBlock[] chosenMarks;
        private Button commitLook,cancelLook,removeArt,resetLook;
        private Button[] paletteButtons;
        private bool paintingLook;
        private string PrefsFile {get{return System.IO.Path.Combine(appearanceDir,"appearance.ini");}}
        private string AssetFolder {get{return System.IO.Path.Combine(appearanceDir,"images");}}
        private bool LookDirty {get{return draftManualTheme!=savedManualTheme || draftMatched!=savedMatched || savedCover!=draftCover || savedTheme!=draftTheme || savedStrength!=draftStrength || savedGallery!=draftGallery || !String.Equals(savedImage,draftImage,StringComparison.OrdinalIgnoreCase);}}
        private static Color Html(string value){return (Color)ColorConverter.ConvertFromString("#"+value);}
        private void InitAppearance(string root)
        {
            appearanceDir=System.IO.Path.Combine(root,".larp-launcher-appearance");
            savedTheme = savedManualTheme = DefaultTheme;
            for(int i=0;i<PaletteKeys.Length;i++){
                var sw=new LiveSwatch{Color=Html(Palettes[DefaultTheme][i])};
                var brush=new SolidColorBrush();
                BindingOperations.SetBinding(brush,SolidColorBrush.ColorProperty,new Binding("Color"){Source=sw,Mode=BindingMode.OneWay});
                swatches.Add(PaletteKeys[i],sw); Resources[PaletteKeys[i]]=brush;
            }
            try{
                if(File.Exists(PrefsFile)){
                    if(new FileInfo(PrefsFile).Length>4096) throw new InvalidDataException();
                    var pairs=new Dictionary<string,string>();
                    foreach(var line in File.ReadAllLines(PrefsFile,Encoding.UTF8)){
                        int split=line.IndexOf('='); if(split>0)pairs[line.Substring(0,split)]=line.Substring(split+1);
                    }
                    string v;
                    string schema; if(!pairs.TryGetValue("version",out schema)||(schema!="1"&&schema!="2")) throw new InvalidDataException();
                    if(pairs.TryGetValue("theme",out v)){int found=Array.IndexOf(ThemeIds,v); savedTheme=found>=0?found:DefaultTheme;}
                    savedManualTheme=savedTheme; if(pairs.TryGetValue("baseTheme",out v) && IsKnownTheme(v))savedManualTheme=Array.IndexOf(ThemeIds,v);
                    savedMatched=pairs.TryGetValue("paletteMode",out v)&&v=="matched";
                    savedCover=pairs.TryGetValue("fullCover",out v)&&v=="1";
                    savedStrength=ReadStrength(pairs,schema,ThemeIds[savedTheme]);
                    if(pairs.TryGetValue("image",out v)&&v.Length>0){
                        if(v.Length>110 || v.IndexOfAny(System.IO.Path.GetInvalidFileNameChars())>=0 || v!=System.IO.Path.GetFileName(v) || v.StartsWith("."))throw new InvalidDataException();
                        var cached=System.IO.Path.Combine(AssetFolder,v);
                        try{savedArt=LauncherBackground.LoadLocal(cached);savedImage=cached;}
                        catch{appearanceWarning=UiText.T("上次的背景图片不可用，已显示主题底色。你可以重新选图。");}
                    } else if(pairs.TryGetValue("gallery",out v) && !String.IsNullOrEmpty(v)){
                        if(GalleryAssets.Known(v)) { savedArt=GalleryAssets.Get(v,false);savedGallery=v; }
                        else appearanceWarning=UiText.T("未找到已保存的图库背景，当前显示纯色。");
                    }
                }
            }catch{savedManualTheme=DefaultTheme;savedMatched=false;savedCover=false;savedTheme=DefaultTheme;savedStrength=DefaultStrength;savedImage="";savedGallery="";savedArt=null;appearanceWarning=UiText.T("外观偏好无法读取，已使用默认主题。");}
            if(savedArt==null){savedTheme=savedManualTheme;savedMatched=false;}
            draftManualTheme=savedManualTheme;draftMatched=savedMatched;draftCover=savedCover;draftTheme=savedTheme;draftStrength=savedStrength;draftImage=savedImage;draftGallery=savedGallery;draftArt=savedArt;
            SetPalette();
            SourceInitialized += delegate { ApplyWindowChrome(this); };
        }
        private static byte MixByte(byte from,byte to,double amount){return (byte)Math.Round(from+(to-from)*amount);}
        private static Color BlendColor(Color from,Color to,double t){
            return Color.FromArgb(MixByte(from.A,to.A,t),MixByte(from.R,to.R,t),MixByte(from.G,to.G,t),MixByte(from.B,to.B,t));
        }
        private static double ComponentLuma(byte c){double t=c/255.0;return t<=.04045?t/12.92:Math.Pow((t+.055)/1.055,2.4);}
        private static double Luminance(Color c){return .2126*ComponentLuma(c.R)+.7152*ComponentLuma(c.G)+.0722*ComponentLuma(c.B);}
        private static double Ratio(Color a,Color b){
            double x=Luminance(a),y=Luminance(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);
        }
        private static Color LegibleInk(Color original,Color worst,bool light,double minimum){
            if(Ratio(original,worst)>=minimum)return original;
            Color limit=light?Colors.Black:Colors.White;
            double lo=0,hi=1;
            for(int i=0;i<9;i++){double mid=(lo+hi)*.5;if(Ratio(BlendColor(original,limit,mid),worst)>=minimum)hi=mid;else lo=mid;}
            return BlendColor(original,limit,hi);
        }
        private static Color[] ReadingColors(int theme,int level){
            var cache=readingRamps[theme]??(readingRamps[theme]=new Color[101][]);
            if(cache[level]!=null)return cache[level];
            var normal=baseSwatches[theme]??(baseSwatches[theme]=Array.ConvertAll(Palettes[theme],Html));
            var colors=(Color[])normal.Clone();
            if(level>0){
                double f=level/100.0;bool light=LightTheme[theme];
                // At 100%, ~39% of the underlying image is visible through the broad reading surfaces,
                // not ~12%. Use one continuous curve from the selected solid theme to neutral glass.
                byte face=(byte)(light?252:8),inset=(byte)(light?251:30),edge=(byte)(light?182:102);
                int surface=Array.IndexOf(PaletteKeys,"Surface"),canvas=Array.IndexOf(PaletteKeys,"Canvas"),rule=Array.IndexOf(PaletteKeys,"Rule");
                colors[surface]=BlendColor(normal[surface],Color.FromArgb(155,face,face,face),f);
                colors[canvas]=BlendColor(normal[canvas],Color.FromArgb(180,inset,inset,inset),f);
                colors[rule]=BlendColor(normal[rule],Color.FromArgb(195,edge,edge,edge),f);
                // The actual photo can be arbitrarily bright, dark or patterned; use the worst legal
                // pixel behind this plate, rather than guessing contrast from a thumbnail or current crop.
                Color raw=light?Colors.Black:Colors.White;
                var plate=colors[surface];
                Color worst=BlendColor(raw,Color.FromRgb(plate.R,plate.G,plate.B),plate.A/255.0);
                foreach(string key in new[]{"Text","Muted","AccentInk","Success","Error","Focus","ControlBorder"}){
                    int n=Array.IndexOf(PaletteKeys,key);
                    colors[n]=LegibleInk(normal[n],worst,light,key=="Focus"||key=="ControlBorder"?3.1:4.65);
                }
            }
            return cache[level]=colors;
        }
        private void SetPalette(){
            int level=EffectiveStrength;
            if(paintedTheme==draftTheme&&paintedLevel==level)return;
            if(paintedTheme!=draftTheme)
            {
                var design = GetThemeStyle(ThemeIds[draftTheme]);
                Resources["ButtonCorner"] = new CornerRadius(design.ButtonCorner);
                Resources["PrimaryCorner"] = new CornerRadius(design.PrimaryCorner);
                Resources["PrimaryInnerCorner"] = new CornerRadius(Math.Max(0, design.PrimaryCorner - 1));
                Resources["PrimaryFill"] = design.OutlinePrimary ? Brushes.Transparent : Brush("Accent");
                Resources["PrimaryText"] = Brush(design.OutlinePrimary ? "Text" : "OnAccent");
                Resources["PrimaryHoverBorder"] = Brush(design.OutlinePrimary ? "Accent" : "PrimaryHover");
            }
            paintedTheme=draftTheme;paintedLevel=level;
            var colors=ReadingColors(draftTheme,level);
            for(int i=0;i<PaletteKeys.Length;i++)swatches[PaletteKeys[i]].Color=colors[i];
            // Transparent PNG pixels see a continuously varying opaque foundation; no final-tick gray flash.
            wallUnderlay.Color=BlendColor(baseSwatches[draftTheme][0],Colors.DimGray,level/100.0);
            ApplyWindowChrome(this);
        }
        private void RefreshPhotoChrome(){
            bool full=EffectiveStrength>0;
            if(wallLayer!=null){var root=wallLayer.Parent as Grid;if(root!=null)root.Background=full?wallUnderlay:Brush("Canvas");Grid.SetColumn(wallLayer,full?0:1); Grid.SetColumnSpan(wallLayer,full?2:1);}
            // Photo decoration never participates in measurement. Keep pointer targets, viewport and
            // scroll geometry stable when the first visible pixel appears or the window crosses a DPI/size threshold.
            if(sidePlate!=null){
                sidePlate.Background=full?Brushes.Transparent:Brush("Surface");
                sidePlate.BorderBrush=full?Brushes.Transparent:Brush("Rule");
            }
            if(sidePhotoBackdrop!=null)sidePhotoBackdrop.Visibility=full?Visibility.Visible:Visibility.Collapsed;
            if(navPlate!=null)navPlate.Background=null;
            if(topBarPlate!=null)topBarPlate.Background=full?Brush("Surface"):null;
            if(footerOuterPlate!=null)footerOuterPlate.Background=full?Brush("Surface"):null;
            if(footerPlate!=null)footerPlate.Background=null;
            if(pictureLabel!=null){
                pictureLabel.HorizontalAlignment=HorizontalAlignment.Left;
                pictureLabel.Background=full?Brush("Surface"):null;
                // Background paint only; the heading occupies the same bounds in both modes.
            }
        }
        private void PaintWallpaper(){
            SetPalette();
            RefreshPhotoChrome();
            if(!Object.ReferenceEquals(brushSource,draftArt)){brushSource=draftArt;cachedPhotoBrush=draftArt==null?null:LauncherBackground.CreateBrush(draftArt);}
            if(wallLayer!=null){wallLayer.Background=cachedPhotoBrush;wallLayer.Opacity=EffectiveStrength/100.0;}
        }
        private void PreviewTheme(int theme){
            if(theme<0||theme>=Palettes.Length)return; draftTheme=draftManualTheme=theme;draftMatched=false; SetPalette(); PaintWallpaper(); RefreshLook();
        }
        private void MatchWallpaper(ImageSource image,string gallery){
            string id=gallery=="abyss-glow"?"deep":gallery=="dusk-shore"?"dusk":gallery=="quiet-blueprint"?"blueprint":WallpaperPalette.Match(image);
            int which=Array.IndexOf(ThemeIds,id);draftMatched=which>=0;draftTheme=draftMatched?which:draftManualTheme;
        }
        private void PreviewImage(string path){
            var image=LauncherBackground.LoadLocal(path);
            MatchWallpaper(image,"");draftImage=System.IO.Path.GetFullPath(path);draftGallery="";draftArt=image;appearanceWarning="";PaintWallpaper();RefreshLook();
        }
        private void PickAppearanceImage(){
            var picker=new OpenFileDialog {Title=UiText.T("选择背景图片"),Filter=UiText.T("PNG / JPEG 图片|*.png;*.jpg;*.jpeg"), CheckFileExists=true,Multiselect=false};
            if(picker.ShowDialog(this)==true) {
                try { PreviewImage(picker.FileName); }
                catch(Exception e) { appearanceWarning=e.Message;RefreshLook(); }
            }
        }
        private void PickPreviousAppearance()
        {
            var picker=new OpenFileDialog {Title=UiText.T("选择上版外观偏好（appearance.ini）"),Filter=UiText.T("启动器外观偏好 (appearance.ini)|appearance.ini"),CheckFileExists=true,Multiselect=false};
            if(picker.ShowDialog(this)==true) TryPreviousAppearance(picker.FileName);
        }
        private void TryPreviousAppearance(string file)
        {
            try {
                var prev=PreviousAppearance.ReadLocal(file);
                int which=Array.IndexOf(ThemeIds,prev.ThemeId);
                if(which<0)throw new InvalidDataException(UiText.T("这个主题不在当前版本中，尚未更改预览。"));
                draftTheme=which;draftManualTheme=Array.IndexOf(ThemeIds,prev.BaseTheme);draftMatched=prev.Matched;draftStrength=prev.Strength;draftCover=prev.FullCover;
                if(String.IsNullOrEmpty(prev.Warning)){draftArt=prev.Image;draftImage=prev.ImagePath??"";draftGallery=prev.GalleryId??"";}
                appearanceWarning=String.IsNullOrEmpty(prev.Warning)?"":prev.Warning+UiText.T(" 当前背景未更改。");
                SetPalette();PaintWallpaper();RefreshLook();
            }catch(Exception e){appearanceWarning=UiText.T("无法导入：")+e.Message;RefreshLook();}
        }
        private void RemoveAppearanceImage(){draftTheme=draftManualTheme;draftMatched=false;draftImage="";draftGallery="";draftArt=null;appearanceWarning="";PaintWallpaper();RefreshLook();}
        private void ResetAppearance(){draftMatched=false;draftCover=false;draftTheme=draftManualTheme=DefaultTheme;draftStrength=DefaultStrength;draftArt=null;draftImage="";draftGallery="";appearanceWarning="";SetPalette();PaintWallpaper();RefreshLook();}
        private void RevertAppearance(){draftManualTheme=savedManualTheme;draftMatched=savedMatched;draftCover=savedCover;draftTheme=savedTheme;draftStrength=savedStrength;draftImage=savedImage;draftGallery=savedGallery;draftArt=savedArt;appearanceWarning="";SetPalette();PaintWallpaper();RefreshLook();}
        private void CommitAppearance(){
            if(!LookDirty)return;
            try{
                string target="";
                if(draftArt!=null && draftGallery.Length==0){
                    if(String.Equals(savedImage,draftImage,StringComparison.OrdinalIgnoreCase) && File.Exists(draftImage))target=draftImage;
                    else target=PreviousAppearance.ImportForSave(draftImage,AssetFolder);
                }
                Directory.CreateDirectory(appearanceDir);
                var temp=System.IO.Path.Combine(appearanceDir,Guid.NewGuid().ToString("N")+".tmp");
                try{
                    var data="version=2\r\ntheme="+ThemeIds[draftTheme]+"\r\nbaseTheme="+ThemeIds[draftManualTheme]+"\r\npaletteMode="+(draftMatched?"matched":"manual")+"\r\nopacity="+draftStrength.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\r\nfullCover="+(draftCover?"1":"0")+"\r\nimage="+(target.Length==0?"":System.IO.Path.GetFileName(target))+"\r\n"+(draftGallery.Length==0?"":"gallery="+draftGallery+"\r\n");
                    File.WriteAllText(temp,data,new UTF8Encoding(false));
                    if(File.Exists(PrefsFile))File.Replace(temp,PrefsFile,null,true);else File.Move(temp,PrefsFile);
                }finally{if(File.Exists(temp))File.Delete(temp);}
                savedManualTheme=draftManualTheme;savedMatched=draftMatched;savedCover=draftCover;savedTheme=draftTheme;savedStrength=draftStrength;savedImage=draftImage=target;savedGallery=draftGallery;savedArt=draftArt;
                appearanceWarning="";RefreshLook();Say(UiText.T("外观已保存，下次打开将继续使用。"),false);
            }catch(Exception e){appearanceWarning=UiText.T("外观未保存：")+e.Message;RefreshLook();}
        }
        private void RefreshLook(){
            if(artTitle==null||tab!=AppearanceTab)return;
            paintingLook=true;
            try{
                artTitle.Text=UiText.T("当前配色：")+ThemeNames[draftTheme]+(draftArt==null?"":draftMatched?UiText.T("（跟随图片）"):UiText.T("（手动）"));
                for(int i=0;i<paletteButtons.Length;i++){
                    var b=paletteButtons[i];if(b==null)continue;
                    b.Style=(Style)FindResource(i==draftTheme?"ActiveNav":"Nav");
                    AutomationProperties.SetItemStatus(b,i==draftTheme?UiText.T("已选"):"");
                    chosenMarks[i].Visibility=i==draftTheme?Visibility.Visible:Visibility.Collapsed;
                    b.BorderBrush=Brush(i==draftTheme?"Accent":"ControlBorder");
                    b.BorderThickness=new Thickness(1);
                }
                bool has=draftArt!=null;
                artFile.Text=!has?UiText.T("纯色，无背景图"):draftGallery.Length!=0?GalleryAssets.Name(draftGallery)+UiText.T(" · 原创图库"):String.Equals(draftImage,savedImage,StringComparison.OrdinalIgnoreCase)?UiText.T("已保存的自定义背景"):System.IO.Path.GetFileName(draftImage);
                artFile.ToolTip=!has?null:artFile.Text;
                coverBox.IsChecked=draftCover;coverBox.IsEnabled=has;coverBox.Opacity=has?1:.6;
                strengthSlider.Value=draftStrength;strengthSlider.IsEnabled=has&&!draftCover;strengthSlider.Opacity=strengthSlider.IsEnabled?1:.58;
                removeArt.IsEnabled=has;RefreshStrengthLabels();
            }finally{paintingLook=false;}
        }
        private void RefreshStrengthLabels(){
            bool has=draftArt!=null,dirty=LookDirty;
            strengthValue.Text=draftStrength.ToString(System.Globalization.CultureInfo.InvariantCulture)+"%";
            strengthHint.Text=!has?UiText.T("先选一张图片，再调整浓度。"):draftCover?UiText.T("完全覆盖：当前按 100% 显示，关闭后恢复 ")+draftStrength+"%。":draftStrength==0?UiText.T("背景图已保留，当前不显示。"):UiText.T("0% 隐藏图片，100% 与完全覆盖效果相同。");
            commitLook.IsEnabled=cancelLook.IsEnabled=dirty;
            resetLook.IsEnabled=draftTheme!=DefaultTheme||has||draftStrength!=DefaultStrength||draftCover;
            artStatus.Text=appearanceWarning.Length>0?appearanceWarning:dirty?UiText.T("正在预览，尚未保存。"):UiText.T("已应用当前外观");
            artStatus.Foreground=Brush(appearanceWarning.Length>0?"Error":dirty?"AccentInk":"Muted");
        }
        private void ChangeStrength(){
            if(paintingLook||draftCover||draftArt==null||strengthValue==null)return;
            int value=(int)Math.Round(strengthSlider.Value); if(value==draftStrength)return;
            int prevEffective=EffectiveStrength;draftStrength=value;
            if((prevEffective>0)!=(EffectiveStrength>0))PaintWallpaper();
            else{SetPalette();if(wallLayer!=null)wallLayer.Opacity=EffectiveStrength/100.0;}
            RefreshStrengthLabels();
        }
        private void ChooseGallery(string id){
            var image=GalleryAssets.Get(id,false);
            MatchWallpaper(image,id);draftGallery=id;draftImage="";draftArt=image;appearanceWarning="";
            CloseGallery();PaintWallpaper();RefreshLook();
        }
        private void CloseGallery(){
            if(galleryStrip!=null)galleryStrip.Visibility=Visibility.Collapsed;
            if(showGallery!=null){showGallery.Content=UiText.T("浏览原创图库（3）");AutomationProperties.SetItemStatus(showGallery,UiText.T("已收起"));}
        }
        private void ToggleGallery(){
            if(galleryStrip==null)return;
            if(galleryStrip.Visibility==Visibility.Visible){CloseGallery();return;}
            if(galleryStrip.Children.Count==0){
                foreach(string id in GalleryAssets.Ids){
                    string selected=id;int i=Array.IndexOf(GalleryAssets.Ids,id);
                    var btn=Button("",delegate{ChooseGallery(selected);});btn.Padding=new Thickness(4);btn.Margin=new Thickness(0,0,6,0);
                    btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    var body=new StackPanel();
                    var thumb=new System.Windows.Controls.Image{Source=GalleryAssets.Get(id,true),Stretch=Stretch.UniformToFill,Height=34,MaxWidth=168,ClipToBounds=true};
                    RenderOptions.SetBitmapScalingMode(thumb,BitmapScalingMode.HighQuality);
                    body.Children.Add(new Border{Child=thumb,Height=34,ClipToBounds=true,Background=Brush("Canvas")});
                    var label=Text(GalleryAssets.Names[i],12,"Text",true);label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=new Thickness(0,3,0,0);body.Children.Add(label);
                    btn.Content=body;btn.ToolTip=GalleryAssets.Descriptions[i]+UiText.T("；点击只预览，不会自动保存。");
                    AutomationProperties.SetName(btn,UiText.T("预览背景：")+GalleryAssets.Names[i]);galleryStrip.Children.Add(btn);
                }
            }
            galleryStrip.Visibility=Visibility.Visible;showGallery.Content=UiText.T("收起图库");AutomationProperties.SetItemStatus(showGallery,UiText.T("已展开"));galleryStrip.BringIntoView();
        }
        private UIElement AppearancePane(){
            var page=new Grid();
            page.RowDefinitions.Add(Row(true));page.RowDefinitions.Add(Row(false));
            var body=new StackPanel{Margin=new Thickness(0,0,7,0)};
            var languagePanel = new DockPanel { LastChildFill = true };
            var languageButton = Button(UiText.English ? "简体中文" : "English", SwitchUiLanguage);
            languageButton.Margin = new Thickness(10, 0, 0, 0);
            languageButton.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(languageButton, Dock.Right);
            AutomationProperties.SetAutomationId(languageButton, "LauncherUiLanguage");
            AutomationProperties.SetName(languageButton, UiText.English ? "Launcher language: Simplified Chinese" : "界面语言：English");
            languagePanel.Children.Add(languageButton);
            var languageCopy = new StackPanel();
            languageCopy.Children.Add(Text(UiText.English ? "Launcher language · English" : "界面语言 · 简体中文", 15, "Text", true));
            var languageHint = Text(UiText.English ? "Changing this reopens the launcher without changing the game language."
                : "切换会重新打开启动器，不会更改游戏内语言。", 12, "Muted");
            languageHint.Margin = new Thickness(0, 3, 0, 0);
            languageHint.TextWrapping = TextWrapping.Wrap;
            languageCopy.Children.Add(languageHint);
            languagePanel.Children.Add(languageCopy);
            body.Children.Add(Card(languagePanel, new Thickness(14, 8, 9, 8), new Thickness(0, 0, 0, 6)));
            var topics=new StackPanel();
            var titleRow=new DockPanel{LastChildFill=true};
            artTitle=Text("",12,"Muted",true);artTitle.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(artTitle,Dock.Right);titleRow.Children.Add(artTitle);
            titleRow.Children.Add(Text(UiText.T("主题配色"),17,"Text",true));topics.Children.Add(titleRow);
            var palettes=new UniformGrid{Columns=3,Margin=new Thickness(0,9,0,0)};
            palettes.SizeChanged+=delegate(object sender,SizeChangedEventArgs e){int next=e.NewSize.Width<470?2:3;if(palettes.Columns!=next)palettes.Columns=next;};
            paletteButtons=new Button[ThemeNames.Length];chosenMarks=new TextBlock[ThemeNames.Length];
            int[] order={15,16,17,18,19,20,12,13,14,9,10,11,0,3,5,6,1,4,2,7,8};
            foreach(int i in order){
                int index=i;var b=Button("",delegate{PreviewTheme(index);},"Nav");
                b.Margin=new Thickness(0,0,6,6);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(8,6,8,5);
                var card=new StackPanel();
                var swatches=new Grid{Height=9,Margin=new Thickness(0,0,0,4)};
                int[] shadeKeys={0,5,9,10};int[] widths={4,2,3,3};
                for(int k=0;k<shadeKeys.Length;k++){
                    swatches.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(widths[k],GridUnitType.Star)});
                    var sw=new Border{Background=new SolidColorBrush(Html(Palettes[i][shadeKeys[k]]))};
                    Grid.SetColumn(sw,k);swatches.Children.Add(sw);
                }
                card.Children.Add(swatches);
                var names=new DockPanel{LastChildFill=true};
                chosenMarks[i]=Text("✓",12,"AccentInk",true);chosenMarks[i].Margin=new Thickness(3,0,1,0);DockPanel.SetDock(chosenMarks[i],Dock.Right);names.Children.Add(chosenMarks[i]);
                var caption=new WrapPanel();caption.Children.Add(Text(ThemeNames[i],14,"Text",true));
                var kind=Text(ThemeKinds[i],11,"Muted");kind.Margin=new Thickness(6,2,0,0);caption.Children.Add(kind);names.Children.Add(caption);card.Children.Add(names);
                b.Content=card;AutomationProperties.SetName(b,UiText.T("主题：")+ThemeNames[i]+"，"+ThemeKinds[i]);
                AutomationProperties.SetAutomationId(b,"LauncherTheme-"+ThemeIds[i]);
                b.ToolTip=EditorField.L("预览","Preview ")+ThemeNames[i];paletteButtons[i]=b;palettes.Children.Add(b);
            }
            topics.Children.Add(palettes);
            var themeCard=Card(topics,new Thickness(14,10,9,5),new Thickness(0,0,0,4));

            var art=new StackPanel();
            art.Children.Add(Text(UiText.T("背景图片"),16,"Text",true));
            var localHint=Text(EditorField.L("选图后自动配色，可随时切换主题。支持 PNG 和 JPEG（≤16 MiB）。",
                "Choosing an image matches its colors. Switch themes at any time. PNG and JPEG up to 16 MiB."),12,"Muted");
            localHint.TextWrapping=TextWrapping.Wrap; localHint.Margin=new Thickness(0,4,0,8);art.Children.Add(localHint);
            var tools=new WrapPanel();
            showGallery=Button(UiText.T("浏览原创图库（3）"),ToggleGallery);showGallery.Margin=new Thickness(0,0,7,4);AutomationProperties.SetItemStatus(showGallery,UiText.T("已收起"));tools.Children.Add(showGallery);
            var pick=Button(UiText.T("选择本机图片…"),PickAppearanceImage);pick.Margin=new Thickness(0,0,7,4);tools.Children.Add(pick);
            removeArt=Button(UiText.T("移除图片"),RemoveAppearanceImage);removeArt.Margin=new Thickness(0,0,12,4);tools.Children.Add(removeArt);
            art.Children.Add(tools);
            // A selected filename is variable-length metadata, not a fourth button. Reserve exactly
            // one constrained line so a long or multilingual name never pushes the slider out from under the pointer.
            artFile=Text("",12,"Muted");artFile.TextWrapping=TextWrapping.NoWrap;
            artFile.TextTrimming=TextTrimming.CharacterEllipsis;artFile.MinHeight=18;
            artFile.Margin=new Thickness(0,0,0,2);art.Children.Add(artFile);
            galleryStrip=new UniformGrid{Rows=1,Columns=3,Margin=new Thickness(0,3,0,5),Visibility=Visibility.Collapsed};
            art.Children.Add(galleryStrip);
            coverBox=new CheckBox{Content=UiText.T("完全覆盖"),Margin=new Thickness(0,5,0,4)};
            coverBox.ToolTip=UiText.T("立即以 100% 原图浓度等比铺满，与滑块调到 100% 相同。取消后恢复上次浓度。");
            AutomationProperties.SetHelpText(coverBox,(string)coverBox.ToolTip);
            RoutedEventHandler coverChanged=delegate{if(!paintingLook&&draftArt!=null){draftCover=coverBox.IsChecked==true;PaintWallpaper();RefreshLook();}};
            coverBox.Checked+=coverChanged;coverBox.Unchecked+=coverChanged;
            var intensity=new Grid{MaxWidth=500,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,6,0,0)};
            intensity.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            intensity.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            intensity.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            var strengthLabel=Text(UiText.T("背景浓度"),13,"Text",true);strengthLabel.VerticalAlignment=VerticalAlignment.Center;Add(intensity,strengthLabel,0);
            strengthSlider=new Slider{Minimum=0,Maximum=100,Value=draftStrength,SmallChange=1,LargeChange=10,TickFrequency=1,
                IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,MinWidth=80,Height=28,Margin=new Thickness(10,0,10,0),VerticalAlignment=VerticalAlignment.Center};
            strengthSlider.Style=(Style)FindResource("ImageIntensity");
            strengthSlider.ToolTip=UiText.T("左右方向键微调 1%，Page Up / Down 调整 10%，Home / End 跳到两端。");
            AutomationProperties.SetName(strengthSlider,UiText.T("背景浓度（百分比）"));
            AutomationProperties.SetHelpText(strengthSlider,(string)strengthSlider.ToolTip);
            strengthSlider.ValueChanged+=delegate{ChangeStrength();};
            Add(intensity,strengthSlider,0,1);
            strengthValue=Text("",14,"AccentInk",true);strengthValue.MinWidth=40;strengthValue.TextAlignment=TextAlignment.Right;strengthValue.VerticalAlignment=VerticalAlignment.Center;Add(intensity,strengthValue,0,2);
            // Dock left to avoid centering a capped grid on a wide card, but retain responsive width.
            var intensityRow=new Grid();intensityRow.ColumnDefinitions.Add(new ColumnDefinition{MaxWidth=500});intensityRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0,GridUnitType.Auto)});
            intensity.HorizontalAlignment=HorizontalAlignment.Stretch;intensityRow.HorizontalAlignment=HorizontalAlignment.Stretch;Add(intensityRow,intensity,0);art.Children.Add(intensityRow);
            art.Children.Add(coverBox);
            strengthHint=Text("",12,"Muted");strengthHint.TextWrapping=TextWrapping.Wrap;art.Children.Add(strengthHint);
            body.Children.Add(themeCard);
            body.Children.Add(Card(art,new Thickness(14,10,14,12),new Thickness(0,0,0,8)));
            var transfer=Button(UiText.T("导入上版外观…"),PickPreviousAppearance);
            transfer.HorizontalAlignment=HorizontalAlignment.Left;transfer.Margin=new Thickness(0,5,0,3);
            transfer.ToolTip=UiText.T("手动选择旧版外观配置，只读预览；按保存后才写入当前目录");
            body.Children.Add(transfer);
            Add(page,Scroll(body),0);

            // Keep the action panel pinned outside the settings scroll. Its local reading surface,
            // like the cards above, owns the insets: neither wallpaper nor viewport size changes them.
            var foot=new StackPanel();appearanceFooter=foot;
            var bar=new Grid();
            bar.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            bar.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            bar.RowDefinitions.Add(Row(false));bar.RowDefinitions.Add(Row(false));
            var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
            cancelLook=Button(UiText.T("取消预览"),RevertAppearance);cancelLook.Margin=new Thickness(0,0,7,0);
            commitLook=Button(UiText.T("保存外观"),CommitAppearance,"Primary");commitLook.ToolTip=UiText.T("保存本页的外观，不写入游戏设置 (Ctrl+S)");
            buttons.Children.Add(cancelLook);buttons.Children.Add(commitLook);
            resetLook=Button(UiText.T("恢复默认"),ResetAppearance);resetLook.ToolTip=UiText.T("预览初始主题并移除背景，保存后才会生效");
            resetLook.HorizontalAlignment=HorizontalAlignment.Left;Add(bar,resetLook,0);Add(bar,buttons,0,1);
            bool stacked=false;
            bar.SizeChanged+=delegate(object sender,SizeChangedEventArgs args){
                double needed=resetLook.DesiredSize.Width+cancelLook.DesiredSize.Width+commitLook.DesiredSize.Width+12;
                bool next=args.NewSize.Width<Math.Max(260,needed);if(next==stacked)return;stacked=next;
                bar.ColumnDefinitions[1].Width=next?new GridLength(0):GridLength.Auto;
                Grid.SetColumn(buttons,next?0:1);Grid.SetColumnSpan(buttons,next?2:1);Grid.SetRow(buttons,next?1:0);
                buttons.HorizontalAlignment=next?HorizontalAlignment.Stretch:HorizontalAlignment.Right;
                buttons.Margin=next?new Thickness(0,5,0,0):new Thickness(0);
            };
            artStatus=Text("",12,"Muted",true);artStatus.TextWrapping=TextWrapping.Wrap;artStatus.Margin=new Thickness(0,0,0,4);
            foot.Children.Add(artStatus);foot.Children.Add(bar);
            var hint=Text(UiText.T("先预览，再保存。未保存时离开此页会取消预览。"),12,"Muted");
            hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new Thickness(0,4,0,0);foot.Children.Add(hint);
            appearanceFooterCard=Card(appearanceFooter,new Thickness(12,7,12,7),new Thickness(0,6,7,0));
            Add(page,appearanceFooterCard,1);PaintWallpaper();RefreshLook();return page;
        }
    }
}
