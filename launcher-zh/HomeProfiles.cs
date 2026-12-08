using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
namespace LarpLauncher {
    internal sealed partial class LauncherWindow {
        private int namedHome=-1,savedNamedHome=-1; private bool pickingHome; private string prefSnapshot;
        private Button disableHomeStart;
        private static readonly string[] HomeCopy={
            UiText.T("原生 5/6 · 超分质量 · 纹理降一级"),
            UiText.T("原生 2/3 · 超分均衡 · 纹理降两级"),
            UiText.T("原生 3/4 · 超分质量 · 纹理降一级"),
            UiText.T("原生 1/2 · 超分性能 · 纹理降两级")
        };
        // No implicit conversion of old console defaults to an explicit command-line override.
        string PrefContents(){if(!File.Exists(HomePrefs))return "";if(new FileInfo(HomePrefs).Length>1024)throw new IOException(UiText.T("启动偏好格式未知，未覆盖。"));return File.ReadAllText(HomePrefs);}
        void ReadHomeChoice(){
            pickingHome=true;
            try {
                string raw=PrefContents();prefSnapshot=raw;
                string[] p=raw.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
                if(p.Length==0){homeSavedDevice=console.SelectedIndex=0;homeSavedIntro=false;intro.IsChecked=false;namedHome=savedNamedHome=-1;return;}
                bool one=p.Length==3&&p[0]=="version=1",two=p.Length==4&&p[0]=="version=2";
                if((!one&&!two)||(p[1]!="series=X"&&p[1]!="series=S")||(p[2]!="intro=0"&&p[2]!="intro=1")){prefSnapshot=null;return;}
                int dev=p[1]=="series=S"?1:0;int id=-1;
                if(two&&p[3]!="preset=none"){id=Array.FindIndex(HomeTier,x=>"preset="+x==p[3]);if(id<0||(id<2?0:1)!=dev){prefSnapshot=null;return;}}
                homeSavedDevice=console.SelectedIndex=dev;homeSavedIntro=p[2]=="intro=1";intro.IsChecked=homeSavedIntro;namedHome=savedNamedHome=id;
            } catch(IOException){prefSnapshot=null;} catch(UnauthorizedAccessException){prefSnapshot=null;}
            finally{pickingHome=false;}
        }
        void OnManualConsole(){if(pickingHome||namedHome<0||(namedHome<2?0:1)==console.SelectedIndex)return;ClearNamedHome();}
        void ClearNamedHome(){
            if(busy||updating||saveBusy||backingUpSave)return;
            if(homeTier>=0&&OwnsDraft())pending.Clear();
            homeDraft=null;homeTier=-1;namedHome=-1;UpdateControls();
            Say(UiText.T("已改用原启动方式。已保存的画面参数保留；需要时可在画面设置撤销。"),false);
        }
        void CheckHomeSnapshot(){
            if(prefSnapshot==null||PrefContents()!=prefSnapshot)throw new IOException(UiText.T("启动偏好格式未知或已在别处修改。请重新读取，未覆盖。"));
        }
        void SaveHome(){
            RequireIdle();if(updating||saveBusy||backingUpSave)throw new IOException(UiText.T("启动器正忙，请稍后保存。"));
            if(!HomeSessionDirty()){ApplyChanges();RefreshHomeState();return;}
            CheckHomeSnapshot();
            string f=HomePrefs;string folder=Path.GetDirectoryName(f);Directory.CreateDirectory(folder);
            using(var l=new FileStream(Path.Combine(folder,"home-choice.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                CheckHomeSnapshot();ApplyChanges();
                string text="version=2\r\nseries="+(console.SelectedIndex==1?"S":"X")+"\r\nintro="+(intro.IsChecked==true?"1":"0")+"\r\npreset="+(namedHome>=0?HomeTier[namedHome]:"none")+"\r\n";
                string tmp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
                try{File.WriteAllText(tmp,text,new UTF8Encoding(false));CheckHomeSnapshot();if(File.Exists(f))File.Replace(tmp,f,null,true);else File.Move(tmp,f);}
                catch(Exception ex){throw new IOException(UiText.T("画面已保存，启动偏好未保存：")+ex.Message,ex);}finally{if(File.Exists(tmp))File.Delete(tmp);}
                prefSnapshot=text;homeSavedDevice=console.SelectedIndex;homeSavedIntro=intro.IsChecked==true;savedNamedHome=namedHome;
            }
            RefreshHomeState();Say(UiText.T("配置已保存。不会自动启动游戏。"),false);
        }
    }
    internal sealed partial class GameFiles {
        internal string HomeAdapter(ScriptKind kind,bool separateChinese){
            string f=kind==ScriptKind.Enhanced?"Larp.Home.v017.Enhanced.ps1":kind==ScriptKind.Stock124?"Larp.Home.v017.Stock.ps1":null;
            if(f==null)throw new IOException(UiText.T("启动脚本未核验，不能使用首页指定主机。"));
            if(!StableWindows.Eq(RuntimeUpdate.Fingerprint(RuntimePath(separateChinese)),StableWindows.CurrentExe))throw new IOException(UiText.T("首页明确指定主机和流送预算仅对已核验的 v1.2.4 生效。可取消预设启动参数，改用原启动方式。"));
            string path=Path.Combine(Root,f);
            string known=kind==ScriptKind.Enhanced?"5A90674F03A7C8B688EA98C3513E6B1B5FAC388E0BC963FBACE3C3C0531BCC72":"D928649B4EA7E8DEDF7BC6796672C311F733F67BD83F9F97C299F660F96B47C7";
            if(!StableWindows.Eq(RuntimeUpdate.Fingerprint(path),known))throw new IOException(UiText.T("缺少或无法核验适配器 ")+f+UiText.T("。请与 v0.17 启动器放在同一目录，或取消预设启动参数。"));
            return path;
        }
    }
}