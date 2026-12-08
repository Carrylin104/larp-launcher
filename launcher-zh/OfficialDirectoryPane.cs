using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
namespace LarpLauncher {
 internal sealed partial class LauncherWindow {
   private InventorySnapshot officialSnapshot;
   private CancellationTokenSource directoryCheck;
   private bool directoryFresh,manualCompare;
   private string referenceTag, selectedTag, directoryNotice=UiText.T("尚未在线查询；不把离线版本号当作最新。");
   private int directoryFilterIndex;
   private TextBlock directorySummary,directoryCompare,directoryDetail,directoryInfo;
   private ComboBox directoryFilter;
   private ListBox directoryList;
   private Button directoryManual,directoryAuto,directoryCancel;
   private Func<string,int,CancellationToken,string[]> fixtureMetadata=null; // in-memory seam; never loaded from disk, arguments, environment or links
   private UIElement DirectoryPane(){
     var p=new StackPanel();p.Children.Add(Text(UiText.T("LarpCity 官方版本"),17,"Text",true));
     var source=Text(UiText.T("仅查询 larpcity/larp 运行库。包含官方发布、预发布和只保留源码的标签；不包含启动器自身或其他分支项目。"),12,"Muted");source.TextWrapping=TextWrapping.Wrap;p.Children.Add(source);
     directorySummary=DirectoryLine(15,true);p.Children.Add(directorySummary);directoryCompare=DirectoryLine(13,false);p.Children.Add(directoryCompare);
     var tools=new WrapPanel{Margin=new Thickness(0,7,0,4)};refreshOfficial=Button(UiText.T("检查官方更新"),CheckOfficialReleases,"Primary");directoryCancel=Button(UiText.T("取消查询"),delegate{if(directoryCheck!=null)directoryCheck.Cancel();});tools.Children.Add(refreshOfficial);tools.Children.Add(directoryCancel);p.Children.Add(tools);
     directoryInfo=DirectoryLine(12,false);p.Children.Add(directoryInfo);
     directoryFilter=new ComboBox{ItemsSource=new[]{UiText.T("全部版本"),UiText.T("正式发布"),UiText.T("预发布 / RC"),UiText.T("仅源码标签"),UiText.T("含 Windows NVIDIA 包")},SelectedIndex=directoryFilterIndex,Margin=new Thickness(0,8,0,4),HorizontalAlignment=HorizontalAlignment.Left,MinWidth=172};AutomationProperties.SetName(directoryFilter,UiText.T("筛选 LarpCity 官方目录"));p.Children.Add(directoryFilter);
     directoryList=new ListBox{MinHeight=70,MaxHeight=148};directoryList.SetResourceReference(Control.BackgroundProperty,"Input");directoryList.SetResourceReference(Control.ForegroundProperty,"Text");AutomationProperties.SetName(directoryList,UiText.T("官方版本目录"));p.Children.Add(directoryList);
     directoryDetail=DirectoryLine(12,false);p.Children.Add(directoryDetail);
     var cm=new WrapPanel{Margin=new Thickness(0,5,0,0)};directoryManual=Button(UiText.T("用选中版本作对照"),delegate{var row=directoryList.SelectedItem as OfficialRow;if(row!=null){referenceTag=row.Tag;manualCompare=true;UpdateDirectory();}});directoryAuto=Button(UiText.T("按本机检测"),delegate{manualCompare=false;UpdateDirectory();});cm.Children.Add(directoryManual);cm.Children.Add(directoryAuto);p.Children.Add(cm);
     directoryFilter.SelectionChanged+=delegate{directoryFilterIndex=directoryFilter.SelectedIndex;FillDirectory();};directoryList.SelectionChanged+=delegate{var row=directoryList.SelectedItem as OfficialRow;if(row!=null)selectedTag=row.Tag;UpdateDirectory();};
     FillDirectory();return Card(p,new Thickness(16),new Thickness(0,0,7,12));
   }
   private TextBlock DirectoryLine(int size,bool strong){var b=Text("",size,strong?"AccentInk":"Muted",strong);b.TextWrapping=TextWrapping.Wrap;b.Margin=new Thickness(0,5,0,0);return b;}
   private void FillDirectory(){
     if(directoryList==null)return;var wanted=selectedTag;
     var entries=officialSnapshot==null?new OfficialRow[0]:officialSnapshot.Rows.Where(x=>directoryFilterIndex==0||(directoryFilterIndex==1&&!x.TagOnly&&!x.Preview)||(directoryFilterIndex==2&&x.Preview)||(directoryFilterIndex==3&&x.TagOnly)||(directoryFilterIndex==4&&x.Nvidia)).ToArray();
     directoryList.ItemsSource=entries;directoryList.SelectedItem=entries.FirstOrDefault(x=>x.Tag==wanted)??entries.FirstOrDefault(x=>x==officialSnapshot.Latest)??entries.FirstOrDefault();
     UpdateDirectory();
   }
   private bool DirectoryCurrent(){return directoryFresh&&officialSnapshot!=null&&DateTimeOffset.UtcNow-officialSnapshot.CheckedAt.ToUniversalTime()<=TimeSpan.FromMinutes(15);}
   private void UpdateDirectory(){
     if(directoryInfo==null||directoryList==null||directoryManual==null||directoryAuto==null)return;
     var snap=officialSnapshot;var row=directoryList.SelectedItem as OfficialRow;bool online=DirectoryCurrent()&&!checkingReleases;
     refreshOfficial.IsEnabled=!checkingReleases&&!updating;directoryCancel.Visibility=checkingReleases?Visibility.Visible:Visibility.Collapsed;
     directoryManual.IsEnabled=row!=null;directoryAuto.IsEnabled=manualCompare;
     directorySummary.Text=snap==null?(checkingReleases?UiText.T("正在核对官方发布与标签…"):UiText.T("最新稳定版：未确认")):
       (online?UiText.T("官方最新稳定版："):UiText.T("上次查询的稳定版："))+(snap.Latest==null?UiText.T("未指定"):snap.Latest.Tag);
     if(snap!=null){var preview=snap.Rows.Where(x=>x.Preview&&x.Nvidia&&InventoryCatalog.Core(x.Tag)!=null).OrderByDescending(x=>x.Tag,InventoryCatalog.ReleaseOrder).FirstOrDefault();if(preview!=null)directorySummary.Text+=UiText.T("  ·  Windows NVIDIA 预发布：")+preview.Tag;}
     directoryCompare.Text=snap==null?UiText.T("不需要先识别本机版本也能查询。"):(online?"":UiText.T("按上次结果对照：")) + snap.Compare(manualCompare?referenceTag:RuntimeUpdate.KnownVersion(installedFingerprint),manualCompare);
     directoryInfo.Text=(snap!=null&&directoryFresh&&!DirectoryCurrent()?UiText.T("上次结果已超过 15 分钟，请重新确认。"):directoryNotice)+(snap==null?"":"  ·  "+snap.CheckedAt.ToString("yyyy-MM-dd HH:mm zzz",CultureInfo.InvariantCulture)+"  ·  "+snap.Rows.Length+UiText.T(" 个版本（发布 ")+snap.Rows.Count(x=>!x.TagOnly)+UiText.T("，仅标签 ")+snap.Rows.Count(x=>x.TagOnly)+"）");
     directoryDetail.Text=row==null?UiText.T("没有匹配的目录项。"):row.Tag+" · "+row.Channel+" · "+row.Platforms+(row.Published==""?"":" · "+row.Published+" UTC")+(row.Install!=null?UiText.T(" · 支持在下方手动安装"):row.TagOnly?"":UiText.T(" · 仅供查看"));
   }
   private async void CheckOfficialReleases(){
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