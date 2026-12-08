using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LarpLauncher
{
    // Larp v1.2.4 / 00af3db: settings.rs:321-335 and dlss.rs:124-127,153-161,313-323.
    // Presentation only. Never infer an active backend from hardware or write configuration.
    internal static class GraphicsHelp
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string Norm(string v) { return (v ?? "").Trim().ToLowerInvariant(); }
        static readonly Dictionary<string, float> Modes = new Dictionary<string, float>{
            {"native",1f},{"ultra quality",0.77f},{"quality",2f/3f},{"balanced",0.58f},
            {"performance",0.5f},{"ultra performance",1f/3f} };
        static readonly Dictionary<string, string> Factors = new Dictionary<string, string>{
            {"native","1.0×"},{"ultra quality","0.77×"},{"quality","≈0.667×"},{"balanced","0.58×"},
            {"performance","0.50×"},{"ultra performance","≈0.333×"} };
        static readonly HashSet<string> Resolutions = new HashSet<string>{
            "5120x1440","3440x1440","3840x2160","2560x1440","1920x1080","1664x936","1280x720"};
        static readonly HashSet<string> OwnModes = new HashSet<string>{
            "1/1","1/2","2/3","3/4","4/5","5/6","7/8","9/10","11/12","14/15","29/30"};
        static readonly HashSet<string> Relevant = new HashSet<string>{
            "resolution","upscaler","upscaler_mode","scaling_mode","frame_generation","frame_generator","texture_detail","taa"};
        public static bool Has(string key) {return Relevant.Contains(key);}
        public static string ModeLabel(string raw,string label)
        {
            string factor; return Factors.TryGetValue(Norm(raw),out factor) ? label+" · "+factor : label;
        }
        static string Backend(string v) {switch (Norm(v)) {case "dlss":return "DLSS";case "fsr":return "FSR";case "dittosr":return "DittoSR";default:return "";}}
        static string Gen(string v) {switch (Norm(v)) {case "dlss":return "DLSS";case "fsr":return "FSR";case "mvfg":return "MVFG";case "ditto":return "Ditto";default:return "";}}
        static int Side(int output,float scale) {
            int lines=(int)Math.Floor((double)output*scale/16.0+0.5);
            return Math.Min(output/16,Math.Max(1,lines))*16;
        }
        static string Size(int w,int h){return w.ToString(Inv)+" × "+h.ToString(Inv);}
        static string Estimate(string output, double scale, bool grid)
        {
            if (!Resolutions.Contains(output)) return UiText.T("输出尺寸未明确，暂不估算内部尺寸。");
            string[] parts=output.Split('x');
            int w=int.Parse(parts[0],Inv), h=int.Parse(parts[1],Inv);
            int iw=grid ? Side(w,(float)scale) : (int)Math.Round(w*scale,MidpointRounding.AwayFromZero);
            int ih=grid ? Side(h,(float)scale) : (int)Math.Round(h*scale,MidpointRounding.AwayFromZero);
            double area=100.0*iw*ih/(w*h);
            return UiText.T("预计内部 ")+Size(iw,ih)+UiText.T(" → 输出 ")+Size(w,h)+UiText.T("。\n内部约占输出像素的 ")+area.ToString("0.#",Inv)+"%"+(grid?UiText.T("（按 16 像素对齐）。"):UiText.T("（按名义比例估算）。"));
        }
        public static string Hint(string key, Func<string,string> read)
        {
            string b=Norm(read("upscaler")), bk=Backend(b), m=Norm(read("upscaler_mode")), s=Norm(read("scaling_mode"));
            string o=Norm(read("resolution")), g=Norm(read("frame_generator")), f=Norm(read("frame_generation"));
            switch (key) {
                case "resolution": return UiText.T("这是最终输出尺寸，不等于内部渲染尺寸。");
                case "upscaler":
                    if (b=="off") return UiText.T("使用游戏自带渲染路径，内部尺寸看「游戏渲染比例」。");
                    if (bk.Length==0) return UiText.T("实际后端未确定；默认按可用性选 DLSS、FSR 或游戏自带路径。");
                    return UiText.T("下方估算按 ")+bk+UiText.T(" 可用计算；后端不可用时可能回退。");
                case "upscaler_mode":
                    if (b=="off") return UiText.T("超分已关闭，这一档不生效。请看「游戏渲染比例」。");
                    if (bk.Length==0) return UiText.T("尚未确定超分后端，不推算内部尺寸。选择具体技术可预览。");
                    float ratio;
                    if (!Modes.TryGetValue(m,out ratio)) return bk+UiText.T(" 模式未明确，不推算内部尺寸。下拉列表列出各档每边的比例。");
                    return bk+(m=="native"?(b=="dlss"?UiText.T(" 原生抗锯齿（DLAA）"):UiText.T(" 原生抗锯齿")):"")+UiText.T(" · 每边 ")+Factors[m]+"。\n"+Estimate(o,ratio,true);
                case "scaling_mode":
                    if (bk.Length!=0) return UiText.T("使用 ")+bk+UiText.T(" 时看「超分辨率模式」，两种比例不叠加。");
                    if (b!="off") return UiText.T("只在游戏自带路径生效；实际后端未确定。");
                    if (!OwnModes.Contains(s)) return UiText.T("未指定游戏渲染比例，暂不估算内部尺寸。");
                    string[] frac=s.Split('/'); double sc=double.Parse(frac[0],Inv)/double.Parse(frac[1],Inv);
                    return UiText.T("游戏自带路径 · 每边 ")+s+"。\n"+Estimate(o,sc,false);
                case "frame_generation":
                    if (f=="off") return UiText.T("已关闭插帧；不在真实渲染帧之间补画面。");
                    if (b=="off") return UiText.T("超分已关闭；此运行库的帧生成需要可用的超分后端。");
                    if ((g=="fsr"||g=="ditto") && (f=="3x"||f=="4x"||f=="5x"||f=="6x"))
                        return Gen(g)+UiText.T(" 每个渲染帧至多补一帧，不能按所选倍率推算显示帧率。");
                    if (f=="2x") return UiText.T("2× 指每个真实渲染帧间补一帧；显示帧率不是渲染帧率。");
                    return UiText.T("插帧增加显示帧，不等于提高真实渲染帧率或输入响应。");
                case "frame_generator": return UiText.T("选技术不等于开启插帧。实际倍率取决于后端和硬件。");
                case "texture_detail":
                    switch(Norm(read("texture_detail"))) {
                    case "full": return UiText.T("保留游戏请求的纹理细节；显存紧张时可尝试降低一级。");
                    case "1 level down": case "2 levels down": return UiText.T("降低流送纹理细节可缓解显存压力，近处表面也可能变糊。");
                    default: return UiText.T("调低会减少流送纹理的显存占用；F9 可查看运行时显存。");}
                case "taa": return bk.Length>0 ? bk+UiText.T(" 路径不用游戏自带 TAA2；无需为了超分改这个值。") : UiText.T("这是游戏自带的时间抗锯齿，与超分原生档不是同一设置。");
                default:return "";
            }
        }
    }

    internal sealed partial class LauncherWindow
    {
        sealed class HelpSlot {
            public string Key, Description; public TextBlock Text,Tip; public ComboBox Combo;
        }
        readonly List<HelpSlot> helpSlots = new List<HelpSlot>();
        string DraftValue(string key){string v;return pending.TryGetValue(key,out v)?v:baseline.Get(key);}
        void PaintHelp(HelpSlot slot){
            string t=GraphicsHelp.Hint(slot.Key,DraftValue);
            slot.Text.Text=t;
            slot.Tip.Text=slot.Description+"\n"+t;
            AutomationProperties.SetHelpText(slot.Combo,slot.Tip.Text);
        }
        void WireGraphicsHelp(string key,StackPanel panel,ComboBox combo,TextBlock tip){
            if (!GraphicsHelp.Has(key)) return;
            var line=Text("",12,"Muted");
            line.TextWrapping=TextWrapping.Wrap; line.Margin=new Thickness(0,5,0,2);
            AutomationProperties.SetAutomationId(line,"GraphicsHelp_"+key);
            var slot=new HelpSlot {Key=key,Description=tip.Text,Text=line,Tip=tip,Combo=combo};
            PaintHelp(slot);helpSlots.Add(slot);panel.Children.Add(line);
        }
        void RefreshGraphicsHelp(){foreach(var slot in helpSlots)PaintHelp(slot);}
    }
}