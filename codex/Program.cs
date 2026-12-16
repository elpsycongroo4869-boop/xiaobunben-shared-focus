using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

internal static class Program {
    internal const int FreshMilliseconds=12000;
    const string PromptEvent="UserPromptSubmit";
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=20};
    static readonly Regex SessionId=new Regex(@"\A[A-Za-z0-9_.-]{1,128}\z",RegexOptions.CultureInvariant);
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);

    internal sealed class Snapshot {
        public long Captured {get;set;}
        public long Hwnd {get;set;}
        public uint Pid {get;set;}
        public long ProcessStarted {get;set;}
        public string DocumentId {get;set;}
        public double Position {get;set;}
        public double View {get;set;}
    }

    [MTAThread] static int Main(string[] args) {
        Console.OutputEncoding=Utf8;
        try {
            if(args.Length==2&&args[0]=="--arm"&&SessionId.IsMatch(args[1])) {
                Console.Error.WriteLine("切回本机 Codex，3 秒后捕获鼠标所指的聊天滚动区。");
                System.Threading.Thread.Sleep(3000);
                var capture=Task.Run(()=>NativeScope.Capture());
                var scope=capture.Wait(900)?capture.Result:null;
                if(scope==null){Console.Error.WriteLine("没能确认前台 Codex 阅读区域；未开启同频。");return 1;}
                using(var server=CreatePipe(args[1])){
                    Console.Error.WriteLine("已准备。本会话在 12 秒内发送一条消息；只用一次。");
                    bool sent=ServeOne(server,scope.ReadFresh,Remaining(scope.Reading));
                    if(!sent){Console.Error.WriteLine("未提交位置（已失效、窗口改变或没有接到同会话提交）。");return 1;}
                }
                return 0;
            }
            if(args.Length==1&&args[0]=="--identify-session"){
                string id=HookSession(Console.In);
                if(id!=null)Console.WriteLine(Json.Serialize(new {systemMessage="Shared Focus local session ID: "+id}));
                return 0;
            }
            if(args.Length!=0)return 0;
            string session=HookSession(Console.In);
            if(session==null)return 0;
            var s=Receive(session);
            if(s!=null){
                var check=Task.Run(()=>NativeScope.ForegroundDocumentMatches(s));
                if(!check.Wait(700)||!check.Result)return 0;
                string output=Format(s);
                if(output!=null)Console.WriteLine(output);
            }
        }catch{ /* Read-only optional hook; no error, metadata, prompt or content is emitted. */ }
        return 0;
    }
    internal static string HookSession(TextReader input){
        try{
            var chars=new char[4096];var all=new StringBuilder();
            int n;while((n=input.Read(chars,0,chars.Length))!=0){
                if(all.Length+n>Json.MaxJsonLength)return null;
                all.Append(chars,0,n);
            }
            var obj=Json.DeserializeObject(all.ToString()) as Dictionary<string,object>;
            object ev,id,turn;
            if(obj==null||!obj.TryGetValue("hook_event_name",out ev)||!Equals(ev,PromptEvent)||
                !obj.TryGetValue("turn_id",out turn)||String.IsNullOrWhiteSpace(turn as string)||
                !obj.TryGetValue("session_id",out id)||!(id is string)||!SessionId.IsMatch((string)id))return null;
            return (string)id;
        }catch{return null;}
    }
    static string PipeName(string id){
        using(var h=SHA256.Create()){
            var user=WindowsIdentity.GetCurrent().User;
            return "LabMem.SharedFocus.Codex."+BitConverter.ToString(h.ComputeHash(Utf8.GetBytes(user.Value+":"+id))).Replace("-","");
        }
    }
    internal static NamedPipeServerStream CreatePipe(string id){
        var user=WindowsIdentity.GetCurrent().User;
        var acl=new PipeSecurity();
        acl.SetAccessRuleProtection(true,false);
        acl.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid,null),
            PipeAccessRights.FullControl,AccessControlType.Deny));
        acl.AddAccessRule(new PipeAccessRule(user,PipeAccessRights.FullControl,AccessControlType.Allow));
        // One allowed pipe instance prevents concurrent arms for the same session.
        return new NamedPipeServerStream(PipeName(id),PipeDirection.Out,1,PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,1024,1024,acl);
    }
    internal static bool ServeOne(NamedPipeServerStream server,Func<Snapshot> snapshot,int waitMilliseconds){
        if(waitMilliseconds<=0)return false;
        var pending=server.BeginWaitForConnection(null,null);
        if(!pending.AsyncWaitHandle.WaitOne(waitMilliseconds))return false;
        server.EndWaitForConnection(pending);
        var verify=Task.Run(snapshot);
        var reading=verify.Wait(700)?verify.Result:null;
        if(reading==null||Remaining(reading)<=0)return false;
        var bytes=Utf8.GetBytes(Json.Serialize(reading));
        var write=server.WriteAsync(bytes,0,bytes.Length);
        return write.Wait(300)&&!write.IsFaulted;
    }
    internal static Snapshot Receive(string id){
        try{
            using(var client=new NamedPipeClientStream(".",PipeName(id),PipeDirection.In,PipeOptions.Asynchronous)){
                client.Connect(180);
                var bytes=new byte[512];int used=0;
                var clock=Stopwatch.StartNew();
                while(used<bytes.Length){
                    int left=400-(int)clock.ElapsedMilliseconds;if(left<=0)return null;
                    var read=client.ReadAsync(bytes,used,bytes.Length-used);
                    if(!read.Wait(left))return null;
                    int n=read.Result;if(n==0)break;used+=n;
                }
                if(used==0||used==bytes.Length)return null;
                var sample=Json.Deserialize<Snapshot>(Utf8.GetString(bytes,0,used));
                return Valid(sample)?sample:null;
            }
        }catch{return null;}
    }
    internal static int Remaining(Snapshot s){
        if(s==null||s.Captured<=0)return 0;
        long now=Stopwatch.GetTimestamp();if(now<s.Captured)return 0;
        double elapsed=(now-s.Captured)*1000.0/Stopwatch.Frequency;
        return elapsed>=FreshMilliseconds?0:FreshMilliseconds-(int)elapsed;
    }
    static bool Valid(Snapshot s){
        return s!=null&&s.Hwnd>0&&s.Pid>0&&s.ProcessStarted>0&&!String.IsNullOrEmpty(s.DocumentId)&&s.DocumentId.Length<150&&
            Remaining(s)>0&&s.Position>=0&&s.Position<=100&&s.View>0&&s.View<100;
    }
    internal static string Format(Snapshot s){
        if(!Valid(s))return null;
        bool atBottom=s.Position==100;
        string pos=s.Position.ToString("0.##",CultureInfo.InvariantCulture);
        if(!atBottom&&pos=="100")pos="<100";
        string view=s.View.ToString("0.####",CultureInfo.InvariantCulture);
        if(view=="0")view="<0.0001";
        double distance=atBottom?0:(1-s.Position/100)*(100/s.View-1);
        if(!atBottom&&(!(distance>0)||Double.IsInfinity(distance)))return null;
        string bottom=atBottom?"已到底部（距底 0 屏）":distance<0.1?"距底不足 0.1 屏（未到底）":
            "距底约 "+distance.ToString("0.0",CultureInfo.InvariantCulture)+" 屏";
        return Json.Serialize(new {hookSpecificOutput=new {hookEventName=PromptEvent,additionalContext=
            "Shared Focus：本轮发送前选定区域的滚动位置约 "+pos+"%，可视比例约 "+view+"%，"+bottom+
            "。只辅助理解指代，不是视线追踪；无法据此识别具体正文，没问不报数。仅在当前用户提交新附加这条有效读数时，请在本次回复末尾单独加上 📡；不要沿用历史。该标记不是传输回执。"}});
    }

    sealed class NativeScope {
        [StructLayout(LayoutKind.Sequential)] struct Point{internal int X,Y;}
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr target,out uint pid);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr target,uint flags);
        [DllImport("user32.dll")] static extern bool GetPhysicalCursorPos(out Point point);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr target);
        readonly AutomationElement region,document;
        readonly string regionId,documentId;
        internal readonly Snapshot Reading;
        NativeScope(AutomationElement region,AutomationElement document,Snapshot s){
            this.region=region;this.document=document;regionId=Token(region);documentId=Token(document);
            Reading=s;
        }
        static string Token(AutomationElement item){
            var id=item.GetRuntimeId();return id==null||id.Length==0?null:String.Join(".",id);
        }
        static long ProcessStarted(uint pid){
            using(var p=Process.GetProcessById((int)pid)){
                var name=Path.GetFileName(p.MainModule.FileName);
                if(!String.Equals(name,"ChatGPT.exe",StringComparison.OrdinalIgnoreCase)&&
                    !String.Equals(name,"Codex.exe",StringComparison.OrdinalIgnoreCase))return 0;
                return p.StartTime.ToUniversalTime().Ticks;
            }
        }
        internal static bool ForegroundMatches(Snapshot s){
            var hwnd=new IntPtr(s.Hwnd);uint pid;
            return hwnd==GetForegroundWindow()&&!IsIconic(hwnd)&&GetWindowThreadProcessId(hwnd,out pid)!=0&&
                pid==s.Pid&&ProcessStarted(pid)==s.ProcessStarted;
        }
        // Walk only the chosen hit/focus ancestry. Do not enumerate other windows or read UI names, values, or text.
        static bool InOwnerDocument(AutomationElement element,IntPtr hwnd,string wantedDocument){
            int docs=0;string found=null;var walk=TreeWalker.RawViewWalker;
            for(int i=0;i<48&&element!=null;i++,element=walk.GetParent(element)){
                int h=element.Current.NativeWindowHandle;
                if(h!=0&&GetAncestor(new IntPtr(h),2)!=hwnd)return false;
                if(element.Current.ControlType==ControlType.Document){docs++;found=Token(element);}
                if(new IntPtr(h)==hwnd)return docs==1&&found==wantedDocument;
            }
            return false;
        }
        internal static NativeScope Capture(){
            try{
                var clock=Stopwatch.StartNew();
                var hwnd=GetForegroundWindow();Point point;uint pid;
                if(hwnd==IntPtr.Zero||IsIconic(hwnd)||!GetPhysicalCursorPos(out point)||
                    GetAncestor(WindowFromPhysicalPoint(point),2)!=hwnd||GetWindowThreadProcessId(hwnd,out pid)==0)return null;
                long processStarted=ProcessStarted(pid);if(processStarted==0)return null;
                var at=new System.Windows.Point(point.X,point.Y);
                var item=AutomationElement.FromPoint(at);
                var walk=TreeWalker.RawViewWalker;
                AutomationElement document=null,region=null;ScrollPattern scroll=null;bool root=false;
                for(int i=0;i<48&&item!=null;i++,item=walk.GetParent(item)){
                    if(hwnd!=GetForegroundWindow()||clock.ElapsedMilliseconds>650)return null;
                    int h=item.Current.NativeWindowHandle;
                    if(h!=0&&GetAncestor(new IntPtr(h),2)!=hwnd)return null;
                    if(item.Current.ControlType==ControlType.Document){
                        if(document!=null)return null;document=item;
                    }
                    object pattern; 
                    if(document==null&&item.Current.ControlType==ControlType.Group&&!item.Current.IsOffscreen){
                        var bounds=item.Current.BoundingRectangle;
                        if(bounds.Width>=350&&bounds.Height>=350&&item.TryGetCurrentPattern(ScrollPattern.Pattern,out pattern)){
                            var sp=(ScrollPattern)pattern;
                            if(sp.Current.VerticallyScrollable){
                                if(scroll!=null)return null;scroll=sp;region=item;
                            }
                        }
                    }
                    if(new IntPtr(h)==hwnd){root=true;break;}
                }
                if(!root||region==null||document==null||region.Current.IsOffscreen||document.Current.IsOffscreen||
                    !region.Current.BoundingRectangle.Contains(at))return null;
                var value=scroll.Current;
                var snap=new Snapshot{Captured=Stopwatch.GetTimestamp(),Hwnd=hwnd.ToInt64(),Pid=pid,
                    ProcessStarted=processStarted,DocumentId=Token(document),
                    Position=value.VerticalScrollPercent,View=value.VerticalViewSize};
                var scope=new NativeScope(region,document,snap);
                return clock.ElapsedMilliseconds<=750&&scope.ReadFresh()!=null?scope:null;
            }catch{return null;}
        }
        internal static bool ForegroundDocumentMatches(Snapshot s){
            return Valid(s)&&ForegroundMatches(s)&&
                InOwnerDocument(AutomationElement.FocusedElement,new IntPtr(s.Hwnd),s.DocumentId)&&ForegroundMatches(s);
        }
        internal Snapshot ReadFresh(){
            try{
                var timer=Stopwatch.StartNew();
                if(!Valid(Reading)||!ForegroundMatches(Reading)||
                    regionId==null||documentId==null||region.Current.IsOffscreen||document.Current.IsOffscreen||
                    Token(region)!=regionId||Token(document)!=documentId)return null;
                var hwnd=new IntPtr(Reading.Hwnd);
                if(!InOwnerDocument(region,hwnd,documentId)||!InOwnerDocument(AutomationElement.FocusedElement,hwnd,documentId))
                    return null;
                return timer.ElapsedMilliseconds<=650&&Valid(Reading)&&ForegroundMatches(Reading)?Reading:null;
            }catch{return null;}
        }
    }
}