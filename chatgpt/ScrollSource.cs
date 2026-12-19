using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

// Only the point chosen by the operator and its own chain of ancestors.
internal sealed class ScrollSource {
    [StructLayout(LayoutKind.Sequential)] internal struct Point { public int x,y; }
    [DllImport("user32.dll")] static extern bool GetPhysicalCursorPos(out Point p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
    [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
    internal struct PickPoint {
        internal readonly IntPtr Target;
        internal readonly Point Position;
        internal PickPoint(IntPtr target,Point position){Target=target;Position=position;}
    }
    static IntPtr TopAt(Point point){return GetAncestor(WindowFromPhysicalPoint(point),2);}
    internal static PickPoint Pointer(){
        Point p;return GetPhysicalCursorPos(out p)?new PickPoint(TopAt(p),p):default(PickPoint);
    }
    internal readonly IntPtr Target;
    readonly AutomationElement selected;
    readonly ScrollPattern scroll;
    readonly uint process;
    readonly NativeTabScope tabScope;
    readonly AutomationElement document;
    readonly string documentId;
    internal readonly string BoundToken;
    internal bool IsTab{get{return BoundToken!=NativeTabScope.WindowOnly;}}
    internal const int RegionChange=12;
    long nextRegionCheck;
    int stableWidth,stableHeight,pendingWidth,pendingHeight;
    int? publishedWidth,publishedHeight;
    internal sealed class Unavailable:Exception {
        internal Unavailable(string reason):base(reason){}
    }
    internal ScrollSource(PickPoint pick,bool assisted=false) {
        Point p=pick.Position;
        Target=pick.Target;
        if(Target==IntPtr.Zero || Target!=GetForegroundWindow() || TopAt(p)!=Target)
            throw new Unavailable("请先点目标窗口，再把鼠标放在要测的区域内。");
        GetWindowThreadProcessId(Target,out process);
        if(process==0 || process==Process.GetCurrentProcess().Id)
            throw new Unavailable("请把鼠标放在其他已获授权的窗口内。");
        if(assisted&&!CanPreviewWindow(Target))throw new Unavailable("此方式只在原生标签可确认的 Chrome 中预览。");
        if(!NativeTabScope.TryCapture(Target,(int)process,out tabScope,out BoundToken))
            throw new Unavailable("未能确认唯一的原生标签，未绑定。");
        var item=AutomationElement.FromPoint(new System.Windows.Point(p.x,p.y));
        var walk=TreeWalker.RawViewWalker;
        bool found=false;int regions=0,documents=0;
        for(int i=0;i<48 && item!=null;i++){
            if(Target!=GetForegroundWindow())break;
            int hwnd=item.Current.NativeWindowHandle;
            if(hwnd!=0 && GetAncestor(new IntPtr(hwnd),2)!=Target)break;
            if(assisted&&item.Current.ControlType==ControlType.Document)documents++;
            if(document==null&&item.Current.ControlType==ControlType.Document){
                var token=NativeTabScope.Token(item);
                if(token!=null){document=item;documentId=token;}
            }
            object raw;
            if((scroll==null||assisted) && item.TryGetCurrentPattern(ScrollPattern.Pattern,out raw)){
                var candidate=(ScrollPattern)raw;
                if(candidate.Current.VerticallyScrollable){
                    if(scroll==null){selected=item;scroll=candidate;}
                    if(assisted&&++regions>1)throw new Unavailable("检测到重叠的可滚动区，未绑定。");
                }
            }
            if(hwnd!=0 && new IntPtr(hwnd)==Target){found=true;break;}
            item=walk.GetParent(item);
        }
        if(assisted&&(!IsTab||document==null||documents!=1||regions!=1))
            throw new Unavailable("未确认唯一网页滚动区。");
        if(!found)throw new Unavailable("无法确认所属窗口，已停止。");
        if(scroll==null)throw new Unavailable("此处没有可垂直滚动的 ScrollPattern。请指向主区域。");
        if(!CanUse(true))throw new Unavailable("选择过程中已换标签或页面。请在要绑定的对话重新选择。");
    }
    internal static bool CanPreviewWindow(IntPtr hwnd){
        uint id;
        try{
            if(hwnd==IntPtr.Zero||GetWindowThreadProcessId(hwnd,out id)==0)return false;
            using(var process=Process.GetProcessById((int)id))return process.ProcessName.Equals("chrome",StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    internal Tuple<System.Windows.Rect,double,double> Preview(PickPoint pick){
        if(pick.Target!=Target||!CanUse(true)||selected.Current.IsOffscreen)return null;
        var r=selected.Current.BoundingRectangle;
        if(!r.Contains(pick.Position.x,pick.Position.y)||!ValidBounds(r))return null;
        var s=scroll.Current;double position=s.VerticalScrollPercent,length=s.VerticalViewSize;
        if(!s.VerticallyScrollable||!(position>=0&&position<=100&&length>0&&length<100)||!CanUse(true))return null;
        return Tuple.Create(r,position,length);
    }
    static bool ValidBounds(System.Windows.Rect r){
        int w,h;
        return RegionSize(r,out w,out h)&&w>=48&&h>=48&&Math.Abs(r.Left)<32768&&Math.Abs(r.Top)<32768&&
            Math.Abs(r.Right)<32768&&Math.Abs(r.Bottom)<32768;
    }
    internal bool PreviewStillAt(System.Windows.Rect expected){
        return CanUse(false)&&!selected.Current.IsOffscreen&&selected.Current.BoundingRectangle==expected&&scroll.Current.VerticallyScrollable;
    }
    internal bool SameArea(ScrollSource other){
        var token=NativeTabScope.Token(selected);
        return SameScope(other)&&documentId==other.documentId&&token!=null&&token==NativeTabScope.Token(other.selected);
    }
    internal bool SameScope(ScrollSource other){
        return Target==other.Target&&process==other.process&&BoundToken==other.BoundToken;
    }
    internal bool SameWindow(ScrollSource other){
        return Target==other.Target&&process==other.process;
    }
    internal string ReadToken(bool requireForeground){
        if(!Alive()||(requireForeground&&Target!=GetForegroundWindow()))return null;
        string token=tabScope==null?NativeTabScope.WindowOnly:tabScope.CurrentToken();
        return requireForeground&&Target!=GetForegroundWindow()?null:token;
    }
    internal bool CanUse(bool requireForeground){
        if(ReadToken(requireForeground)!=BoundToken)return false;
        if(document!=null){
            try{if(document.Current.IsOffscreen||NativeTabScope.Token(document)!=documentId)return false;}
            catch(ElementNotAvailableException){return false;}
            catch(InvalidOperationException){return false;}
            catch(COMException){return false;}
        }
        return !requireForeground||Target==GetForegroundWindow();
    }
    internal bool Alive(){
        uint pid;return GetWindowThreadProcessId(Target,out pid)!=0&&process==pid;
    }
    // Dimensions are a provider estimate. Never export screen coordinates.
    internal static bool RegionSize(System.Windows.Rect rect,out int width,out int height){
        width=height=0;
        if(rect.IsEmpty||!(rect.Width>=1&&rect.Width<=32768&&rect.Height>=1&&rect.Height<=32768))return false;
        width=(int)Math.Round(rect.Width);height=(int)Math.Round(rect.Height);
        return true;
    }
    void CheckRegion(){
        long now=Stopwatch.GetTimestamp();
        if(now<nextRegionCheck)return;
        nextRegionCheck=now+Stopwatch.Frequency*3/4;
        publishedWidth=publishedHeight=null;
        int width,height;
        try{
            if(!RegionSize(selected.Current.BoundingRectangle,out width,out height)){
                pendingWidth=pendingHeight=0;return;
            }
        }catch(InvalidOperationException){pendingWidth=pendingHeight=0;return;}
         catch(System.Runtime.InteropServices.COMException){pendingWidth=pendingHeight=0;return;}
         catch(ElementNotAvailableException){pendingWidth=pendingHeight=0;return;}
        if(stableWidth!=0&&Math.Abs(width-stableWidth)<RegionChange&&Math.Abs(height-stableHeight)<RegionChange){
            pendingWidth=pendingHeight=0;
        }else if(pendingWidth!=0&&Math.Abs(width-pendingWidth)<5&&Math.Abs(height-pendingHeight)<5){
            stableWidth=width;stableHeight=height;pendingWidth=pendingHeight=0;
        }else{
            pendingWidth=width;pendingHeight=height;return;
        }
        publishedWidth=stableWidth;publishedHeight=stableHeight;
    }
    internal Bar Read(){
        uint pid;
        GetWindowThreadProcessId(Target,out pid);
        if(process!=pid || !CanUse(true) || selected.Current.IsOffscreen)
            throw new Unavailable("标签、窗口或原控件未确认；已暂停。若在同一标签内换了对话，请重新绑定。");
        var s=scroll.Current;
        if(!s.VerticallyScrollable)throw new Unavailable("选定区域暂时不可滚动。");
        double p=s.VerticalScrollPercent, v=s.VerticalViewSize;
        CheckRegion();
        if(!CanUse(true) || !(p>=0 && p<=100 && v>0 && v<100))
            throw new Unavailable("滚动属性暂时无效。");
        return new Bar{position=p,length=v,width=publishedWidth,height=publishedHeight};
    }
}
internal sealed class Bar {
    public double position {get;set;}
    public double length {get;set;}
    public int? width {get;set;}
    public int? height {get;set;}
}
