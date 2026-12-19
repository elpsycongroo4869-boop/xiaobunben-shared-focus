using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;

internal sealed partial class TunnelWindow:Window {
    readonly Grid root;
    readonly Stopwatch clock=Stopwatch.StartNew();
    T Ui<T>(string name) where T:class { return (T)root.FindName(name); }
    Button Btn(string name){return Ui<Button>(name);}
    void Text(string name,string text){var t=Ui<TextBlock>(name);if(t.Text!=text)t.Text=text;}
    void ShowPart(string name,bool flag){Ui<FrameworkElement>(name).Visibility=flag?Visibility.Visible:Visibility.Collapsed;}
    static SolidColorBrush Ink(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
    void On(string name,Action action){Btn(name).Click+=(s,e)=>action();}
    string page="Home",previous="Home",rowKey="",heroKey="",stepsKey="";
    string action="",note="",diagnosis="",bootTitle="尚未连接",bootDetail="请完成本机连接设置。";
    long noteUntil,copiedUntil;
    bool alert;
    Action yes;
    void Inform(string message,int seconds=6){
        note=message;noteUntil=clock.ElapsedMilliseconds+seconds*1000;nextRender=0;
        Text("Note",note);Text("Tip",note);
    }
    void ShowState(string a,string b,bool issue=false){
        bootTitle=a;bootDetail=b;alert=issue;
        if(issue){diagnosis=b;Inform(b,12);}
        Render();
    }
    void Go(string dest){
        ++selectVersion;ResetScrollPick();picking=null;pendingDrop=null;
        if(dest!="Pick")candidate=null;
        if(dest!="Confirm")yes=null;
        if(page=="Settings"&&dest!="Settings")key.Clear();
        page=dest;noteUntil=copiedUntil=0;
        bool main=dest=="Home";
        ShowPart("Home",main);ShowPart("Sub",!main);
        foreach(string name in new[]{"Pair","Settings","Pick","Confirm"})ShowPart(name,name==dest);
        if(!main)Text("PageTitle",dest=="Pair"?"添加对话":dest=="Settings"?"连接与设置":dest=="Pick"?"选择对应的对话":"确认操作");
        if(dest=="Pair"){Btn("Copy").Content="复制配对码";queryAt=0;}
        Fade(Ui<Grid>(main?"Home":"Sub"));Render();
    }
    void Ask(string question,string positive,Action accept){
        previous=page;yes=accept;Text("Question",question);Btn("Yes").Content=positive;Go("Confirm");
    }
    void Back(){Go(page=="Confirm"?previous:"Home");}
    void Plugins(){
        try{Process.Start(new ProcessStartInfo("https://chatgpt.com/plugins"){UseShellExecute=true});}
        catch{Inform("请在浏览器打开 chatgpt.com/plugins。");}
    }
    void Fade(UIElement element){
        if(SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast)
            element.BeginAnimation(OpacityProperty,new DoubleAnimation(.92,1,TimeSpan.FromMilliseconds(115)){FillBehavior=FillBehavior.Stop});
    }
    internal TunnelWindow(){
        Title="小笨笨同频 V0.56";WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Width=512;Height=684;
        double scale=Math.Min(1,Math.Min((SystemParameters.WorkArea.Height-16)/Height,(SystemParameters.WorkArea.Width-12)/Width));
        Height*=scale;Width*=scale;MinWidth=Width*.84;MinHeight=Height*.84;
        ResizeMode=ResizeMode.CanResize;WindowStyle=WindowStyle.None;
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(5),UseAeroCaptionButtons=false});
        Background=Ink("#F7F8FA");
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("Shell.xaml"))root=(Grid)XamlReader.Load(s);
        using(var ico=Assembly.GetExecutingAssembly().GetManifestResourceStream("Focus.ico"))
            if(ico!=null)Icon=System.Windows.Media.Imaging.BitmapFrame.Create(ico,System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
        Content=new Viewbox{Child=root,Stretch=Stretch.Uniform};
        Ui<Grid>("Bar").MouseLeftButtonDown+=(s,e)=>{if(e.ButtonState==MouseButtonState.Pressed)DragMove();};
        id=Ui<PasswordBox>("ID");key=Ui<PasswordBox>("Key");remember=Ui<CheckBox>("Remember");
        On("Prefs",()=>Go(page=="Settings"?"Home":"Settings"));On("Back",Back);
        On("Exit",Close);On("Min",()=>WindowState=WindowState.Minimized);
        On("Power",()=>{if(requestedConnection)Shutdown();else StartSaved();});
        On("Save",Begin);On("Reset",Forget);On("Retry",Restart);
        On("CopyWake",()=>CopyWake(Clipboard.SetText));On("Copy",CopyPair);On("Plugin",Plugins);On("Upgrade",Plugins);On("Add",()=>Go("Pair"));
        On("No",Back);On("Yes",()=>{var handler=yes;Go(previous);if(handler!=null)handler();});
        On("MainAction",()=>{if(action=="pick")Go("Pair");else if(action=="settings")Go("Settings");else if(action=="start")StartSaved();});
        PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape){if(picking!=null||scrollPick!=null)CancelPick();else if(page!="Home")Back();e.Handled=true;}};
    }
    internal void Start(){
        InitVault();StartFocus();
        if(saved)Begin();else {Go("Settings");if(diagnosis!="")Inform(diagnosis,20);}
    }
    void CopyPair(){
        if(!online||status==null||status.blocked)return;
        try{
            Clipboard.SetText(status.pin);
            copiedUntil=clock.ElapsedMilliseconds+12000;Btn("Copy").Content="已复制   ·   粘贴到同频卡片";
        }catch{Inform("剪贴板忙，请稍后点一次复制。");}
    }
    internal const string WakePrompt="打开「小笨笨同频」，同步当前对话。";
    void CopyWake(Action<string> write){
        try{
            write(WakePrompt);
            Inform("已复制唤醒语。先在网页版选好同频 App，再粘贴并发送。");
        }catch{Inform("剪贴板暂时不可用。在网页版选择同频 App 后可手动发送："+WakePrompt);}
    }
    void Hero(string title,string sub,int mode){
        Text("Headline",title);Text("Subhead",sub);
        if(heroKey==mode.ToString())return;
        heroKey=mode.ToString();
        Ui<Border>("StatusRule").Background=Ink(mode==2?"#174EA6":mode==3?"#932B32":mode==1?"#667E9F":"#738194");
    }
    void Steps(int n){
        if(stepsKey==n.ToString())return;stepsKey=n.ToString();
        var panel=Ui<StackPanel>("Steps");panel.Children.Clear();int i=0;
        foreach(string item in new[]{"连接","配对","绑定","读数","回执"}){
            var tone=Ink(i<n?"#174EA6":"#515D6C");
            if(i>0)panel.Children.Add(new Border{Width=22,Height=1,Background=Ink("#D7DFE8"),Margin=new Thickness(9,0,9,0)});
            panel.Children.Add(new TextBlock{Text=i<n?"\uE73E":"\uEA3A",VerticalAlignment=VerticalAlignment.Center,
                FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),FontSize=12,Foreground=tone});
            panel.Children.Add(new TextBlock{Text=item,Margin=new Thickness(5,0,0,0),FontSize=13,Foreground=tone});
            i++;
        }
    }
    void Readout(Binding b,bool live,int steps){
        bool present=b!=null&&b.last!=null;
        ShowPart("Numbers",present);ShowPart("Steps",!present);
        if(!present){Steps(steps);Text("Pos","—");Text("Len","—");return;}
        Text("Pos",b.last.position.ToString("0.###")+"%");Text("Len",b.last.length.ToString("0.###")+"%");
        Text("ReadAt",(live?"本机读数  ":"上次读数  ")+b.when.ToString("HH:mm:ss"));
        bool hasBounds=b.last.width.HasValue&&b.last.height.HasValue;
        Text("ReadRegion",hasBounds?(live?"区域约 ":"上次区域约 ")+b.last.width.Value+"×"+b.last.height.Value+"px":
            "区域尺寸未知");
        var thumb=Ui<Border>("Thumb");thumb.Width=Math.Max(4,144*b.last.length/100);
        Canvas.SetLeft(thumb,(144-thumb.Width)*b.last.position/100);
    }
    Button ActionButton(string text,Action action,bool accent=false){
        var btn=new Button{Content=text,VerticalAlignment=VerticalAlignment.Center,FontSize=13,
            Style=(Style)root.FindResource("Button"),Padding=new Thickness(11,5,11,5)};
        if(accent){btn.Background=Ink("#DFEAFE");btn.Foreground=Ink("#174EA6");}
        btn.Click+=(o,e)=>action();return btn;
    }
    static string WindowLabel(int slot){
        return "窗口 "+(slot>=1&&slot<=4?((char)('A'+slot-1)).ToString():slot.ToString("00"));
    }
    void Row(StackPanel list,Bridge.Card c,string label,bool select,int count=0){
        var grid=new Grid{Height=select||count<4?60:count==4?54:51};
        var edge=new Border{BorderThickness=new Thickness(0,0,0,1),BorderBrush=Ink("#E1E6ED"),Child=grid};
        list.Children.Add(edge);
        var stack=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        grid.Children.Add(stack);
        var sign=new TextBlock{FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),Text="\uE8F2",FontSize=17,
              Foreground=Ink(c.ready?"#334B6D":"#596575"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        stack.Children.Add(new Border{Width=34,Height=34,CornerRadius=new CornerRadius(9),Background=Ink(c.ready?"#E7EDF6":"#ECEFF4"),Child=sign});
        var names=new StackPanel{Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        names.Children.Add(new TextBlock{Text=WindowLabel(c.slot)+"  ·  卡片 "+c.slot.ToString("00"),FontWeight=FontWeights.SemiBold,FontSize=14.5});
        names.Children.Add(new TextBlock{Text=label,FontSize=12.5,Foreground=Ink("#4A5565"),Margin=new Thickness(0,2,0,0)});
        stack.Children.Add(names);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        grid.Children.Add(buttons);
        bool bound=bindings.ContainsKey(c.identity);
        if(select){
            buttons.Children.Add(ActionButton(bound?"更换窗口":"选择",()=>ConfirmPick(c),true));
        }else{
            if(bound)buttons.Children.Add(ActionButton("停止",()=>Detach(c.identity)));
            else {
                var bind=ActionButton("绑定窗口",()=>GuidePick(c),true);
                bind.IsEnabled=c.ready;buttons.Children.Add(bind);
            }
            var more=ActionButton("···",()=>Manage(c));more.Margin=new Thickness(4,0,0,0);more.FontWeight=FontWeights.Bold;
            more.ToolTip="管理对话 "+c.slot;System.Windows.Automation.AutomationProperties.SetName(more,(string)more.ToolTip);
            buttons.Children.Add(more);
        }
    }
    void Manage(Bridge.Card c){
        if(Find(c.identity)==null)return;
        candidate=null;Go("Pick");Text("PageTitle","对话 "+c.slot.ToString("00"));
        Text("Prompt",c.persistent?"此电脑已记住配对。停止窗口不会移除对话。":"此浏览器仅允许本次连接。");
        var list=Ui<StackPanel>("Choices");list.Children.Clear();
        list.Children.Add(ActionButton(bindings.ContainsKey(c.identity)?"重新选择窗口":"绑定窗口",()=>GuidePick(c),true));
        var rm=ActionButton("移除此对话的配对",()=>Ask("移除对话 "+c.slot+" 的授权并停止同步。其他对话不受影响。","移除配对",()=>RemoveCard(c)));
        rm.Foreground=Ink("#932B32");rm.Margin=new Thickness(0,12,0,0);list.Children.Add(rm);
    }
    void Render(){
        long now=clock.ElapsedMilliseconds;
        bool local=online&&status!=null;
        bool locked=shutting||stopping;
        string tip=now<noteUntil?note:"每个对话的标签或窗口只需绑定一次。切到未绑定或无法确认的页面会暂停。";
        var visible=cards.Concat(bindings.Values.Where(i=>Find(i.identity)==null)
            .Select(i=>new Bridge.Card{identity=i.identity,slot=i.slot,persistent=i.persistent})).OrderBy(i=>i.slot).ToArray();
        var b=active??lastShown;
        var c=b==null?null:Find(b.identity);
        bool sent=local&&active!=null&&c!=null&&c.ready&&c.active&&c.confirmed&&!c.problem&&active.last!=null&&!active.invalid
            &&posted&&pending==null&&writes.IsCompleted&&writes.Result==WriteOutcome.Sent&&status!=null&&status.lastOrder>=submitted;
        int n=cards.Count(it=>it.ready);
        string title=bootTitle,sub=bootDetail;
        int mode=alert?3:0;
        if(local&&!locked){
            mode=1;
            if(active!=null){
                string who=WindowLabel(active.slot);
                if(active.invalid){title="等待原滚动区";sub=active.problem;mode=3;}
                else if(c==null||!c.ready){title=who+" · 等待卡片";sub="绑定已保留。打开对应的原对话及卡片，恢复后自动继续。";}
                else if(c.problem||sendIssue){title="正在重试";sub=who+" · "+(sendIssue?"本机提交未确认":c.stage)+"。配对已保留。";mode=3;}
                else if(sent){title=who+" 正在同步";sub="最新阅读位置已获确认，可以直接聊天。";mode=2;}
                else if(!currentRead){title=who+" · 正在读取";sub="已绑定，正在获取此窗口的新读数。";}
                else {title=who+" · 等待确认";sub="本机已读到位置，尚未收到 ChatGPT 的确认。";}
            }else if(bindings.Count>0){
                title="已暂停 · 前台未确认";mode=0;
                sub="已保留 "+bindings.Count+" 个绑定。切回已经绑定的标签或窗口即可继续。";

            }
            else if(visible.Length==0){title="连接已就绪";sub="添加一个对话，让同频知道要跟随哪个窗口。";}
            else if(n==0){title="等待原对话";sub="已保留 "+cards.Length+" 个配对。回到原对话后，等待卡片恢复。";}
            else {title="选择聊天窗口";sub="已有 "+n+" 张卡片在线。请按卡片上的编号绑定窗口。";}
            if(status.notice=="wrong"||status.blocked||status.notice=="pair"||status.notice=="revoked")
                tip=status.blocked?"配对码已更换。请稍候再复制。":status.notice=="wrong"?"配对码不匹配或已用过，请重新复制。":"有卡片等待配对。请点「添加对话」。";
        }else if(online&&!locked){title=missingSince==0?"正在恢复对话":"正在恢复本机服务";sub="已连上 OpenAI，等待本机服务响应。";mode=1;}
        if(now<noteUntil)tip=note;
        Hero(title,sub,mode);
        Readout(b,currentRead&&active!=null&&!active.invalid,local?(visible.Length==0?1:bindings.Count>0?3:2):0);
        Text("Tip",tip);Text("Count",visible.Length==0?"":visible.Length.ToString());
        Text("LinkState",locked?"正在停止":local?"服务已连接":online?"等待本机服务":requestedConnection?"连接中":alert?"需要处理":"服务已关闭");
        var dot=Ui<System.Windows.Shapes.Ellipse>("Light");
        string hue=locked?"#6A7380":local?"#174EA6":alert?"#932B32":requestedConnection?"#B67C35":"#6A7380";
        if((string)dot.Tag!=hue){dot.Tag=hue;dot.Fill=Ink(hue);}
        bool has=visible.Length>0;
        ShowPart("Empty",!has);ShowPart("Add",has&&local);
        if(!has){
            action=local?"pick":(!saved&&lease==null)?"settings":"start";
            Text("EmptyText",local?"在网页版 ChatGPT 选择同频 App，再复制、粘贴并发送唤醒语。":requestedConnection?"已有授权会自动恢复。":action=="settings"?"请先完成本机设置。":"打开同频即可恢复已保存的对话。");
            Btn("MainAction").Content=local?"添加对话":action=="settings"?"连接设置":"开启同频";
            ShowPart("MainAction",local||!requestedConnection);
        }
        Btn("Power").Content=requestedConnection?"关闭同频":"开启同频";
        Btn("Power").IsEnabled=!locked;Btn("Retry").IsEnabled=requestedConnection&&!locked;
        var labels=visible.Select(card=>{
            Binding link;bool linked=bindings.TryGetValue(card.identity,out link);
            string msg=!local?"等待服务":!card.ready?(linked?"已绑定 · 卡片暂离线":"已记住 · 等待卡片"):
               !linked?"在线 · 未绑定":link.invalid?"等待原控件":link!=active?"已绑定 · 后台":sent?"正在同步 · 已确认":"前台 · 等待确认";
            if(clearing.Contains(card.identity)&&!card.active)msg=card.ready?"清除待确认":"离线 · 清除未确认";
            return msg+(card.persistent?"":" · 临时");
        }).ToArray();
        string rows=String.Join("|",visible.Select((card,i)=>card.identity+card.slot+labels[i]+bindings.ContainsKey(card.identity)));
        if(rowKey!=rows){
            // Reserve whole rows for up to five conversations. Never shrink the text.
            int space=visible.Length<3?195:visible.Length==3?169:visible.Length==4?145:112;
            Ui<Grid>("Home").RowDefinitions[0].Height=new GridLength(space);
            rowKey=rows;var list=Ui<StackPanel>("Rows");list.Children.Clear();
            for(int i=0;i<visible.Length;i++)Row(list,visible[i],labels[i],false,visible.Length);
        }
        Ui<StackPanel>("Rows").IsEnabled=!locked&&picking==null;
        if(page=="Home")return;
        Text("Note",now<noteUntil?note:"");
        if(page=="Settings"){
            Text("Saved",saved?"密钥已为当前 Windows 用户加密保存。"+(requestedConnection?"更改前请先关闭同频。":"留空即可复用。"):
                requestedConnection?"仅本次使用。更改前请先关闭同频。":"只需设置一次。连接标识与密钥都可直接粘贴。");
            id.IsEnabled=key.IsEnabled=remember.IsEnabled=Btn("Save").IsEnabled=Btn("Reset").IsEnabled=!requestedConnection&&!locked;
            Text("Diag","小笨笨同频 0.56   /   Windows\n"+(diagnosis!=""?diagnosis:title+" · "+sub)+
                (proxyDiagnostic==""?"":"\n"+proxyDiagnostic));
        }
        if(page=="Pair"){
            Btn("Copy").IsEnabled=local&&!status.blocked&&!locked;
            if(now>=copiedUntil)Btn("Copy").Content="复制配对码";
            Text("PairNote",!local?"等待本机连接。":status.blocked?"尝试过多，稍后请复制新码。":
                status.notice=="wrong"?"上次配对码无效，请重新复制。":status.notice=="revoked"?"此卡片已移除，可重新配对。":
                status.notice=="pair"?"卡片正在等待配对。":"同一浏览器已记住授权时，可直接选择对话。");
        }
    }
}
