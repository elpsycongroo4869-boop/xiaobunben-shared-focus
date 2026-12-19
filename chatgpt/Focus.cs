using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Security.Cryptography;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;


internal static class Bridge {
    internal sealed class Status {
        public string pin {get;set;}
        public string notice {get;set;}
        public long lastOrder {get;set;}
        public bool blocked {get;set;}
        public Card[] cards {get;set;}
    }
    internal sealed class Card {
        public int slot {get;set;}
        public string stage {get;set;}
        public string channel {get;set;}
        public string identity {get;set;}
        public bool ready {get;set;}
        public bool confirmed {get;set;} public bool persistent {get;set;}
        public bool active {get;set;} public bool pending {get;set;} public bool problem {get;set;}
    }
    static string secret;
    internal static string NewKey(){
        var bytes=new byte[32];
        using(var r=RandomNumberGenerator.Create())r.GetBytes(bytes);
        return secret=BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
    }
    static string Call(string channel, Bar value,long order,bool unbind=false){
        bool read=channel==null;
        var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:37651/"+(read?"status":unbind?"unbind":"geometry"));
        req.Proxy=null;req.AllowAutoRedirect=false;req.Timeout=1300;req.ReadWriteTimeout=1300;
        req.Headers["X-Local"]="1";req.Headers["X-Focus-Key"]=secret;
        if(!read){
            req.Headers["X-Order"]=order.ToString(System.Globalization.CultureInfo.InvariantCulture);
            req.Method="POST";req.ContentType="application/json";req.Headers["X-Session"]=channel;
            object body=null;
            if(value!=null){
                body=value.width.HasValue&&value.height.HasValue
                    ?(object)new { value.position,value.length,width=value.width.Value,height=value.height.Value }
                    :new { value.position,value.length };
            }
            byte[] data=Encoding.UTF8.GetBytes(body==null?"null":new JavaScriptSerializer().Serialize(body));
            req.ContentLength=data.Length;
            using(var stream=req.GetRequestStream())stream.Write(data,0,data.Length);
        }
        using(var response=(HttpWebResponse)req.GetResponse()){
            if(!read)return "";
            if(response.ContentLength>65536)throw new IOException();
            using(var sr=new StreamReader(response.GetResponseStream())){
                var buf=new char[2048];int n;var result=new StringBuilder();
                while((n=sr.Read(buf,0,buf.Length))>0){if(result.Length+n>65536)throw new IOException();result.Append(buf,0,n);}
                return result.ToString();
            }
        }
    }
    internal static Status Lookup(){
        try{return new JavaScriptSerializer().Deserialize<Status>(Call(null,null,0));}
        catch{return null;}
    }
    internal static bool Unbind(string channel,long order){try{Call(channel,null,order,true);return true;}catch{return false;}}
    internal static bool Send(string channel,Bar v,long order){
        try{Call(channel,v,order);return true;}catch{return false;}
    }
}



internal sealed partial class TunnelWindow {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w,int id,uint mod,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr w,int id);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    internal class Binding{
        public int slot;
        public string identity,problem;
        public ScrollSource source;
        public Bar last;
        public DateTime when;
        public bool invalid,persistent;
        public int? regionWidth,regionHeight;
    }
    readonly Dictionary<string,Binding> bindings=new Dictionary<string,Binding>();
    readonly HashSet<string> clearing=new HashSet<string>();
    Binding active,lastShown;
    ScrollSource candidate;
    ScrollSource.PickPoint? pendingDrop;
    long dropUntil;
    bool currentRead, readingTab;
    long nextTabRead, tabReadAt;
    IntPtr tabReadWindow;
    int tabWindowGeneration;
    Bridge.Card picking;
    Bridge.Status status;
    Bridge.Card[] cards=new Bridge.Card[0];
    bool online,busy,checking,hot,closing,exitAfter,shutting,rebinding,sendIssue,posted,mayHavePublished;
    int epoch,selectVersion,connectionVersion;
    long queryAt,readAt,sendAt,lastBeat,missingSince,submitted,order,nextRender;
    string route,closeNotice="连接已关闭。";
    Bar pending;
    IntPtr handle;
    enum WriteOutcome { Sent, Failed, Skipped }
    Task<WriteOutcome> writes=Task.FromResult(WriteOutcome.Sent), inspectedWrite;
    readonly DispatcherTimer tick=new DispatcherTimer();
    Bridge.Card Find(string identity){return cards.FirstOrDefault(c=>c.identity==identity);}
    void StartFocus(){
        timer.Interval=TimeSpan.FromMilliseconds(350);timer.Tick+=(s,e)=>TickStatus();
        handle=new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(handle).AddHook(WindowMessage);
        hot=RegisterHotKey(handle,51,0x4003,0x78);
        tick.Interval=TimeSpan.FromMilliseconds(300);tick.Tick+=(o,e)=>Pulse();tick.Start();
    }
    IntPtr WindowMessage(IntPtr w,int code,IntPtr arg,IntPtr l,ref bool handled){
        if(code==0x312&&arg.ToInt32()==51){handled=true;if(scrollPick==null)SelectWindow(picking);}
        return IntPtr.Zero;
    }
    void EndFocus(){
        ResetScrollPick();tick.Stop();if(hot)UnregisterHotKey(handle,51);
        if(active!=null)Release();
    }
    void CancelPick(){Go("Home");Inform("已取消选择。");}
    void GuidePick(Bridge.Card card){
        if(Find(card.identity)==null||shutting||stopping)return;
        candidate=null;Go("Pick");picking=card;
        Text("PageTitle","绑定对话 "+card.slot.ToString("00"));
        Text("Prompt",hot?"在对应窗口指向聊天区，按 Ctrl + Alt + F9。也可以把下方按钮拖到聊天区后松开。":"请把下方按钮拖到对应聊天区后松开。");
        var stack=Ui<StackPanel>("Choices");stack.Children.Clear();
        var drag=ActionButton("按住并拖到聊天区",()=>{},true);
        drag.Height=60;drag.Cursor=System.Windows.Input.Cursors.Cross;
        drag.PreviewMouseLeftButtonDown+=(s,e)=>{drag.CaptureMouse();e.Handled=true;};
        drag.PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!drag.IsMouseCaptured)return;
            var drop=ScrollSource.Pointer();
            drag.ReleaseMouseCapture();e.Handled=true;
            FinishDrop(card,drop);
        };
        stack.Children.Add(drag);
        if(card.ready&&!bindings.ContainsKey(card.identity)){
            var scroll=ActionButton("滚动辅助绑定",()=>ArmScrollPick(card));
            scroll.Margin=new Thickness(0,8,0,0);stack.Children.Add(scroll);
        }
        stack.Children.Add(new TextBlock{Text="只选择你允许同步的窗口。请确认卡片编号一致。",Style=(Style)root.FindResource("Note"),Margin=new Thickness(0,16,0,0)});
    }
    void ShowWindow(){WindowState=WindowState.Normal;Show();Activate();}
    void PickError(string message){candidate=null;Go("Home");Inform(message,9);ShowWindow();}
    void FinishDrop(Bridge.Card card,ScrollSource.PickPoint drop){
        if(picking!=card||page!="Pick")return;
        if(drop.Target==IntPtr.Zero||drop.Target==handle){Inform("请在对应的聊天窗口内松开。");return;}
        pendingDrop=drop;dropUntil=clock.ElapsedMilliseconds+8000;
        SetForegroundWindow(drop.Target);
        TryCompleteDrop();
        if(pendingDrop.HasValue)Inform("请保持目标窗口在前台；没有自动切过去时，点一下它即可继续。",8);
    }
    void TryCompleteDrop(){
        if(!pendingDrop.HasValue)return;
        if(picking==null||page!="Pick"){pendingDrop=null;return;}
        if(clock.ElapsedMilliseconds>=dropUntil){pendingDrop=null;Inform("没能切到目标窗口，请再拖一次。");return;}
        var point=pendingDrop.Value;
        if(ScrollSource.GetForegroundWindow()==point.Target)SelectWindow(picking,point);
    }
    async void SelectWindow(Bridge.Card pick,ScrollSource.PickPoint? selectedPoint=null){
        if(shutting||closing||rebinding||stopping||page=="Confirm"||page=="Settings")return;
        picking=null;pendingDrop=null;
        var point=selectedPoint??ScrollSource.Pointer();
        var hwnd=point.Target;
        if(hwnd==IntPtr.Zero||hwnd==handle||hwnd!=ScrollSource.GetForegroundWindow()){
            PickError("请先切到目标窗口，再把鼠标放在聊天区。");return;
        }
        if(!requestedConnection||cards.Length==0){PickError("请先在 ChatGPT 打开同频卡片，完成配对。");return;}
        int ticket=++selectVersion;
        try{
            var control=await Task.Run(()=>new ScrollSource(point));
            if(ticket!=selectVersion||closing||shutting)return;
            if(ScrollSource.GetForegroundWindow()!=hwnd){PickError("窗口已切换，请在目标窗口重新选择。");return;}
            var prev=bindings.Values.FirstOrDefault(b=>b.source.SameScope(control));
            if(prev!=null){
                if(pick==null&&!prev.invalid){Inform("此标签或窗口已绑定卡片 "+prev.slot+"。");return;}
                if(pick!=null&&prev.identity!=pick.identity){PickError("此标签或窗口已绑定其他卡片，请先停止对应绑定。");return;}
                pick=Find(prev.identity);
            }
            candidate=control;
            if(pick!=null){ConfirmPick(pick);return;}
            if(cards.Length==1&&cards[0].ready&&!bindings.ContainsKey(cards[0].identity)){ConfirmPick(cards[0]);return;}
            Go("Pick");
            Text("Prompt","请选择聊天卡片上的同一编号。只会发送这个窗口的位置和停留信息。");
            var list=Ui<StackPanel>("Choices");list.Children.Clear();
            foreach(var item in cards.OrderByDescending(c=>c.ready))Row(list,item,item.ready?"在线":"等待卡片恢复",true);
            ShowWindow();
        }catch(Exception e){
            if(ticket==selectVersion&&!closing)PickError(e is ScrollSource.Unavailable?e.Message:"未找到可用的滚动区。请指向较长的对话重试。");
        }
    }
    async void ConfirmPick(Bridge.Card card,Rect? assisted=null,long until=0){
        var target=candidate;int ticket=++selectVersion;
        if(target==null||!requestedConnection||Find(card.identity)==null){
            PickError("窗口、标签或配对已变化，请重新选择。");return;
        }
        // The picker may briefly be foreground; verify the selected TabItem in the original HWND.
        bool same=false;
        try{same=await Task.Run(()=>assisted.HasValue?target.PreviewStillAt(assisted.Value):target.CanUse(false));}catch{}
        if(ticket!=selectVersion||closing||shutting)return;
        var fg=ScrollSource.GetForegroundWindow();
        if(!same||!requestedConnection||Find(card.identity)==null||
           assisted.HasValue&&(clock.ElapsedMilliseconds>=until||!Find(card.identity).ready||
               (fg!=handle&&fg!=target.Target)||bindings.ContainsKey(card.identity))||
           bindings.Values.Any(b=>b.source.SameWindow(target)&&
              (b.source.IsTab!=target.IsTab||b.source.SameScope(target)&&b.identity!=card.identity))){
            PickError("窗口、标签或配对已变化，请重新选择。");return;
        }
        if(bindings.ContainsKey(card.identity))Detach(card.identity);
        bindings[card.identity]=new Binding{slot=card.slot,identity=card.identity,source=target,persistent=card.persistent};
        Go("Home");Inform("已绑定对话 "+card.slot+"。切回原窗口即可继续。");
        SetForegroundWindow(target.Target);Pulse();
    }
    void Detach(string id){
        Binding b;if(!bindings.TryGetValue(id,out b))return;
        if(b==active)SwitchTo(null);
        if(lastShown==b)lastShown=null;
        bindings.Remove(id);b.last=null;
        Inform("对话 "+b.slot+" 已停止采集，配对仍保留。");Render();
    }
    void QueueWrite(string channel,Bar value){
        int version=epoch;var original=active;long serial=++order;
        if(value!=null){submitted=serial;posted=true;mayHavePublished=true;}
        writes=writes.ContinueWith(prev=>{
            if(value!=null&&(version!=Volatile.Read(ref epoch)||original==null||
                !original.source.CanUse(true)||version!=Volatile.Read(ref epoch)))return WriteOutcome.Skipped;
            return Bridge.Send(channel,value,serial)?WriteOutcome.Sent:WriteOutcome.Failed;
        },TaskScheduler.Default);
    }
    void Release(){
        ++epoch;pending=null;currentRead=false;lastBeat=sendAt=readAt=0;
        if((mayHavePublished||posted||sendIssue)&&route!=null&&active!=null){clearing.Add(active.identity);QueueWrite(route,null);}
        route=null;posted=false;mayHavePublished=false;sendIssue=false;
    }
    void SwitchTo(Binding b){if(active!=b){Release();active=b;queryAt=0;nextRender=0;}}
    void Unlink(){
        if(scrollPick!=null)CancelPick();
        ++connectionVersion;++selectVersion;if(picking!=null||candidate!=null)CancelPick();Release();online=false;status=null;missingSince=0;queryAt=0;
    }
    void DisconnectFocus(){
        ++selectVersion;candidate=null;picking=null;Unlink();active=lastShown=null;
        cards=new Bridge.Card[0];bindings.Clear();clearing.Clear();
        if(remember.IsChecked!=true)ClearLease();
    }
    async void Shutdown(){
        if(shutting||stopping)return;
        shutting=true;retryAt=0;selectVersion++;picking=null;
        closeNotice="连接已关闭。";Go("Home");SwitchTo(null);lastShown=null;
        foreach(var c in cards)if(c.active)clearing.Add(c.identity);
        ShowState("正在停止","已停止采集，正在清除附加信息。");
        if(clearing.Count>0){
            long until=clock.ElapsedMilliseconds+12000;
            bool ok=false;
            while(online&&clock.ElapsedMilliseconds<until){
                if(writes.IsCompleted){
                    var info=await Task.Run(()=>Bridge.Lookup());
                    if(info!=null&&info.cards!=null){
                        foreach(var c in info.cards.Where(c=>clearing.Contains(c.identity)&&c.active))QueueWrite(c.channel,null);
                        if(clearing.All(id=>info.cards.Any(c=>c.identity==id&&c.confirmed&&!c.active))){ok=true;break;}
                        if(!info.cards.Any(c=>c.active)&&info.cards.Any(c=>!c.ready&&clearing.Contains(c.identity)))break;
                    }
                }
                await Task.Delay(320);
            }
            closeNotice=ok?"已清空并关闭连接。":"已停止采集，部分清除回执未确认。";
        }
        Stop();shutting=false;
    }
    async void RemoveCard(Bridge.Card card){
        Go("Home");var now=Find(card.identity);
        if(now==null||rebinding||shutting||!online){Inform("等待连接恢复后再移除。");return;}
        rebinding=true;selectVersion++;Detach(now.identity);long serial=++order;await writes;
        var ok=await Task.Run(()=>Bridge.Unbind(now.channel,serial));
        rebinding=false;queryAt=0;
        if(ok){clearing.Remove(now.identity);cards=cards.Where(c=>c.identity!=now.identity).ToArray();}
        Inform(ok?"已移除此对话。":"移除未确认，请检查本机连接。");Render();
    }
    async void CheckConnection(){
        checking=true;int generation=connectionVersion;
        var info=await Task.Run(()=>Bridge.Lookup());
        checking=false;
        if(shutting||closing||!online||generation!=connectionVersion||rebinding)return;
        status=info;
        if(info==null||info.cards==null){
            Release();
            if(missingSince==0)missingSince=clock.ElapsedMilliseconds;
            if(clock.ElapsedMilliseconds-missingSince>20000){missingSince=0;Restart();}
            Render();return;
        }
        missingSince=0;
        var added=page=="Pair"?info.cards.FirstOrDefault(c=>c.ready&&Find(c.identity)==null):null;
        cards=info.cards;
        foreach(string gone in bindings.Keys.Where(i=>!bindings[i].source.Alive()).ToArray())Detach(gone);
        foreach(var c in cards){
            if(c.active&&(!posted||active==null||c.identity!=active.identity)&&writes.IsCompleted){
                clearing.Add(c.identity);QueueWrite(c.channel,null);
            }
            if(!c.active&&c.confirmed&&writes.IsCompleted)clearing.Remove(c.identity);
        }
        if(added!=null){Go("Home");Inform("对话 "+added.slot.ToString("00")+" 已配对。请核对卡片编号，再绑定窗口。");}
        if(active!=null){
            var c=Find(active.identity);
            string dest=c!=null&&c.ready?c.channel:null;
            if(route!=dest){
                Release();route=dest;
                // Force a fresh foreground check after reconnection, never replay a cached reading.
            }
        }
        Render();
    }
    void ObserveWrite(long now){
        if(writes==inspectedWrite||!writes.IsCompleted)return;
        inspectedWrite=writes;
        if(writes.Result==WriteOutcome.Skipped){
            // Foreground changed before this geometry was sent. Re-sample rather than report a failed bridge.
            posted=false;pending=null;readAt=0;nextRender=0;
        }else if(writes.Result==WriteOutcome.Failed){
            if(!sendIssue){sendIssue=true;queryAt=0;sendAt=now+1000;posted=false;readAt=0;nextRender=0;}
        }else if(sendIssue){sendIssue=false;nextRender=0;}
    }
    async void ReadForegroundTab(Binding[] options,IntPtr hwnd){
        readingTab=true;
        var source=options[0].source;
        int generation=tabWindowGeneration;
        long started=clock.ElapsedMilliseconds;
        var observed=await Task.Run(()=>Tuple.Create(source.ReadToken(true),clock.ElapsedMilliseconds));
        readingTab=false;
        if(closing||shutting||stopping||rebinding||generation!=tabWindowGeneration||
            hwnd!=ScrollSource.GetForegroundWindow()||hwnd!=tabReadWindow)return;
        string token=clock.ElapsedMilliseconds-started<=750?observed.Item1:null;
        var matches=options.Where(b=>b.source.BoundToken==token&&
            bindings.ContainsKey(b.identity)&&bindings[b.identity]==b).Take(2).ToArray();
        tabReadAt=token==null?0:observed.Item2;
        SwitchTo(matches.Length==1?matches[0]:null);
    }
    void FollowForeground(long now){
        var hwnd=ScrollSource.GetForegroundWindow();
        var possible=bindings.Values.Where(b=>b.source.Target==hwnd&&b.source.Alive()).ToArray();
        if(hwnd!=tabReadWindow){tabReadWindow=hwnd;++tabWindowGeneration;tabReadAt=nextTabRead=0;SwitchTo(null);}
        if(possible.Length==0){SwitchTo(null);return;}
        if(possible.Length==1&&!possible[0].source.IsTab){SwitchTo(possible[0]);return;}
        if(possible.Any(b=>!b.source.IsTab)){SwitchTo(null);return;}
        if(active!=null&&(tabReadAt==0||now-tabReadAt>750))SwitchTo(null);
        if(!readingTab&&now>=nextTabRead){
            nextTabRead=now+260;ReadForegroundTab(possible,hwnd);
        }
    }
    void Pulse(){
        if(closing||shutting||rebinding||stopping)return;
        long now=clock.ElapsedMilliseconds;
        if(retryAt!=0&&requestedConnection&&child==null&&now>=retryAt){retryAt=0;Begin();return;}
        TryCompleteDrop();
        ObserveScrollPick(now);
        if(bindings.Count!=0)FollowForeground(now);
        int ms=active!=null||picking!=null?150:bindings.Count>0?250:500;
        if(tick.Interval.TotalMilliseconds!=ms)tick.Interval=TimeSpan.FromMilliseconds(ms);
        if(online&&child!=null&&!checking&&now>=queryAt){
            queryAt=now+(page=="Pair"||cards.Any(c=>clearing.Contains(c.identity)&&c.ready)?950:active!=null?1500:4000);CheckConnection();
        }
        if(active!=null&&online&&status!=null&&route!=null&&!active.invalid)ObserveWrite(now);
        if(now>=nextRender){nextRender=now+1000;Render();}
        if(active==null)return;
        if(!busy&&now>=readAt){readAt=now+270;Measure();}
        if(!online||status==null||route==null||active.invalid)return;
        if(pending!=null&&writes.IsCompleted&&now>=sendAt){
            QueueWrite(route,pending);lastBeat=now;pending=null;
            sendAt=now+(sendIssue?1500:330);
        }
    }
    async void Measure(){
        busy=true;int version=epoch;var current=active;
        try{
            var v=await Task.Run(()=>current.source.Read());
            if(version!=epoch||closing||active!=current||ScrollSource.GetForegroundWindow()!=current.source.Target||
               current.source.IsTab&&(tabReadAt==0||clock.ElapsedMilliseconds-tabReadAt>750))return;
            var old=current.last;
            bool moved=old==null||old.position!=v.position||old.length!=v.length;
            bool regionChanged=v.width.HasValue&&v.height.HasValue&&(!current.regionWidth.HasValue||
                Math.Abs(v.width.Value-current.regionWidth.Value)>=ScrollSource.RegionChange||
                Math.Abs(v.height.Value-current.regionHeight.Value)>=ScrollSource.RegionChange);
            if(regionChanged){current.regionWidth=v.width;current.regionHeight=v.height;}
            current.last=v;current.when=DateTime.Now;current.invalid=false;lastShown=current;currentRead=true;
            if(route!=null&&(moved||regionChanged||!posted||clock.ElapsedMilliseconds-lastBeat>=10000))pending=v;
            if(moved)nextRender=0;
        }catch(Exception e){
            if(version!=epoch||active!=current)return;
            if(!current.invalid)Release();
            current.invalid=true;
            current.problem=e is ScrollSource.Unavailable?e.Message:"请回原窗口。如果页面已更换，请按快捷键重新选择。";
            readAt=clock.ElapsedMilliseconds+1800;
        }finally{busy=false;}
    }
}
