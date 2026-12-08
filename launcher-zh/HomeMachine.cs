using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
namespace LarpLauncher
{
    // Four local fields only. No serials, network requests, benchmark or device changes.
    internal sealed class HomeMachine
    {
        internal string Gpu=UiText.T("未读取"),Cpu=UiText.T("未读取"),Ram=UiText.T("未读取"),Screen=UiText.T("未读取");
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
        internal static HomeMachine Read(){
            var h=new HomeMachine();string fallback="";int active=0;
            Query("SELECT Name,CurrentHorizontalResolution,CurrentVerticalResolution,CurrentRefreshRate FROM Win32_VideoController",delegate(ManagementObject o){
                string name=V(o["Name"]);if(name.Length==0)return;if(fallback=="")fallback=name;
                int w=N(o["CurrentHorizontalResolution"]),v=N(o["CurrentVerticalResolution"]),hz=N(o["CurrentRefreshRate"]);if(w<=0||v<=0)return;
                if(++active==1){h.Gpu=name;h.Width=w;h.Height=v;h.Screen=w+" × "+v+(hz>=10&&hz<=1000?" · "+hz+" Hz":"");}
            });
            if(active==0&&fallback.Length>0)h.Gpu=fallback;
            if(active>1){h.Screen+=UiText.T("（首个活动输出）");}
            if(h.Gpu!=UiText.T("未读取")){h.Vram=Dedicated(h.Gpu);h.Gpu+=h.Vram>0?" · "+h.Vram.ToString("0.#",CultureInfo.InvariantCulture)+" GB":"";}
            var cpus=new List<string>();int threads=0;Query("SELECT Name,NumberOfLogicalProcessors FROM Win32_Processor",delegate(ManagementObject o){string n=V(o["Name"]);if(n.Length>0&&!cpus.Contains(n))cpus.Add(n);threads+=N(o["NumberOfLogicalProcessors"]);});
            if(cpus.Count>0)h.Cpu=String.Join(" / ",cpus)+(threads>0?" · "+threads+UiText.T(" 线程"):"");
            double bytes=0;Query("SELECT Capacity FROM Win32_PhysicalMemory",delegate(ManagementObject o){bytes+=D(o["Capacity"]);});if(bytes>0)h.Ram=(bytes/1073741824.0).ToString("0.#",CultureInfo.InvariantCulture)+" GB";
            return h;
        }
        internal int Suggest(){return Width<=0||Vram<=0?-1:Width>=3200?(Vram>=16?0:3):(Vram>=8?2:3);}
    }
}