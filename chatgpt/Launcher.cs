using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Controls;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;

[assembly:System.Reflection.AssemblyTitle("小笨笨同频")]
[assembly:System.Reflection.AssemblyProduct("小笨笨同频")]
[assembly:System.Reflection.AssemblyVersion("0.56.0.0")]
[assembly:System.Reflection.AssemblyInformationalVersion("0.56.0")]

internal static class Entry {
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls,string title);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w,int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    [STAThread]
    static void Main() {
        try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch(EntryPointNotFoundException){SetProcessDPIAware();}

        using (var single = new Mutex(false, @"Local\LabMem.SharedFocus.P056.Gui")) {
            try {
                try {
                    if (!single.WaitOne(0)) {
                        IntPtr h=FindWindow(null,"小笨笨同频 V0.56");
                        if(h!=IntPtr.Zero){ShowWindow(h,9);SetForegroundWindow(h);}
                        else MessageBox.Show("同频正在运行，请先关闭旧版。","小笨笨同频 V0.56");
                        return;
                    }
                } catch (AbandonedMutexException) { }
                // No continuous animation. Avoid reserving a per-window graphics device when idle.
                System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
                var app=new Application();
                var form=new TunnelWindow();
                form.Loaded+=(o,e)=>form.Start();
                app.Run(form);
            } catch {
                MessageBox.Show("无法打开启动器，请检查程序目录和 Windows 组件。","小笨笨同频 V0.56");
            }
        }
    }
}

internal static class LocalId {
    internal static bool Valid(string s) {
        return Regex.IsMatch(s, @"\Atunnel_(?:[a-z0-9]{4}_)?[a-z0-9]{32}\z");
    }

}

internal sealed partial class TunnelWindow {
    static readonly string Here = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"runtime","P03-Tunnel");
    readonly System.Windows.Threading.DispatcherTimer timer = new System.Windows.Threading.DispatcherTimer();
    readonly ConcurrentQueue<string> events = new ConcurrentQueue<string>();
    Process child;
    ProcessGroup group;
    string proxyDiagnostic="";
    bool stopping, failed;
    // Wrapper observe may take 2 s, then its child wait lasts up to 8 s.
    const long WrapperStopLimit=12000;
    long stopBy;
    string IdText {get{return id.Password.Trim();}}
    void StartSaved(){if(lease!=null)Begin();else Go("Settings");}
    void Invalid(string why){Go("Settings");Inform(why);}
    void Restart(){
        if(!requestedConnection||shutting||stopping||closing||rebinding)return;
        Unlink();Cleanup();Begin();
    }
    void Begin() {
        if(child!=null||stopping||shutting||closing)return;
        foreach(string version in new[]{"P03","P04","P05","P051","P052","P053","P054","P055"}){
            Mutex prior;
            if(Mutex.TryOpenExisting(@"Local\LabMem.SharedFocus."+version+".Gui",out prior)){
                prior.Dispose();
                Invalid("旧版正在运行。请在体验结束后正常关闭旧版，再连接 V0.56。");
                return;
            }
        }
        if (!LocalId.Valid(IdText)) {
            Invalid("连接标识格式有误，请粘贴完整的 Tunnel ID。");
            id.Focus(); id.SelectAll(); return;
        }
        string secret=key.Password.Trim();
        if(secret.Length==0 && lease!=null && scope==IdText){
            try{secret=OpenSecret(lease);}catch{ClearLease();}
        }
        if (secret.Length==0 || secret.Length>4094 || secret.StartsWith("sk-admin",StringComparison.OrdinalIgnoreCase)
            || secret.StartsWith("tunnel_",StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(secret,@"[^\x21-\x7E]")) {
            Invalid("请输入运行密钥，不能使用管理密钥或连接标识。");
            key.Focus(); key.SelectAll(); return;
        }
        try{
            if(remember.IsChecked!=true){ForgetFile();saved=false;}
            if(lease==null||key.Password.Length>0){
                saved=false;ClearLease();scope=IdText;lease=Seal(secret);
            }
        }catch{ShowState("连接异常","Windows 保护密钥失败，请检查当前用户权限。",true);return;}
        requestedConnection=true;authError=false;retryable=false;retryAt=0;
        stopping=failed=false;
        Go("Home");diagnosis="";
        ShowState("正在启动","正在检查客户端和本机服务…");
        string python=FindPython();
        if(python==null){
            requestedConnection=false;Cleanup();DisconnectFocus();
            ShowState("未找到 Python","请安装 Python 3.10+ 并勾选加入 PATH，然后重试。",true);
            return;
        }
        try {
            group=new ProcessGroup();
            var info=new ProcessStartInfo(python,"-I -B -X utf8 p03.py --gui") {
                WorkingDirectory=Here,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true };
            var route=ProxyPolicy.ApplyWindows(info.EnvironmentVariables);
            proxyDiagnostic=route==ProxyRoute.Loopback?"网络：系统本机代理":
                route==ProxyRoute.Explicit?"网络：保留环境代理设置":"网络：未自动设置代理";
            info.EnvironmentVariables["FOCUS_LOCAL"]=Bridge.NewKey();
            child=new Process { StartInfo=info };
            child.OutputDataReceived+=(s,e)=>{ if (s==child && e.Data!=null) events.Enqueue(e.Data); };
            child.ErrorDataReceived+=(s,e)=>{ }; // Never forward raw client diagnostics.
            child.Start();
            group.Attach(child);
            child.BeginOutputReadLine();
            child.BeginErrorReadLine();
            var input=child.StandardInput.BaseStream;
            byte[] bytes=Encoding.UTF8.GetBytes(IdText+"\n"+secret+"\n");
            try { input.Write(bytes,0,bytes.Length); input.Flush(); }
            finally { Array.Clear(bytes,0,bytes.Length); }
            key.Clear();
            timer.Start();
        } catch {
            requestedConnection=false;Cleanup();DisconnectFocus();
            ShowState("无法启动","请确认 Python 和 p03.py 可用，且系统允许创建子进程。",true);
        }
    }
    static string FindPython() {
        string pathEnv=Environment.GetEnvironmentVariable("PATH")??"";
        foreach(string dir in pathEnv.Split(';')){
            if(string.IsNullOrWhiteSpace(dir))continue;
            try{
                string cand=Path.Combine(dir.Trim().Trim('"'),"python.exe");
                if(File.Exists(cand)&&!cand.EndsWith(@"WindowsApps\python.exe",StringComparison.OrdinalIgnoreCase))return cand;
            }catch{}
        }
        string[] roots = new[] {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Python"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Python"),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        };
        foreach(string rootDir in roots){
            if(string.IsNullOrEmpty(rootDir)||!Directory.Exists(rootDir))continue;
            try{
                foreach(string sub in Directory.GetDirectories(rootDir,"Python3*")){
                    string cand=Path.Combine(sub,"python.exe");
                    if(File.Exists(cand))return cand;
                }
            }catch{}
        }
        return null;
    }
    void Fail(string title,string why) {
        failed=true;
        ShowState(title,why,true);
    }
    void RenderStage(string stage) {
        if (stopping || failed || shutting) return;
        string[] parts=stage.Split('|');
        string reason=parts.Length>1 ? parts[1] : "";
        switch(parts[0]) {
            case "checking_local": ShowState("正在准备","检查本机服务与组件…");break;
            case "local_stdio_verified":
            case "doctor_running": ShowState("正在检查连接","本机服务已就绪，正在检查授权配置。");break;
            case "doctor_passed": ShowState("正在连接","本机配置检查已通过。");break;
            case "waiting_for_first_poll": ShowState("正在连接 ChatGPT","正在等待服务回应，配对记录会自动恢复。");break;
            case "ready_and_polled": Online();break;
            case "health_unconfirmed": Offline();break;
            case "health_restored": Online();break;
            case "auth_denied": authError=true; Fail("连接异常","授权被拒绝，请更新密钥或检查访问权限。");break;
            case "doctor_failed": Fail("配置检查失败","请在设置中核对连接标识和运行密钥。");diagnosis="客户端检查 · "+reason;break;
            case "temporary_failure":
            case "client_exited": retryable=true;Fail("隧道已断开",reason);break;
            case "poll_not_verified": retryable=true;Fail("未能确认首次轮询",reason);break;
            case "invalid_tunnel_id_format": Fail("隧道 ID 格式有误","请复制完整 ID。");break;
            case "invalid_runtime_key_input": Fail("运行密钥格式有误","请检查输入。");break;
            case "error": Fail("启动失败",reason=="node_missing"?"未找到 Node.js，请按分发说明检查安装位置。":"请确认已完整解压，程序文件及客户端可用。");diagnosis="启动检查 · "+reason;break;
        }
    }
    void TickStatus() {
        if (child==null) return;
        bool done=child.HasExited;
        if (done&&!stopping) child.WaitForExit(); // Classification needs output only for a non-requested exit.
        string line;
        while (events.TryDequeue(out line)) RenderStage(line);
        if (!done && (!stopping || clock.ElapsedMilliseconds<stopBy)) return;
        if(stopping){
            if(!done)closeNotice+=" 包装器未在等待时间内退出，已结束本次后台进程。";
            CompleteStop();return;
        }
        bool retry=!shutting && !stopping && requestedConnection && !authError && (!failed || retryable);
        Cleanup();
        if(retry){WaitRetry();return;}
        requestedConnection=false;DisconnectFocus();
        if(authError){ClearLease();BlockAuto();Go("Settings");Inform("访问被拒绝，请检查权限或更换运行密钥。",20);}
    }
    async void CompleteStop(){
        var wrapper=child;var ownedGroup=group;
        child=null;group=null;online=false;timer.Stop();
        await System.Threading.Tasks.Task.Run(()=>DisposeProcesses(wrapper,ownedGroup));
        string unused;
        while(events.TryDequeue(out unused)) { }
        FinishStop();
    }
    void FinishStop(){
        stopping=false;
        ShowState("已停止",closeNotice);
        if(exitAfter){closing=true;Dispatcher.BeginInvoke(new Action(Close));}
    }
    void Stop() {
        requestedConnection=false;retryAt=0;
        DisconnectFocus();
        if(child==null){Cleanup();FinishStop();return;}
        stopping=true;
        ShowState("正在停止","正在等待本次后台连接正常退出…");
        stopBy=clock.ElapsedMilliseconds+WrapperStopLimit;
        try { child.StandardInput.Close(); } catch { }
    }
    void Cleanup() {
        online=false;
        timer.Stop();
        var wrapper=child;var ownedGroup=group;
        child=null;group=null;
        DisposeProcesses(wrapper,ownedGroup);
        string discard;
        while(events.TryDequeue(out discard)) { }
    }
    static void DisposeProcesses(Process wrapper,ProcessGroup ownedGroup){
        if(wrapper!=null)try{wrapper.StandardInput.Close();}catch{}
        if(ownedGroup!=null)ownedGroup.Dispose();
        if(wrapper==null)return;
        try{
            if(wrapper.WaitForExit(1000)){
                string runDir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LabMem","SharedFocus056","run");
                foreach(string baseDir in new[]{runDir,Here}){
                    string health=Path.Combine(baseDir,"health-"+wrapper.Id+".url");
                    if(File.Exists(health))File.Delete(health);
                }
            }
        }catch{}
        finally{wrapper.Dispose();}
    }
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e){
        if(!closing&&(requestedConnection||shutting||stopping||child!=null)){
            e.Cancel=true;exitAfter=true;
            if(!shutting&&!stopping)Shutdown();
            return;
        }
        closing=true;EndFocus();timer.Stop();
        if(child!=null)Cleanup();
        ClearLease();key.Clear();id.Clear();
        base.OnClosing(e);
    }
}
