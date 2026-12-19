using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

internal sealed partial class TunnelWindow {
    // In-memory gesture state only. No wheel hooks, titles, contents, or suggestions sent over the bridge.
    sealed class ScrollPick {
        internal Bridge.Card card;
        internal long until;
        internal IntPtr hwnd;
        internal ScrollSource source;
        internal Tuple<Rect,double,double> baseline;
        internal bool preview,checking;
        internal Window outline;
    }
    ScrollPick scrollPick;
    bool previewWorker;
    [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")]
    static extern IntPtr GetPreviewStyle(IntPtr target,int index);
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW",SetLastError=true)]
    static extern IntPtr SetPreviewStyle(IntPtr target,int index,IntPtr style);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr target,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr target,out PixelRect rect);
    [StructLayout(LayoutKind.Sequential)] struct PixelRect {public int left,top,right,bottom;}
    void ResetScrollPick(){
        var old=scrollPick;scrollPick=null;
        if(old!=null&&old.outline!=null){old.outline.Close();old.outline=null;}
    }
    void ArmScrollPick(Bridge.Card card){
        var c=Find(card.identity);
        if(c==null||!c.ready||!requestedConnection||closing||shutting||bindings.ContainsKey(card.identity))return;
        candidate=null;Go("Pick");
        scrollPick=new ScrollPick{card=c,until=clock.ElapsedMilliseconds+15000};
        Text("PageTitle","滚动辅助绑定 · "+c.slot.ToString("00"));
        Text("Prompt","切到对应 Chrome 对话。鼠标停在聊天正文上，等一小会儿再滚动。看到蓝框后，返回这里确认。");
        var stack=Ui<StackPanel>("Choices");stack.Children.Clear();
        stack.Children.Add(ActionButton("取消",CancelPick));
    }
    void RejectScrollPick(string detail){
        Go("Home");Inform(detail+" 没有绑定，可改用拖动。",9);
    }
    bool ValidScrollPick(ScrollPick pick){
        if(scrollPick!=pick||page!="Pick"||!online||closing||shutting||stopping||rebinding||
            clock.ElapsedMilliseconds>=pick.until||bindings.ContainsKey(pick.card.identity))return false;
        var c=Find(pick.card.identity);return c!=null&&c.ready;
    }
    bool ScopeAvailable(ScrollPick pick,ScrollSource source){
        return !bindings.Values.Any(b=>b.source.SameWindow(source)&&
            (!b.source.IsTab||b.source.SameScope(source)));
    }
    void ObserveScrollPick(long now){
        var pick=scrollPick;if(pick==null)return;
        if(!ValidScrollPick(pick)){RejectScrollPick("滚动选择已失效。");return;}
        var target=ScrollSource.GetForegroundWindow();
        if(target==handle){if(pick.source!=null&&!pick.preview)RejectScrollPick("滚动区域已离开。");return;}
        if(pick.hwnd!=IntPtr.Zero&&target!=pick.hwnd){RejectScrollPick("前台窗口已切换。");return;}
        if(!ScrollSource.CanPreviewWindow(target)){RejectScrollPick("未切到可预览的 Chrome 窗口。");return;}
        pick.hwnd=target;
        if(previewWorker||pick.checking)return;
        var point=ScrollSource.Pointer();
        if(!pick.preview&&point.Target!=target)return;
        SampleScrollPick(pick,point,now);
    }
    async void SampleScrollPick(ScrollPick pick,ScrollSource.PickPoint point,long started){
        previewWorker=true;
        var source=pick.source;var baseline=pick.baseline;bool ready=pick.preview;
        try{
            var result=await Task.Run(()=>{
                if(source==null)source=new ScrollSource(point,true);
                if(ready)return source.CanUse(true)&&source.PreviewStillAt(baseline.Item1)?baseline:null;
                if(!source.CanUse(true)||baseline!=null&&!source.SameArea(new ScrollSource(point,true)))return null;
                return source.Preview(point);
            });
            if(scrollPick!=pick)return;
            if(!ValidScrollPick(pick)||clock.ElapsedMilliseconds-started>750||
                pick.hwnd!=ScrollSource.GetForegroundWindow()){RejectScrollPick("窗口选择已变化。");return;}
            if(result==null||!ScopeAvailable(pick,source)){RejectScrollPick("滚动区域不明确或已被其他卡片使用。");return;}
            if(ready)return;
            if(baseline==null){
                pick.source=source;pick.baseline=result;return;
            }
            if(result.Item1!=baseline.Item1||Math.Abs(result.Item3-baseline.Item3)>0.01){
                RejectScrollPick("滚动期间页面发生布局变化。");return;
            }
            if(Math.Abs(result.Item2-baseline.Item2)<0.25)return;
            if(!ShowScrollOutline(pick,result.Item1)){RejectScrollPick("无法可靠显示候选蓝框。");return;}
            pick.preview=true;pick.until=clock.ElapsedMilliseconds+10000;
            Text("Prompt","确认蓝框是编号 "+pick.card.slot.ToString("00")+" 对应的聊天正文，而不是侧栏、其他标签或网页。确认前不会为这张卡片同步。");
            var stack=Ui<StackPanel>("Choices");stack.Children.Clear();
            stack.Children.Add(ActionButton("确认蓝框并绑定",()=>CommitScrollPick(pick),true));
            var cancel=ActionButton("取消",CancelPick);cancel.Margin=new Thickness(0,8,0,0);stack.Children.Add(cancel);
        }catch(ScrollSource.Unavailable){
            // An initial pointer on browser chrome, an embedded document, or nested scrollers never arms a region.
            if(scrollPick==pick&&source!=null)RejectScrollPick("滚动区域或标签已变化。");
        }catch{
            if(scrollPick==pick)RejectScrollPick("未能确认唯一的滚动区域。");
        }finally{previewWorker=false;}
    }
    async void CommitScrollPick(ScrollPick pick){
        if(!ValidScrollPick(pick)||!pick.preview||pick.checking)return;
        pick.checking=true;
        var source=pick.source;
        bool valid=false;
        try{valid=await Task.Run(()=>source.PreviewStillAt(pick.baseline.Item1));}catch{}
        if(scrollPick!=pick)return;
        var target=ScrollSource.GetForegroundWindow();
        if(!valid||!ValidScrollPick(pick)||!ScopeAvailable(pick,source)||(target!=handle&&target!=pick.hwnd)){
            RejectScrollPick("确认时原标签或区域已变化。");return;
        }
        ResetScrollPick();candidate=source;
        ConfirmPick(pick.card,pick.baseline.Item1,pick.until);
    }
    static bool ShowScrollOutline(ScrollPick pick,Rect box){
        PixelRect r;
        if(!GetWindowRect(pick.hwnd,out r)||box.Left<r.left||box.Top<r.top||box.Right>r.right||box.Bottom>r.bottom)return false;
        var w=new Window{ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            AllowsTransparency=true,Background=Brushes.Transparent,Width=1,Height=1,Focusable=false,IsHitTestVisible=false,
            Content=new Border{BorderBrush=Ink("#1A73E8"),BorderThickness=new Thickness(4),
                Child=new Border{BorderBrush=Brushes.White,BorderThickness=new Thickness(1)}}};
        pick.outline=w;
        var hwnd=new WindowInteropHelper(w).EnsureHandle();
        const long flags=0x080800A0; // no activate, layered, tool window, click-through
        w.Show();
        SetPreviewStyle(hwnd,-20,new IntPtr(GetPreviewStyle(hwnd,-20).ToInt64()|flags));
        if((GetPreviewStyle(hwnd,-20).ToInt64()&flags)!=flags)return false;
        return SetWindowPos(hwnd,new IntPtr(-1),(int)box.Left,(int)box.Top,(int)box.Width,(int)box.Height,0x50);
    }
}
