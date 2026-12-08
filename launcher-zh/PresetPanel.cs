using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace LarpLauncher
{
    internal sealed partial class LauncherWindow
    {
        private Button[] tierButtons;
        private TextBlock tierStatus,tierNotice;
        private StackPanel tierDetails;
        private Button tierDisclosure;
        private bool showTierValues;
        private static readonly string[] TierShort={UiText.T("节省资源"),UiText.T("兼顾清晰度"),UiText.T("细节优先"),UiText.T("负载最高")};
        private UIElement PresetPane()
        {
            var block=new StackPanel();
            var title=new DockPanel{LastChildFill=true};
            tierStatus=Text("",12,"AccentInk",true);tierStatus.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(tierStatus,Dock.Right);title.Children.Add(tierStatus);
            title.Children.Add(Text(UiText.T("画面预设"),17,"Text",true));block.Children.Add(title);
            var selector=new UniformGrid{Columns=4,Rows=1,Margin=new Thickness(0,9,0,8)};
            tierButtons=new Button[GraphicsPresets.Ids.Length];
            for(int i=0;i<GraphicsPresets.Ids.Length;i++){
                string id=GraphicsPresets.Ids[i];var b=Button("",delegate{ApplyTier(id);});
                b.Margin=new Thickness(0,0,i==3?0:6,0);b.Padding=new Thickness(4,5,4,5);
                var labels=new StackPanel();var name=Text(GraphicsPresets.Names[i],14,"Text",true);
                name.HorizontalAlignment=HorizontalAlignment.Center;var desc=Text(TierShort[i],11,"Muted");
                desc.HorizontalAlignment=HorizontalAlignment.Center;
                labels.Children.Add(name);labels.Children.Add(desc);b.Content=labels;
                AutomationProperties.SetName(b,UiText.T("应用")+GraphicsPresets.Names[i]+UiText.T("画面预设"));
                AutomationProperties.SetHelpText(b,GraphicsPresets.Hints[i]+UiText.T("。点击立即保存，下次启动游戏读取。"));
                b.ToolTip=GraphicsPresets.Hints[i];
                tierButtons[i]=b;selector.Children.Add(b);
            }
            block.Children.Add(selector);
            tierNotice=Text("",12,"Muted");tierNotice.TextWrapping=TextWrapping.Wrap;
            tierNotice.Margin=new Thickness(0,0,0,6);block.Children.Add(tierNotice);
            var actions=new WrapPanel();
            tierDisclosure=Button(UiText.T("查看各档参数"),delegate{showTierValues=!showTierValues;RefreshTierDisclosure();});
            tierDisclosure.MinHeight=28;tierDisclosure.Padding=new Thickness(9,3,9,3);tierDisclosure.Margin=new Thickness(0,0,6,0);
            actions.Children.Add(tierDisclosure);
            var undo=Button(UiText.T("撤销上次画面保存"),UndoGraphicsAction);undo.MinHeight=28;undo.Padding=new Thickness(9,3,9,3);
            undo.ToolTip=UiText.T("恢复当前档案上一次保存前的画面设置。不会改动游戏存档。");actions.Children.Add(undo);block.Children.Add(actions);
            tierDetails=new StackPanel{Margin=new Thickness(0,7,0,0)};
            for(int i=0;i<GraphicsPresets.Ids.Length;i++){
                var line=Text(GraphicsPresets.Names[i]+"："+GraphicsPresets.Hints[i],12,"Muted");
                line.Margin=new Thickness(0,2,0,0);line.TextWrapping=TextWrapping.Wrap;tierDetails.Children.Add(line);
            }
            block.Children.Add(tierDetails);RefreshTierDisclosure();
            return Card(block,new Thickness(14,10,14,12),new Thickness(0,0,7,11));
        }
        private void RefreshTierDisclosure(){
            if(tierDetails==null||tierDisclosure==null)return;tierDetails.Visibility=showTierValues?Visibility.Visible:Visibility.Collapsed;
            tierDisclosure.Content=showTierValues?UiText.T("收起参数"):UiText.T("查看各档参数");
            AutomationProperties.SetItemStatus(tierDisclosure,showTierValues?UiText.T("已展开"):UiText.T("已收起"));
        }
        private string TierBlocked(){
            if(busy)return UiText.T("游戏正在运行或加载。请关闭游戏后再应用画面预设。");
            if(updating||saveBusy||backingUpSave)return UiText.T("当前有更新或存档操作，请等它结束后再应用预设。");
            if(pending.Count!=0)return UiText.T("有未保存的画面修改。请先点“保存设置”，或用“重新读取”放弃草稿，再选预设。");
            return null;
        }
        private void RefreshTierState(){
            if(tab!=0||tierButtons==null||tierNotice==null||tierStatus==null)return;
            string current=GraphicsPresets.Match(baseline);int pick=Array.IndexOf(GraphicsPresets.Ids,current);
            string reason=TierBlocked();
            tierStatus.Text=(pending.Count==0?UiText.T("当前："):UiText.T("已保存："))+(pick<0?UiText.T("自定义"):GraphicsPresets.Names[pick]);
            AutomationProperties.SetName(tierStatus,tierStatus.Text);
            for(int i=0;i<tierButtons.Length;i++){
                var b=tierButtons[i];if(b==null)continue;
                bool chosen=i==pick;b.Background=Brush(chosen?"AccentWash":"Input");
                b.BorderBrush=Brush(chosen?"AccentInk":"ControlBorder");
                b.BorderThickness=new Thickness(1,1,1,chosen?3:1);b.IsEnabled=reason==null;
                AutomationProperties.SetItemStatus(b,chosen?UiText.T("与已保存的配置匹配"):"");
            }
            tierNotice.Text=reason??UiText.T("点击立即保存，下次启动游戏时读取。不改输出分辨率、帧率上限或超分技术；极致档负载较高。");
            tierNotice.Foreground=Brush(reason==null?"Muted":"AccentInk");
        }
        private void ApplyTier(string id){
            string reason=TierBlocked();if(reason!=null)throw new IOException(reason);
            RequireIdle();
            int index=Array.IndexOf(GraphicsPresets.Ids,id);
            if(index<0)throw new InvalidDataException(UiText.T("未知画面预设，未写入。"));
            int count=GraphicsPresets.Apply(game,id,baseline,options);
            baseline=game.ReadGraphics();
            SelectTab(tab);UpdateControls();
            Say(count==0?UiText.T("当前配置已经是“")+GraphicsPresets.Names[index]+UiText.T("”，没有重复保存。"):
                UiText.T("已应用“")+GraphicsPresets.Names[index]+"”（"+count+UiText.T(" 项变动），下次启动游戏读取。可撤销上次画面保存。"),false);
        }
    }
}
