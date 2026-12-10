using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
namespace LarpLauncher {
 internal sealed partial class LauncherWindow {
   private InventorySnapshot officialSnapshot;
   private CancellationTokenSource directoryCheck, directoryDownloadCts;
   private bool directoryFresh, manualCompare, directoryInstalling, directoryDownloadIndeterminate, directoryDownloadError;
   private string referenceTag, selectedTag, selectedAssetName, lastDirectoryDownloadPath;
   private string directoryNotice = UiText.T("尚未在线查询；不把离线版本号当作最新。");
   private string directoryDownloadMessage = "";
   private double directoryDownloadFraction;
   private int directoryFilterIndex;
   private TextBlock directorySummary, directoryCompare, directoryDetail, directoryInfo, directoryDownloadStatus;
   private ComboBox directoryFilter, directoryAssetPicker;
   private ListBox directoryList;
   private ProgressBar directoryProgress;
   private Button directoryManual, directoryAuto, directoryCancel, directoryOpenPage;
   private Button directoryDownloadBtn, directoryInstallBtn, directoryCancelDownloadBtn, directoryOpenDownloadsBtn;
   private Func<string,int,CancellationToken,string[]> fixtureMetadata=null; // in-memory seam; never loaded from disk, arguments, environment or links

   private bool directoryExpanded;

   private UIElement DirectoryPane(){
     var p=new StackPanel();
     var source=Text(UiText.T("仅查询 larpcity/larp 运行库。包含官方发布、预发布和只保留源码的标签；不包含启动器自身或其他分支项目。"),12,"Muted");
     source.TextWrapping=TextWrapping.Wrap;
     p.Children.Add(source);
     directorySummary=DirectoryLine(15,true);p.Children.Add(directorySummary);
     directoryCompare=DirectoryLine(13,false);p.Children.Add(directoryCompare);

     var tools=new DockPanel{LastChildFill=true,Margin=new Thickness(0,8,0,4)};
     directoryFilter=new ComboBox{
       ItemsSource=new[]{
         UiText.T("全部版本"),UiText.T("正式发布"),UiText.T("预发布 / RC"),UiText.T("仅源码标签"),
         UiText.T("含 Windows NVIDIA 包"),EditorField.L("含 Windows AMD 包","With Windows AMD packages")
       },
       SelectedIndex=directoryFilterIndex,
       MinWidth=172,
       VerticalAlignment=VerticalAlignment.Center
     };
     AutomationProperties.SetName(directoryFilter,UiText.T("筛选 LarpCity 官方目录"));
     DockPanel.SetDock(directoryFilter,Dock.Right);
     tools.Children.Add(directoryFilter);
     var leftTools=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
     refreshOfficial=Button(UiText.T("检查官方更新"),CheckOfficialReleases,"Primary");
     refreshOfficial.Margin=new Thickness(0,0,7,0);
     directoryCancel=Button(UiText.T("取消查询"),delegate{if(directoryCheck!=null)directoryCheck.Cancel();},"SubtleBtn");
     directoryCancel.Margin=new Thickness(0,0,7,0);
     leftTools.Children.Add(refreshOfficial);
     leftTools.Children.Add(directoryCancel);
     tools.Children.Add(leftTools);
     p.Children.Add(tools);

     directoryInfo=DirectoryLine(11.5,false);p.Children.Add(directoryInfo);

     directoryList=new ListBox{MinHeight=80,MaxHeight=142,Margin=new Thickness(0,6,0,0)};
     directoryList.SetResourceReference(Control.BackgroundProperty,"Input");
     directoryList.SetResourceReference(Control.ForegroundProperty,"Text");
     AutomationProperties.SetName(directoryList,UiText.T("官方版本目录"));
     p.Children.Add(directoryList);

     directoryDetail=DirectoryLine(12,false);p.Children.Add(directoryDetail);

     // Direct download panel for any selected release asset or source tag archive
     var dlStack=new StackPanel();
     var dlHead=new DockPanel{LastChildFill=true};
     var dlPathHint=new TextBlock{Text="larp-downloads\\",FontFamily=MonoFont,FontSize=10.5,Foreground=Brush("Muted"),VerticalAlignment=VerticalAlignment.Center};
     DockPanel.SetDock(dlPathHint,Dock.Right);
     dlHead.Children.Add(dlPathHint);
     dlHead.Children.Add(Text(EditorField.L("下载所选版本","Download selected version"),12.5,"Text",true));
     dlStack.Children.Add(dlHead);

     directoryAssetPicker=new ComboBox{Margin=new Thickness(0,6,0,8)};
     AutomationProperties.SetName(directoryAssetPicker,EditorField.L("选择要下载的文件或源码归档","Choose package or source archive to download"));
     dlStack.Children.Add(directoryAssetPicker);

     var dlActions=new WrapPanel();
     directoryInstallBtn=Button(EditorField.L("下载并安装","Download & install"),delegate{DownloadDirectorySelected(true);},"Primary");
     directoryInstallBtn.Margin=new Thickness(0,0,7,4);
     directoryDownloadBtn=Button(EditorField.L("下载到本机","Download file"),delegate{DownloadDirectorySelected(false);},"Primary");
     directoryDownloadBtn.Margin=new Thickness(0,0,7,4);
     directoryCancelDownloadBtn=Button(UiText.T("取消下载"),delegate{if(directoryDownloadCts!=null)directoryDownloadCts.Cancel();},"SubtleBtn");
     directoryCancelDownloadBtn.Margin=new Thickness(0,0,7,4);
     directoryOpenDownloadsBtn=Button(EditorField.L("打开下载目录","Open downloads"),OpenDirectoryDownloads,"SubtleBtn");
     directoryOpenDownloadsBtn.Margin=new Thickness(0,0,7,4);
     dlActions.Children.Add(directoryInstallBtn);
     dlActions.Children.Add(directoryDownloadBtn);
     dlActions.Children.Add(directoryCancelDownloadBtn);
     dlActions.Children.Add(directoryOpenDownloadsBtn);
     dlStack.Children.Add(dlActions);

     directoryProgress=new ProgressBar{Height=5,Minimum=0,Maximum=1,Margin=new Thickness(0,5,0,4),Visibility=Visibility.Collapsed};
     AutomationProperties.SetName(directoryProgress,UiText.T("官方下载进度"));
     dlStack.Children.Add(directoryProgress);

     directoryDownloadStatus=Text("",12,"Muted");
     directoryDownloadStatus.TextWrapping=TextWrapping.Wrap;
     directoryDownloadStatus.Margin=new Thickness(0,2,0,0);
     directoryDownloadStatus.Visibility=Visibility.Collapsed;
     dlStack.Children.Add(directoryDownloadStatus);

     var dlBox=new Border{
       Child=dlStack,
       Background=Brush("Input"),
       BorderBrush=Brush("Rule"),
       BorderThickness=new Thickness(1),
       CornerRadius=new CornerRadius(8),
       Padding=new Thickness(12,9,12,9),
       Margin=new Thickness(0,9,0,4)
     };
     p.Children.Add(dlBox);

     var cm=new WrapPanel{Margin=new Thickness(0,6,0,0)};
     directoryManual=Button(UiText.T("用选中版本作对照"),delegate{var row=directoryList.SelectedItem as OfficialRow;if(row!=null){referenceTag=row.Tag;manualCompare=true;UpdateDirectory();}},"SubtleBtn");
     directoryAuto=Button(UiText.T("按本机检测"),delegate{manualCompare=false;UpdateDirectory();},"SubtleBtn");
     directoryOpenPage=Button(EditorField.L("打开所选发布页","Open on GitHub"),delegate{
       var row=directoryList.SelectedItem as OfficialRow;
       if(row==null)return;
       string escaped=String.Join("/",row.Tag.Split('/').Select(Uri.EscapeDataString));
       ShowBrowserPage(row.TagOnly?"https://github.com/larpcity/larp/tree/"+escaped:"https://github.com/larpcity/larp/releases/tag/"+Uri.EscapeDataString(row.Tag));
     },"SubtleBtn");
     foreach(var btn in new[]{directoryManual,directoryAuto,directoryOpenPage}){btn.Margin=new Thickness(0,0,7,4);cm.Children.Add(btn);}
     p.Children.Add(cm);

     directoryFilter.SelectionChanged+=delegate{directoryFilterIndex=directoryFilter.SelectedIndex;FillDirectory();};
     directoryList.SelectionChanged+=delegate{
       var row=directoryList.SelectedItem as OfficialRow;
       if(row!=null)selectedTag=row.Tag;
       FillDirectoryAssets(row);
       UpdateDirectory();
     };
     directoryAssetPicker.SelectionChanged+=delegate{
       var item=directoryAssetPicker.SelectedItem as DirectoryDownloadItem;
       if(item!=null)selectedAssetName=item.SaveName;
       UpdateDirectory();
     };
     FillDirectory();
     var section=Disclosure(UiText.T("LarpCity 官方版本"),p);
     section.IsExpanded=directoryExpanded||directoryDownloadCts!=null;
     section.Expanded+=(sender,e)=>directoryExpanded=true;
     section.Collapsed+=(sender,e)=>directoryExpanded=false;
     return Card(section,new Thickness(14,10,14,10),new Thickness(0,0,4,10));
   }

   private TextBlock DirectoryLine(double size,bool strong){
     var b=Text("",size,strong?"AccentInk":"Muted",strong);
     b.TextWrapping=TextWrapping.Wrap;
     b.Margin=new Thickness(0,5,0,0);
     return b;
   }

   private void FillDirectory(){
     if(directoryList==null)return;
     var wanted=selectedTag;
     var entries=officialSnapshot==null?new OfficialRow[0]:officialSnapshot.Rows.Where(x=>directoryFilterIndex==0||(directoryFilterIndex==1&&!x.TagOnly&&!x.Preview)||(directoryFilterIndex==2&&x.Preview)||(directoryFilterIndex==3&&x.TagOnly)||(directoryFilterIndex==4&&x.Nvidia)||(directoryFilterIndex==5&&x.Amd)).ToArray();
     directoryList.ItemsSource=entries;
     var pick=entries.FirstOrDefault(x=>x.Tag==wanted)??entries.FirstOrDefault(x=>x==officialSnapshot.Latest)??entries.FirstOrDefault();
     directoryList.SelectedItem=pick;
     FillDirectoryAssets(pick);
     UpdateDirectory();
   }

   private void FillDirectoryAssets(OfficialRow row){
     if(directoryAssetPicker==null)return;
     var items=row==null||row.Downloads==null?new DirectoryDownloadItem[0]:row.Downloads;
     directoryAssetPicker.ItemsSource=items;
     directoryAssetPicker.SelectedItem=items.FirstOrDefault(x=>x.SaveName==selectedAssetName)??items.FirstOrDefault();
   }

   private bool DirectoryCurrent(){return directoryFresh&&officialSnapshot!=null&&DateTimeOffset.UtcNow-officialSnapshot.CheckedAt.ToUniversalTime()<=TimeSpan.FromMinutes(15);}

   private void UpdateDirectory(){
     RefreshFusionOperation();
     if(directoryInfo==null||directoryList==null||directoryManual==null||directoryAuto==null)return;
     var snap=officialSnapshot;
     var row=directoryList.SelectedItem as OfficialRow;
     var item=directoryAssetPicker==null?null:directoryAssetPicker.SelectedItem as DirectoryDownloadItem;
     bool online=DirectoryCurrent()&&!checkingReleases;
     bool dlActive=directoryDownloadCts!=null;
     refreshOfficial.IsEnabled=!checkingReleases&&!updating;
     directoryCancel.Visibility=checkingReleases?Visibility.Visible:Visibility.Collapsed;
     directoryManual.IsEnabled=row!=null;
     directoryAuto.IsEnabled=manualCompare;
     if(directoryOpenPage!=null){
       directoryOpenPage.IsEnabled=row!=null;
       directoryOpenPage.Content=row!=null&&row.TagOnly?EditorField.L("打开标签源码页","Open tag on GitHub"):EditorField.L("打开所选发布页","Open selected release");
     }
     if(directoryAssetPicker!=null){
       directoryAssetPicker.IsEnabled=!updating&&!checkingReleases&&row!=null&&row.Downloads!=null&&row.Downloads.Length>0;
     }
     if(directoryDownloadBtn!=null&&directoryInstallBtn!=null){
       bool canDownload=item!=null&&!checkingReleases&&!updating;
       bool canInstall=canDownload&&item.IsWindowsRuntime&&!busy;
       bool showInstall=item!=null&&item.IsWindowsRuntime;
       directoryInstallBtn.Visibility=showInstall?Visibility.Visible:Visibility.Collapsed;
       directoryInstallBtn.IsEnabled=canInstall;
       directoryDownloadBtn.IsEnabled=canDownload;
       directoryDownloadBtn.Style=(Style)FindResource(showInstall?"SubtleBtn":"Primary");
       directoryDownloadBtn.Content=item!=null&&item.IsSourceArchive?EditorField.L("下载源码 ZIP","Download source ZIP"):EditorField.L("下载到本机","Download file");
       if(directoryCancelDownloadBtn!=null){
         directoryCancelDownloadBtn.Visibility=dlActive&&!directoryInstalling?Visibility.Visible:Visibility.Collapsed;
         directoryCancelDownloadBtn.IsEnabled=dlActive&&!directoryDownloadCts.IsCancellationRequested;
       }
       if(directoryOpenDownloadsBtn!=null){
         string dlDir=Path.Combine(game.Root,"larp-downloads");
         directoryOpenDownloadsBtn.IsEnabled=Directory.Exists(dlDir);
       }
       if(directoryProgress!=null){
         directoryProgress.Visibility=dlActive?Visibility.Visible:Visibility.Collapsed;
         directoryProgress.IsIndeterminate=directoryDownloadIndeterminate||directoryInstalling;
         directoryProgress.Value=Math.Min(1,directoryDownloadFraction);
       }
       if(directoryDownloadStatus!=null){
         directoryDownloadStatus.Text=directoryDownloadMessage;
         directoryDownloadStatus.Foreground=Brush(directoryDownloadError?"Error":"Muted");
         directoryDownloadStatus.Visibility=String.IsNullOrEmpty(directoryDownloadMessage)?Visibility.Collapsed:Visibility.Visible;
       }
     }
     directorySummary.Text=snap==null?(checkingReleases?UiText.T("正在核对官方发布与标签…"):UiText.T("最新稳定版：未确认")):
       (online?UiText.T("官方最新稳定版："):UiText.T("上次查询的稳定版："))+(snap.Latest==null?UiText.T("未指定"):snap.Latest.Tag);
     if(snap!=null){var preview=snap.Rows.Where(x=>x.Preview&&x.Nvidia&&InventoryCatalog.Core(x.Tag)!=null).OrderByDescending(x=>x.Tag,InventoryCatalog.ReleaseOrder).FirstOrDefault();if(preview!=null)directorySummary.Text+=UiText.T("  ·  Windows NVIDIA 预发布：")+preview.Tag;}
     directoryCompare.Text=snap==null?UiText.T("不需要先识别本机版本也能查询。"):(online?"":UiText.T("按上次结果对照：")) + snap.Compare(manualCompare?referenceTag:RuntimeUpdate.KnownVersion(installedFingerprint),manualCompare);
     directoryInfo.Text=(snap!=null&&directoryFresh&&!DirectoryCurrent()?UiText.T("上次结果已超过 15 分钟，请重新确认。"):directoryNotice)+(snap==null?"":"  ·  "+snap.CheckedAt.ToString("yyyy-MM-dd HH:mm zzz",CultureInfo.InvariantCulture)+"  ·  "+snap.Rows.Length+UiText.T(" 个版本（发布 ")+snap.Rows.Count(x=>!x.TagOnly)+UiText.T("，仅标签 ")+snap.Rows.Count(x=>x.TagOnly)+"）");
     directoryDetail.Text=row==null?UiText.T("没有匹配的目录项。"):row.Tag+" · "+row.Channel+" · "+row.Platforms+(row.Published==""?"":" · "+row.Published+" UTC")+(row.TagOnly?EditorField.L(" · 可直接下载源码 ZIP"," · Source ZIP downloadable"):row.Downloads!=null&&row.Downloads.Any(d=>d.IsWindowsRuntime)?EditorField.L(" · 支持直接下载或安装切换"," · Download or install directly"):EditorField.L(" · 支持直接下载"," · Direct download available"));
   }

   private void OpenDirectoryDownloads(){
     string dlDir=Path.Combine(game.Root,"larp-downloads");
     if(!String.IsNullOrEmpty(lastDirectoryDownloadPath)&&File.Exists(lastDirectoryDownloadPath)){
       Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+lastDirectoryDownloadPath+"\""){UseShellExecute=true});
       return;
     }
     Open(dlDir,true);
   }

   private async void DownloadDirectorySelected(bool install){
     if(updating||checkingReleases||directoryDownloadCts!=null||directoryAssetPicker==null)return;
     var item=directoryAssetPicker.SelectedItem as DirectoryDownloadItem;
     if(item==null)return;
     if(install){
       if(!item.IsWindowsRuntime)return;
       try{RequireIdle();}
       catch(Exception e){Say(e.Message,true);return;}
       string verifyNote=item.Hash.Length==64
         ?EditorField.L("下载后将核对官方 SHA-256 摘要。","Official SHA-256 checksum will be verified after download.")
         :EditorField.L("此版本未附带官方 SHA-256，安装前仍会校验 Windows x64 Larp 运行程序特征。","No official SHA-256 digest was published; the Windows x64 Larp executable signature will still be verified.");
       bool includesStockScript = item.VerifiedPackage != null;
       string replacement = includesStockScript
         ? EditorField.L("\n会成套切换运行库与配套启动脚本，并保留 options.ini 和存档。可通过「恢复上一版」回退。",
           "\nThe runtime and its matching script switch together. Options and saves are kept. Use Restore previous to roll back.")
         : EditorField.L("\n保留现有启动脚本、options.ini 和存档。可通过「恢复上一版」回退。",
           "\nExisting launch scripts, options.ini, and saves are kept. Use Restore previous to roll back.");
       string confirm=EditorField.L("要从 larpcity/larp 下载 ","Download ")+item.Name+EditorField.L(" 并切换当前运行库吗？\n\n"," from larpcity/larp and switch the runtime?\n\n")+verifyNote+replacement;
       if(MessageBox.Show(this,confirm,UiText.T("确认切换运行库"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
     }
     string expected=installedFingerprint;
     var token=new CancellationTokenSource();
     directoryDownloadCts=token;
     directoryInstalling=false;
     directoryDownloadFraction=0;
     directoryDownloadIndeterminate=item.IsSourceArchive||item.Size<=0;
     directoryDownloadError=false;
     directoryDownloadMessage=(item.IsSourceArchive?EditorField.L("正在下载源码归档 ","Downloading source archive "):EditorField.L("正在下载 ","Downloading "))+item.SaveName+"…";
     updating=true;
     UpdateControls();
     var progress=new Progress<long>(bytes=>{
       if(directoryDownloadCts!=token||directoryInstalling)return;
       if(!item.IsSourceArchive&&item.Size>0){
         directoryDownloadFraction=(double)bytes/item.Size;
         directoryDownloadMessage=EditorField.L("正在下载 ","Downloading ")+item.SaveName+"  "+(directoryDownloadFraction*100).ToString("0",CultureInfo.InvariantCulture)+"%  ("+LocalFiles.Size(bytes)+" / "+LocalFiles.Size(item.Size)+")";
       }else{
         directoryDownloadMessage=EditorField.L("正在下载源码归档 ","Downloading source archive ")+item.SaveName+"  ("+LocalFiles.Size(bytes)+")…";
       }
       UpdateDirectory();
     });
     try{
       string dlDir=Path.Combine(game.Root,"larp-downloads");
       var result=await Task.Run(()=>ReleaseCatalog.DownloadDirectoryItem(dlDir,item,progress,token.Token));
       token.Token.ThrowIfCancellationRequested();
       lastDirectoryDownloadPath=result.FilePath;
       if(!install){
         string badge=result.ReusedCache?EditorField.L("已存在且 SHA-256 一致","Already cached & SHA-256 verified")
           :result.VerifiedHash?EditorField.L("SHA-256 已校验","SHA-256 verified")
           :"SHA-256 "+result.SHA256.Substring(0,12);
         directoryDownloadMessage=EditorField.L("已下载到 larp-downloads\\","Downloaded to larp-downloads\\")+item.SaveName+"  ("+LocalFiles.Size(result.Bytes)+" · "+badge+")";
         Say(directoryDownloadMessage,false);
       }else{
         directoryInstalling=true;
         directoryDownloadIndeterminate=true;
         directoryDownloadMessage=EditorField.L("下载完成，正在校验并安装运行库…","Download finished. Verifying and installing runtime…");
         UpdateDirectory();
         RequireIdle();
         bool changed=await Task.Run(()=>{var update=RuntimeUpdate.Read(result.FilePath,item.VerifiedPackage);game.BackupCacheIfEnabled();return update.Install(game,expected);});
         ReadInstalledRuntime();
         if(changed&&detectedScript==ScriptKind.Enhanced&&installedFromPackage&&!builtInLanguage&&!File.Exists(game.RuntimePath(true)))runtime.SelectedIndex=1;
         availableUpdate=null;
         directoryDownloadMessage=changed?RuntimeUpdatedStatus():item.Tag+UiText.T(" 和配套文件已安装。");
         Say(directoryDownloadMessage,false);
       }
     }catch(OperationCanceledException){
       directoryDownloadMessage=UiText.T("下载已取消。");
     }catch(Exception e){
       directoryDownloadError=true;
       directoryDownloadMessage=e is System.Net.WebException?UiText.T("官方下载连接中断。可重试或导入本地 ZIP。"):e.Message;
     }finally{
       directoryDownloadCts=null;
       directoryInstalling=false;
       directoryDownloadIndeterminate=false;
       updating=false;
       token.Dispose();
       UpdateControls();
     }
   }

   private async void CheckOfficialReleases(){
     await RefreshOfficialReleases();
   }

   private async Task RefreshOfficialReleases(){
     if(checkingReleases||updating)return;checkingReleases=checkedReleases=true;directoryFresh=false;directoryNotice=UiText.T("正在从 GitHub 官方读取全部分页…");var ct=new CancellationTokenSource();ct.CancelAfter(60000);directoryCheck=ct;UpdateDirectory();RefreshOfficialControls();
     try{
       var mock=fixtureMetadata;var snap=await Task.Run(()=>mock==null?InventoryCatalog.Fetch(ct.Token):InventoryCatalog.Load((k,p,t)=>{var arr=mock(k,p,t);return new InventoryPage(arr[0],arr.Length>1?arr[1]:null);},ct.Token));
       ct.Token.ThrowIfCancellationRequested();officialSnapshot=snap;directoryFresh=true;
       releases=snap.Rows.Where(x=>x.Install!=null).Select(x=>x.Install).OrderByDescending(x=>x.Number).ToArray();
       directoryNotice=UiText.T("已在线核对完整目录");releaseMessage="";releaseError=false;FillDirectory();FillReleaseList();
     }catch(OperationCanceledException){directoryNotice=UiText.T("查询已取消或超时；本次未确认官方最新版本。");}
     catch(Exception ex){directoryNotice=ct.IsCancellationRequested?UiText.T("查询已取消或超时；本次未确认官方最新版本。"):UiText.T("查询失败；本次未确认官方最新版本。")+(ex is System.IO.IOException?ex.Message:UiText.T("官方元数据格式或网络异常。"));}
     finally{checkingReleases=false;directoryCheck=null;ct.Dispose();UpdateDirectory();RefreshOfficialControls();}
   }
 }
}
