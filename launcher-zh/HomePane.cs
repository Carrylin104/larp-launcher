using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private const int HomeTab=6;
        private static readonly string[] HomeTier={"home-x-quality","home-x-performance","home-s-quality","home-s-performance"};
        private static readonly string[] HomeNames={"Series X","Series X","Series S","Series S"};
        private static readonly string[] HomeModes={UiText.T("画质模式"),UiText.T("性能模式"),UiText.T("画质模式"),UiText.T("性能模式")};
        private readonly Button[] homeCards=new Button[4];
        private readonly TextBlock[] homeValues=new TextBlock[4],homeCardState=new TextBlock[4];
        private TextBlock homeRec,homeRecHint,homeVersion;
        private HomeMachine homeMachine;private bool machineStarted;
        private Dictionary<string,string> homeDraft;private int homeTier=-1,homeSavedDevice;private bool homeSavedIntro;
        string HomePrefs{get{return Path.Combine(game.Root,".larp-launcher","home-choice.ini");}}
        bool OwnsDraft(){return homeDraft!=null&&pending.Count==homeDraft.Count&&pending.All(k=>homeDraft.ContainsKey(k.Key)&&homeDraft[k.Key]==k.Value);}
        void ApplyHomeCard(int which){

            if(which<0||which>3)return;
            RequireIdle(); if(updating||saveBusy||backingUpSave)throw new IOException(UiText.T("启动器正忙，请稍后套用。"));
            if(pending.Count>0&&!OwnsDraft())throw new IOException(UiText.T("画面页还有其他未保存修改，请先保存或重新读取。"));
            var onDisk=game.ReadGraphics();if(onDisk.SourcePath!=baseline.SourcePath||onDisk.Original!=baseline.Original)throw new IOException(UiText.T("画面配置已变化，请在画面设置中重新读取后再选。"));
            var v=GraphicsPresets.Changes(HomeTier[which],baseline,options);
            pending.Clear();foreach(var p in v)pending.Add(p.Key,p.Value);homeDraft=new Dictionary<string,string>(v);homeTier=which;
            pickingHome=true;try{console.SelectedIndex=which<2?0:1;namedHome=which;}finally{pickingHome=false;}UpdateControls();
            Say(UiText.T("已选 ")+HomeNames[which]+" · "+HomeModes[which]+UiText.T("。启动方式已同步；")+v.Count+UiText.T(" 项画面改动待保存。"),false);
        }
        void LoadMachine(){var ui=Dispatcher;Task.Run((Func<HomeMachine>)HomeMachine.Read).ContinueWith(t=>{
            var result=t.Status==TaskStatus.RanToCompletion?t.Result:new HomeMachine();if(ui.HasShutdownStarted||ui.HasShutdownFinished)return;
            try{ui.BeginInvoke(new Action(delegate{homeMachine=result;if(tab==HomeTab)RefreshHomeState();}));}catch(InvalidOperationException){}
        });}
        // Only bare labels need a local reading plate when the undimmed picture is exposed.
        // A fresh/no-picture homepage keeps the original branding and all original measurements.
        TextBlock HomeInkPlate(TextBlock label){
            if(EffectiveStrength>0){
                label.Background=Brush("Surface");label.Padding=new Thickness(5,1,5,1);
                label.HorizontalAlignment=HorizontalAlignment.Left;
            }
            return label;
        }

        private TextBlock HomeText(string value,int size,string color,bool strong=false){
            var t=Text(value,size,color,strong);t.TextWrapping=TextWrapping.Wrap;t.VerticalAlignment=VerticalAlignment.Center;return t;
        }
        private UIElement HomePane(){
            var body=new StackPanel{Margin=new Thickness(0,0,7,0)};
            var machine=new StackPanel();var head=new DockPanel();var local=HomeText(UiText.T("本机检测 · 不联网"),12,"Muted");DockPanel.SetDock(local,Dock.Right);head.Children.Add(local);head.Children.Add(HomeText(UiText.T("你的机器"),17,"Text",true));machine.Children.Add(head);
            var facts=new Grid{Margin=new Thickness(0,9,0,1)};facts.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(64)});facts.ColumnDefinitions.Add(new ColumnDefinition());string[] labels={UiText.T("显卡"),UiText.T("处理器"),UiText.T("内存"),UiText.T("显示")};
            for(int i=0;i<4;i++){facts.RowDefinitions.Add(Row(false));var label=HomeText(labels[i],13,"Muted");label.Margin=new Thickness(0,2,0,3);Add(facts,label,i);homeValues[i]=HomeText(UiText.T("检测中…"),14,"Text",true);homeValues[i].Margin=new Thickness(0,2,0,3);Add(facts,homeValues[i],i,1);}
            machine.Children.Add(facts);homeVersion=HomeText("",12,"Muted");homeVersion.Margin=new Thickness(0,6,0,0);machine.Children.Add(homeVersion);
            body.Children.Add(Card(machine,new Thickness(15,12,15,12),new Thickness(0,0,0,9)));
            var presets=new StackPanel();presets.Children.Add(HomeText(UiText.T("主机预设"),17,"Text",true));
            homeRec=HomeText("",14,"AccentInk",true);homeRec.Margin=new Thickness(0,7,0,2);presets.Children.Add(homeRec);
            homeRecHint=HomeText("",12,"Muted");presets.Children.Add(homeRecHint);
            var cards=new UniformGrid{Columns=2,Margin=new Thickness(0,10,-7,0)};cards.SizeChanged+=delegate{int cols=cards.ActualWidth<390?1:2;if(cards.Columns!=cols)cards.Columns=cols;};
            for(int i=0;i<4;i++){int idx=i;var b=Button("",delegate{ApplyHomeCard(idx);});
                homeCards[i]=b;b.Padding=new Thickness(10,8,10,8);b.Margin=new Thickness(0,0,7,7);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var tile=new StackPanel();var title=new DockPanel();homeCardState[i]=HomeText("",11,"AccentInk",true);homeCardState[i].Margin=new Thickness(3,0,0,0);DockPanel.SetDock(homeCardState[i],Dock.Right);title.Children.Add(homeCardState[i]);title.Children.Add(HomeText(HomeNames[i]+" · "+HomeModes[i],14,"Text",true));tile.Children.Add(title);
                var sub=HomeText(HomeCopy[i],12,"Muted");sub.Margin=new Thickness(0,3,0,0);tile.Children.Add(sub);
                b.Content=tile;b.ToolTip=HomeCopy[i]+(i<2?UiText.T("；默认流送预算本次用 3000 MB。"):UiText.T("；保留原流送预算。"));AutomationProperties.SetName(b,HomeNames[i]+" · "+HomeModes[i]);AutomationProperties.SetHelpText(b,(string)b.ToolTip);cards.Children.Add(b);}
            presets.Children.Add(cards);presets.Children.Add(HomeText(UiText.T("按 5070 12 GB / 32 GB 留显存余量。上面的两种比例按现有超分路线择一生效；不会改显示分辨率、帧率上限、插帧或超分后端。"),12,"Muted"));
            var budget=HomeText(UiText.T("X：流送预算为默认时本次用 3000 MB；S：沿用原值。你填过的预算始终优先。保存后下次启动明确指定 X 或 S，不改 F10 的选择。"),12,"Muted");budget.Margin=new Thickness(0,4,0,5);presets.Children.Add(budget);
            disableHomeStart=Button(UiText.T("取消预设启动参数"),ClearNamedHome);disableHomeStart.HorizontalAlignment=HorizontalAlignment.Left;disableHomeStart.ToolTip=UiText.T("保留已保存画面；恢复原启动脚本的主机与预算行为。");presets.Children.Add(disableHomeStart);
            body.Children.Add(Card(presets,new Thickness(15,12,15,12),new Thickness(0,0,0,5)));
            if(!machineStarted){machineStarted=true;LoadMachine();}return Scroll(body);
        }
        private bool HomeSessionDirty(){return namedHome!=savedNamedHome||console.SelectedIndex!=homeSavedDevice||(intro.IsChecked==true)!=homeSavedIntro;}
        private void RefreshHomeState(){
            if(tab!=HomeTab||homeVersion==null)return;var m=homeMachine;int suggest=m==null?-1:m.Suggest();string[] vals=m==null?new[]{UiText.T("检测中…"),UiText.T("检测中…"),UiText.T("检测中…"),UiText.T("检测中…")}:new[]{m.Gpu,m.Cpu,m.Ram,m.Screen};
            for(int i=0;i<4;i++)homeValues[i].Text=vals[i];
            homeVersion.Text=verifiedRuntimeTag!=null?UiText.T("运行库：")+verifiedRuntimeTag:installedFingerprint==null?UiText.T("运行库：未检测到"):UiText.T("运行库：版本未核验");
            homeRec.Text=suggest<0?(m==null?UiText.T("正在读取硬件信息…"):UiText.T("暂不推荐档位")):UiText.T("建议先试：")+HomeNames[suggest]+" · "+HomeModes[suggest];
            homeRecHint.Text=suggest<0?UiText.T("硬件信息不足时不猜测，你仍可手动选档。"):UiText.T("根据当前显示分辨率")+(m!=null&&m.Vram>0?UiText.T("和显存"):"")+UiText.T("给出的起点，不是实测帧率。");
            int active=homeTier>=0&&OwnsDraft()?homeTier:-1;if(active<0&&namedHome>=0&&pending.Count==0&&GraphicsPresets.Matches(HomeTier[namedHome],baseline))active=namedHome;
            if(disableHomeStart!=null)disableHomeStart.IsEnabled=namedHome>=0&&!busy&&!updating&&!saveBusy&&!backingUpSave;
            bool allowed=!busy&&!updating&&!saveBusy&&!backingUpSave&&(pending.Count==0||OwnsDraft());
            for(int i=0;i<4;i++){var b=homeCards[i];bool chosen=active==i&&(i<2?0:1)==console.SelectedIndex;
                b.IsEnabled=allowed;b.Background=Brush(chosen?"AccentWash":"Input");b.BorderBrush=Brush(chosen?"AccentInk":"ControlBorder");b.BorderThickness=new Thickness(1,1,1,chosen?3:1);
                homeCardState[i].Text=chosen?UiText.T("已选"):namedHome==i?UiText.T("启动参数启用"):suggest==i?UiText.T("推荐"):"";AutomationProperties.SetItemStatus(b,homeCardState[i].Text);}
            save.IsEnabled=!busy&&!updating&&!saveBusy&&!backingUpSave&&(pending.Count>0||HomeSessionDirty());
            if(pending.Count==0&&HomeSessionDirty())changesText.Text=UiText.T("启动偏好尚未保存");
        }
    }
}