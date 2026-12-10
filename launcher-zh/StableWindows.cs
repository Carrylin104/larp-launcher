using System;
using System.IO;
using System.Linq;

namespace LarpLauncher
{
    internal enum ScriptKind { Missing, Stock124, Enhanced, Unverified, Stock130, Stock131Rc3, OfficialFull }
    internal static class StableWindows
    {
        internal const string Current="v1.2.4", Prior="v1.2.3";
        internal const string CurrentExe="81C91BD9CB52651537B29D1D1E05B83B15B553514357D7AD21EEED4DB2C8F897";
        internal const string PriorExe="7F8B3A5D0E84D1D990CDD184BA95FFA207A73FFE53C0CFC7F81663567C301607";
        internal const string CurrentFull="FEDAD17E1312DBD43CED5534C3F766C4B52FD7ABC42A477ED6FF1CB60E022F67";
        internal const string CurrentUpdate="5476A555838C7BF5B4C64CEC488A2CE587DC8289485619CF8F6CFADCCE96BF65";
        internal const string StockScript="DCEA020E208D103C554450A6A42B51C8D42AB4D6ED72B55133F4C2D5AF09C02A";
        internal const string EnhancedScript="077FA2A73361CA0CAB7A4895609B36602302989C85D2E23DD00FDDC8C0B2ABD2";
        internal const string Tag130="v1.3.0", Exe130="486050EC3B81A4688138F298DB549116249FFE67E558EEB55B51638903C4115C";
        internal const string Script130="C872E9D2D4F1FA6C5E4B82ABDDC3EE48DF928258699A9C418159EC27A8093349";
        internal const string Full130="4B8E5AA91FEB90FF199679624EFEF402DC9864D11773533FC7D075D734873BE7", Update130="19497E9DE1002550FE7FAA16444A5367B49A94EA1D125D4DC5BB083CF5828841";
        internal const string Tag131Rc3 = "v1.3.1-rc.3";
        internal const string Exe131Rc3 = "CB992AE9A72B8B2F34D681796BF3FDD59BF88F9EA70CAD04A57653709DAC1081";
        internal const string Script131Rc3 = "68B7D052CE263946BB8D9C91519370BECDB8CEA8F194897C040B0190DA96B68A";
        internal const string Full131Rc3 = "E7E207FEC26BB310BDE473882786E10E3E223BA57E42B1031380293F4B8562E0";
        internal static bool ModernStock(ScriptKind kind) { return kind == ScriptKind.Stock130 || UsesOfficialScript(kind); }
        internal static bool UsesOfficialScript(ScriptKind kind) { return kind == ScriptKind.Stock131Rc3 || kind == ScriptKind.OfficialFull; }
        internal static bool Stock(ScriptKind kind) { return kind == ScriptKind.Stock124 || ModernStock(kind); }
        internal static bool ModernExe(string hash) { return Eq(hash, Exe130) || Eq(hash, Exe131Rc3); }
        internal static bool PairAllowed(ScriptKind script, string exe)
        {
            if (script == ScriptKind.Stock130) return Eq(exe, Exe130);
            if (script == ScriptKind.Stock131Rc3) return Eq(exe, Exe131Rc3);
            if (script == ScriptKind.OfficialFull) return false; // Needs its recorded executable and script hashes together.
            return !ModernExe(exe);
        }
        internal static bool Eq(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        internal static string Verified(string sha){return Eq(sha,Exe131Rc3)?Tag131Rc3:Eq(sha,Exe130)?Tag130:Eq(sha,CurrentExe)?Current:Eq(sha,PriorExe)?Prior:null;}
        internal static ScriptKind Kind(string sha){return sha==null?ScriptKind.Missing:Eq(sha,Script131Rc3)?ScriptKind.Stock131Rc3:Eq(sha,Script130)?ScriptKind.Stock130:Eq(sha,StockScript)?ScriptKind.Stock124:Eq(sha,EnhancedScript)?ScriptKind.Enhanced:ScriptKind.Unverified;}
        internal static string ScriptDigest(ScriptKind kind)
        {
            switch (kind)
            {
                case ScriptKind.Stock131Rc3: return Script131Rc3;
                case ScriptKind.Stock130: return Script130;
                case ScriptKind.Stock124: return StockScript;
                case ScriptKind.Enhanced: return EnhancedScript;
                default: return null;
            }
        }
        internal static string Describe(ScriptKind k){
            if(k==ScriptKind.OfficialFull)return EditorField.L("官方完整包配套脚本（已校验）","Companion script verified from the official full package");
            return k==ScriptKind.Stock131Rc3?EditorField.L("官方 v1.3.1-rc.3 标准脚本","Official v1.3.1-rc.3 stock script"):k==ScriptKind.Stock130?EditorField.L("官方 v1.3.0 标准脚本","Official v1.3.0 stock script"):k==ScriptKind.Stock124?UiText.T("官方 v1.2.4 标准脚本"):k==ScriptKind.Enhanced?UiText.T("本机增强脚本（已核验）"):k==ScriptKind.Unverified?UiText.T("脚本内容未核验"):UiText.T("未找到启动脚本");
        }
        internal static bool PackageMatchesPin(string tag,string kind,string sha,long size){
            if(Eq(tag,Tag131Rc3))return Eq(kind,"FULL")&&Eq(sha,Full131Rc3)&&size==133089465;
            if(Eq(tag,Tag130))return Eq(kind,"FULL")?Eq(sha,Full130)&&size==132928911:Eq(kind,"UPDATE")&&Eq(sha,Update130)&&size==17728411;
            if(!Eq(tag,Current))return true;
            return Eq(kind,"FULL")?Eq(sha,CurrentFull)&&size==133985603:Eq(kind,"UPDATE")&&Eq(sha,CurrentUpdate)&&size==18097016;
        }
        // UPDATE is not a complete install. Be conservative: require an identified base and
        // evidence of each dependency group before suggesting it. A full package remains the safe fallback.
        internal static bool MatchesBaseLayout(Func<string,long> length){
            string[] files={"D3D12/D3D12Core.dll","D3D12/d3d12SDKLayers.dll","dlss/nvngx_dlss.dll","dlss/nvngx_dlssd.dll","dlss/nvngx_dlssg.dll","fsr/amd_fidelityfx_framegeneration_dx12.dll","fsr/amd_fidelityfx_loader_dx12.dll","fsr/amd_fidelityfx_upscaler_dx12.dll"};
            long[] sizes={4874024,5832504,58956912,48343664,7506544,29679376,39184,57664272};
            for(int i=0;i<files.Length;i++)if(length(files[i])!=sizes[i])return false;return true;
        }
        internal static bool HasSharedRuntime(GameFiles game){
            if(game==null)return false;
            string bin=Path.Combine(game.Root,"bin");
            try{
                return MatchesBaseLayout(n=>{var f=new FileInfo(Path.Combine(bin,n));return f.Exists?f.Length:-1L;});
            }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        }
    }

    internal sealed partial class GameFiles
    {
        private string OfficialIdentityPath { get { return Path.Combine(Path.GetDirectoryName(ScriptPath),OfficialRuntimeIdentity.FileName); } }

        internal OfficialRuntimeIdentity VerifiedOfficialIdentity(string exeHash)
        {
            var script = new FileInfo(ScriptPath);
            if (exeHash == null || !script.Exists || script.Length < 1 || script.Length > 1024 * 1024) return null;
            var identity = OfficialRuntimeIdentity.Read(OfficialIdentityPath);
            return identity != null && identity.Matches(exeHash, RuntimeUpdate.Fingerprint(ScriptPath)) ? identity : null;
        }

        internal ScriptKind DetectScript(){
            if(!File.Exists(ScriptPath))return ScriptKind.Missing;
            return DetectScript(RuntimeUpdate.Fingerprint(RuntimePath(false)));
        }

        internal ScriptKind DetectScript(string exeHash){
            if(!File.Exists(ScriptPath))return ScriptKind.Missing;
            var f=new FileInfo(ScriptPath);if(f.Length<1||f.Length>1024*1024)return ScriptKind.Unverified;
            if(RuntimeBundle.Exists(OfficialIdentityPath))
                return VerifiedOfficialIdentity(exeHash) != null ? ScriptKind.OfficialFull : ScriptKind.Unverified;
            var kind=StableWindows.Kind(RuntimeUpdate.Fingerprint(ScriptPath));
            return StableWindows.PairAllowed(kind,exeHash)?kind:ScriptKind.Unverified;
        }
        internal void RequireEnhancedScript(){
            ScriptKind mode=DetectScript();if(mode!=ScriptKind.Enhanced)throw new IOException(UiText.T("此操作需要已核验的本机增强脚本，未修改 options.ini。官方标准脚本不支持该选项。"));
        }
    }

    internal sealed partial class LauncherWindow
    {
        private ScriptKind detectedScript;
        private string verifiedRuntimeTag;
        private bool completeRuntimeBase;
        private bool WantsChinese {get{return detectedScript==ScriptKind.Enhanced && runtime!=null && runtime.SelectedIndex==0;}}
        private void ShowScriptControls(){
            if(runtime==null || prompts==null)return;
            bool ext=detectedScript==ScriptKind.Enhanced;
            if(ext && runtime.Items.Count!=2){runtime.ItemsSource=new[]{UiText.T("简体中文"),UiText.T("英文")};runtime.SelectedIndex=builtInLanguage||File.Exists(game.RuntimePath(true))?0:1;}
            else if(!ext){string display=StableWindows.Stock(detectedScript)?UiText.T("运行库默认语言"):UiText.T("尚未识别脚本");if(runtime.Items.Count!=1 || !Equals(runtime.Items[0],display)){runtime.ItemsSource=new[]{display};runtime.SelectedIndex=0;}}
            runtime.IsEnabled=ext;
            runtime.ToolTip=ext?UiText.T("由已核验的增强脚本提供。"):UiText.T("只有增强脚本能传语言参数。官方标准脚本不接受 -Chinese 或 -RuntimeLanguage。");
            prompts.IsEnabled=true;
            ReadPromptStyle();
        }
    }
}
