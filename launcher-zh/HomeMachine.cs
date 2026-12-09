using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
namespace LarpLauncher
{
    // Four local fields only. No serials, network requests, benchmark or device changes.
    internal sealed class HomeMachine
    {
        internal string Gpu=UiText.T("未读取"),Cpu=UiText.T("未读取"),Ram=UiText.T("未读取"),Screen=UiText.T("未读取");
        internal string[] DarnerAdapters = new string[0];
        internal string GpuName = "", Driver = "—";
        internal int Width,Height; internal double Vram;
        static string V(object o){return o==null?"":Convert.ToString(o,CultureInfo.InvariantCulture).Trim();}
        static int N(object o){int n;return int.TryParse(V(o),out n)?n:0;}
        static double D(object o){double n;return double.TryParse(V(o),NumberStyles.Float,CultureInfo.InvariantCulture,out n)?n:0;}
        static void Query(string query,Action<ManagementObject> visit){try{var opts=new EnumerationOptions{Timeout=TimeSpan.FromSeconds(2),ReturnImmediately=true};using(var s=new ManagementObjectSearcher(@"root\CIMV2",query,opts))using(var rows=s.Get())foreach(ManagementObject r in rows)using(r)visit(r);}catch{}}
        static double Dedicated(string name){
            const string path=@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
            try{using(var cls=Registry.LocalMachine.OpenSubKey(path,false)){if(cls==null)return 0;var sizes=new HashSet<long>();
                foreach(var n in cls.GetSubKeyNames().Where(x=>x.Length==4&&x.All(Char.IsDigit))){using(var k=cls.OpenSubKey(n,false)){if(k==null||!String.Equals(name,V(k.GetValue("DriverDesc")),StringComparison.OrdinalIgnoreCase))continue;
                    var value=k.GetValue("HardwareInformation.qwMemorySize");long bytes=value is long?(long)value:value is byte[]&&((byte[])value).Length==8?BitConverter.ToInt64((byte[])value,0):0;if(bytes>0)sizes.Add(bytes);
                }}return sizes.Count==1?sizes.First()/1073741824.0:0;}}catch{return 0;}
        }
        internal sealed class Adapter
        {
            internal string Name, Driver;
            internal int Width, Height, Hertz;
            internal double Vram;
            internal bool IsDiscrete
            {
                get { return Regex.IsMatch(Name, @"\b(?:GeForce|Quadro|RTX|Radeon RX|Radeon PRO|Arc(?:\(TM\))?\s*[AB]\d)", RegexOptions.IgnoreCase); }
            }
        }

        internal static Adapter PickAdapter(IEnumerable<Adapter> candidates)
        {
            return candidates.OrderByDescending(adapter => adapter.IsDiscrete)
                .ThenByDescending(adapter => adapter.Vram)
                .ThenByDescending(adapter => adapter.Width > 0).FirstOrDefault();
        }

        internal static HomeMachine Read(){
            var h=new HomeMachine();
            var candidates = new List<Adapter>();
            Query("SELECT Name,DriverVersion,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate FROM Win32_VideoController", delegate(ManagementObject o)
            {
                string name = V(o["Name"]);
                if (name.Length == 0) return;
                candidates.Add(new Adapter { Name = name, Driver = V(o["DriverVersion"]), Vram = Dedicated(name),
                    Width = N(o["CurrentHorizontalResolution"]), Height = N(o["CurrentVerticalResolution"]), Hertz = N(o["CurrentRefreshRate"]) });
            });
            h.DarnerAdapters = candidates.Where(adapter => adapter.Vram >= 2)
                .Select(adapter => adapter.Name).Distinct(StringComparer.Ordinal).ToArray();
            var rendering = PickAdapter(candidates);
            if (rendering != null)
            {
                h.GpuName = rendering.Name;
                if (!String.IsNullOrWhiteSpace(rendering.Driver)) h.Driver = rendering.Driver;
                h.Vram = rendering.Vram;
                h.Gpu = h.GpuName + (h.Vram > 0 ? " · " + h.Vram.ToString("0.#", CultureInfo.InvariantCulture) + " GB" : "");
            }
            var screen = candidates.Where(adapter => adapter.Width > 0 && adapter.Height > 0)
                .OrderByDescending(adapter => (long)adapter.Width * adapter.Height).FirstOrDefault();
            if (screen != null)
            {
                h.Width = screen.Width;
                h.Height = screen.Height;
                h.Screen = screen.Width + " × " + screen.Height + (screen.Hertz >= 10 && screen.Hertz <= 1000 ? " · " + screen.Hertz + " Hz" : "");
            }
            var cpus=new List<string>();int threads=0;Query("SELECT Name,NumberOfLogicalProcessors FROM Win32_Processor",delegate(ManagementObject o){string n=V(o["Name"]);if(n.Length>0&&!cpus.Contains(n))cpus.Add(n);threads+=N(o["NumberOfLogicalProcessors"]);});
            if(cpus.Count>0)h.Cpu=String.Join(" / ",cpus)+(threads>0?" · "+threads+UiText.T(" 线程"):"");
            double bytes=0;Query("SELECT Capacity FROM Win32_PhysicalMemory",delegate(ManagementObject o){bytes+=D(o["Capacity"]);});if(bytes>0)h.Ram=(bytes/1073741824.0).ToString("0.#",CultureInfo.InvariantCulture)+" GB";
            return h;
        }
        internal int Suggest()
        {
            if (Width <= 0 || Vram <= 0) return -1;
            if (Width >= 3400) return Vram >= 12 ? 0 : 1;
            if (Width >= 2400) return Vram >= 10 ? 0 : 1;
            return Vram >= 8 ? 2 : 3;
        }

        internal string UltimateWarning()
        {
            var warnings = new List<string>();
            if (GpuName.Length != 0)
            {
                if (Regex.IsMatch(GpuName, "AMD|Radeon", RegexOptions.IgnoreCase))
                    warnings.Add(UiText.T("检测到 AMD 显卡。终极档预填 DLSS 4×，请选择与你的运行库兼容的帧生成后端。"));
                else if (!Regex.IsMatch(GpuName, @"\bRTX\s*50\d{2}\b", RegexOptions.IgnoreCase))
                    warnings.Add(UiText.T("检测到的显卡并非 GeForce RTX 50 系。请确认当前驱动和运行库支持 DLSS 4×。"));
            }
            if (Vram > 0 && Vram <= 12)
                warnings.Add(UiText.T("显存为 12 GB 或更少。原生 4K 加最高纹理和视距可能出现卡顿。"));
            if (Width > 0 && Height > 0 && (Width < 3840 || Height < 2160))
                warnings.Add(String.Format(UiText.T("检测到显示分辨率为 {0} × {1}。终极档会把游戏输出设为 3840 × 2160。"), Width, Height));
            return String.Join(Environment.NewLine, warnings);
        }
    }

    internal sealed partial class LauncherWindow
    {
        private bool ConfirmUltimate()
        {
            string warning = homeMachine == null ? "" : homeMachine.UltimateWarning();
            return warning.Length == 0 || ConfirmAction(warning + Environment.NewLine + UiText.T("仍要套用终极档？"));
        }
    }
}
