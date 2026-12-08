using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LarpLauncher
{
    // Presets deliberately use only the stable [picture] catalog. An engine profile and an
    // upscaler backend are NOT a preset. Unidentified runtime defaults keep both routes ready.
    internal static class GraphicsPresets
    {
        private enum Samples { Half, TwoThirds, FiveSixths, Native, ThreeQuarters }
        private enum Reconstruction { Performance, Balanced, Quality }
        private enum Texture { DropTwo, DropOne, Full }
        private sealed class Tier
        {
            public readonly string Id, Name, Hint, Native, Upscale, TextureValue;
            public Tier(string id,string name,string hint,Samples sample,Reconstruction mode,Texture texture)
            {
                Id=id;Name=name;Hint=hint;
                Native=new[]{"1/2","2/3","5/6","1/1","3/4"}[(int)sample];
                Upscale=new[]{"performance","balanced","quality"}[(int)mode];
                TextureValue=new[]{"2 levels down","1 level down","full"}[(int)texture];
            }
        }
        private static readonly Tier[] Tiers = {
            new Tier("performance",UiText.T("性能"),UiText.T("原生路径 1/2；超分性能模式；纹理降低两级。"),Samples.Half,Reconstruction.Performance,Texture.DropTwo),
            new Tier("balanced",UiText.T("均衡"),UiText.T("原生路径 2/3；超分平衡模式；纹理降低一级。"),Samples.TwoThirds,Reconstruction.Balanced,Texture.DropOne),
            new Tier("quality",UiText.T("画质"),UiText.T("原生路径 5/6；超分质量模式；纹理降低一级。"),Samples.FiveSixths,Reconstruction.Quality,Texture.DropOne),
            new Tier("ultra",UiText.T("极致"),UiText.T("原生路径 1:1；超分仍用质量模式，保留完整纹理，显存开销更高。"),Samples.Native,Reconstruction.Quality,Texture.Full)
        };
        private static readonly Tier[] Home = {
            new Tier("home-x-quality",UiText.T("X 画质"),"",Samples.FiveSixths,Reconstruction.Quality,Texture.DropOne),
            new Tier("home-x-performance",UiText.T("X 性能"),"",Samples.TwoThirds,Reconstruction.Balanced,Texture.DropTwo),
            new Tier("home-s-quality",UiText.T("S 画质"),"",Samples.ThreeQuarters,Reconstruction.Quality,Texture.DropOne),
            new Tier("home-s-performance",UiText.T("S 性能"),"",Samples.Half,Reconstruction.Performance,Texture.DropTwo)
        };
        internal static bool Matches(string id,IniDocument doc){try{return Targets(Get(id),doc).All(k=>Same(doc.Get(k.Key),k.Value));}catch(IOException){return false;}}
        private static readonly string[] Managed = {"scaling_mode","upscaler_mode","texture_detail"};
        private static readonly string[] Dependencies = {"upscaler","scaling_mode","upscaler_mode","texture_detail"};
        public static string[] Ids { get { return Tiers.Select(x=>x.Id).ToArray(); } }
        public static string[] Names { get { return Tiers.Select(x=>x.Name).ToArray(); } }
        public static string[] Hints { get { return Tiers.Select(x=>x.Hint).ToArray(); } }
        public static string[] Keys { get { return (string[])Managed.Clone(); } }
        private static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        private static Tier Get(string id)
        {
            var t=Tiers.Concat(Home).FirstOrDefault(x=>String.Equals(x.Id,id,StringComparison.Ordinal));
            if(t==null) throw new IOException(UiText.T("未识别这套画面预设，配置没有改动。"));
            return t;
        }
        private static Dictionary<string,string> Targets(Tier t,IniDocument current)
        {
            var r=new Dictionary<string,string>(StringComparer.Ordinal);
            string method=current.Get("upscaler");
            bool automatic=Same(method,"default"),native=Same(method,"off"),sr=Same(method,"dlss")||Same(method,"fsr")||Same(method,"dittosr");
            if(!automatic && !native && !sr) throw new IOException(UiText.T("当前超分后端无法识别。请先检查 upscaler；不会替你更换超分技术。"));
            if(automatic || native) r.Add("scaling_mode",t.Native);
            if(automatic || sr) r.Add("upscaler_mode",t.Upscale);
            r.Add("texture_detail",t.TextureValue);
            return r;
        }
        // The legacy INI writer looks up keys globally. Reject ambiguous or out-of-section
        // fields rather than accidentally modifying another section. Leave opaque future
        // sections, unknown keys and the [untested] options untouched.
        private static void ValidateShape(IniDocument doc,IDictionary<string,GraphicsOption> picture)
        {
            if(doc==null) throw new IOException(UiText.T("尚未读取画面配置。"));
            string section=null; var seen=new HashSet<string>(StringComparer.Ordinal);
            bool pictureSeen=false; int line=0;
            using(var reader=new StringReader(doc.Text()))
            {
                string s;
                while((s=reader.ReadLine())!=null)
                {
                    line++;int mark=s.IndexOfAny(new[]{';','#'}); if(mark>=0)s=s.Substring(0,mark);
                    s=s.Trim(); if(s.Length==0)continue;
                    if(s[0]=='[')
                    {
                        if(s.Length<3||s[s.Length-1]!=']'||s.IndexOf(']')!=s.Length-1) throw Problem(line,UiText.T("节标题格式有误"));
                        section=s.Substring(1,s.Length-2).Trim();
                        if(section.Length==0)throw Problem(line,UiText.T("节标题为空"));
                        if(Same(section,"picture"))
                        {
                            // IniDocument.Set locates the literal section marker when adding keys.
                            if(s!="[picture]"||pictureSeen)throw Problem(line,UiText.T("[picture] 重复或写法不规范"));
                            pictureSeen=true;
                        }
                        continue;
                    }
                    int eq=s.IndexOf('=');
                    if(eq<=0)
                    {
                        if(section==null||section=="picture")throw Problem(line,UiText.T("请使用 选项名 = 值"));
                        continue;
                    }
                    string key=s.Substring(0,eq).Trim(),value=s.Substring(eq+1).Trim(),lower=key.ToLowerInvariant();
                    bool controlled=Dependencies.Contains(lower);
                    if(controlled && section!=null && section!="picture")
                        throw Problem(line,"“"+key+UiText.T("”不在 [picture] 中，无法安全应用"));
                    if(section!=null && section!="picture")continue;
                    GraphicsOption option=null;
                    bool recognized=picture!=null && picture.TryGetValue(lower,out option);
                    if(!controlled && !recognized) continue;
                    if(key!=lower || !seen.Add(lower))throw Problem(line,"“"+key+UiText.T("”重复或大小写有歧义"));
                    if(recognized && !option.Accepts(value))throw Problem(line,"“"+option.Name+UiText.T("”的值不在当前版本的选项表中"));
                }
            }
        }
        private static IOException Problem(int line,string description)
        {return new IOException(UiText.T("settings.ini 第 ")+line+UiText.T(" 行：")+description+UiText.T("。未保存预设。"));}
        private static Dictionary<string,GraphicsOption> Schema(IEnumerable<GraphicsOption> catalog)
        {
            if(catalog==null)throw new IOException(UiText.T("画面选项表不可用。"));
            var picture=new Dictionary<string,GraphicsOption>(StringComparer.Ordinal);
            var dependencySet=new HashSet<string>(StringComparer.Ordinal);
            foreach(var o in catalog)
            {
                if(o==null)throw new IOException(UiText.T("画面选项表含空项。"));
                if(Dependencies.Contains(o.Key) && (!dependencySet.Add(o.Key)||o.Section!="picture"||o.Effect=="restart"))
                    throw new IOException(UiText.T("本版画面选项表无法安全使用 ")+o.Key+"。");
                if(o.Section!="picture")continue;
                if(picture.ContainsKey(o.Key))throw new IOException(UiText.T("画面选项表含重复键 ")+o.Key+"。");
                picture.Add(o.Key,o);
            }
            foreach(string key in Dependencies)if(!picture.ContainsKey(key))throw new IOException(UiText.T("当前版本不支持预设所需选项 ")+key+UiText.T("，未写入。"));
            return picture;
        }
        public static void ValidateCurrent(IniDocument current,IEnumerable<GraphicsOption> catalog)
        { ValidateShape(current,Schema(catalog)); }
        public static string Match(IniDocument current)
        {
            try
            {
                ValidateShape(current,null);
                foreach(var t in Tiers)if(Targets(t,current).All(k=>Same(current.Get(k.Key),k.Value)))return t.Id;
            }
            catch(IOException){}
            return "";
        }
        public static Dictionary<string,string> Changes(string id,IniDocument current,IEnumerable<GraphicsOption> catalog)
        {
            var t=Get(id);var schema=Schema(catalog);ValidateShape(current,schema);
            var target=Targets(t,current); var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var k in target)
            {
                if(!Managed.Contains(k.Key)||!schema[k.Key].Accepts(k.Value))throw new IOException(UiText.T("选项表不支持 ")+k.Key+" = "+k.Value+UiText.T("，未写入预设。"));
                if(!Same(current.Get(k.Key),k.Value))result.Add(k.Key,k.Value);
            }
            return result;
        }
        // A direct click saves no unrelated editor drafts. Reject even a route/backend change
        // since the pane was read: otherwise the calculated two-key route could be obsolete.
        public static int Apply(GameFiles game,string id,IniDocument displayed,IEnumerable<GraphicsOption> catalog)
        {
            if(game==null||displayed==null)throw new IOException(UiText.T("请先重新读取画面设置。"));
            if(catalog==null)throw new IOException(UiText.T("画面选项表不可用。"));
            return game.ApplyCheckedPreset(id,displayed,catalog.ToList());
        }
    }

    internal sealed partial class GameFiles
    {
        internal int ApplyCheckedPreset(string preset,IniDocument displayed,IList<GraphicsOption> catalog)
        {
            string id;string path=ActiveGraphicsPath(out id);
            if(!String.Equals(path,displayed.SourcePath,StringComparison.OrdinalIgnoreCase))
                throw new IOException(UiText.T("当前档案与读取时不同。请重新读取画面设置后再试。"));
            var current=new IniDocument(ReadText(path));
            if(!String.Equals(current.Original,displayed.Original,StringComparison.Ordinal))
                throw new IOException(UiText.T("画面配置已被其他程序修改。请重新读取，未保存预设。"));
            var delta=GraphicsPresets.Changes(preset,current,catalog);
            if(delta.Count==0)return 0; // No journal/lock or rewritten whitespace for a no-op.
            foreach(var option in catalog)
            {
                string v;if(delta.TryGetValue(option.Key,out v))current.Set(option.Section,option.Key,v);
            }
            string next=current.Text();
            // Verify the writer's actual serialized result, then use the established single,
            // recoverable config write. These pure checks all happen before lock/journal creation.
            var proposed=new IniDocument(next);
            GraphicsPresets.ValidateCurrent(proposed,catalog);
            if(!GraphicsPresets.Matches(preset,proposed))throw new IOException(UiText.T("写回后的预设未能通过校验；配置没有改动。"));
            WithGraphicsLock(id,delegate
            {
                string active;string actual=ActiveGraphicsPath(out active);
                if(!String.Equals(path,actual,StringComparison.OrdinalIgnoreCase)||active!=id)throw new IOException(UiText.T("写入前档案已切换，未保存预设。"));
                if(!String.Equals(ReadText(path),current.Original,StringComparison.Ordinal))throw new IOException(UiText.T("写入前画面配置有变化。请重新读取，未覆盖。"));
                SaveRecoverable(path,id,current.Original,next);
            });
            return delta.Count;
        }
    }
}