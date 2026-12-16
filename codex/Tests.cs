using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Web.Script.Serialization;
internal static class Tests {
    static int n;
    static void Check(bool it,string label){
        if(!it)throw new Exception(label);
        Console.WriteLine("PASS "+(++n)+" "+label);
    }
    static string Input(string id){return "{\"hook_event_name\":\"UserPromptSubmit\",\"session_id\":\""+id+
        "\",\"turn_id\":\"test-turn\",\"prompt\":\"DO NOT ECHO TEST PROMPT\",\"transcript_path\":\"DO NOT READ\"}";}
    static string Parsed(string s){return Program.HookSession(new StringReader(s));}
    static Program.Snapshot Sample(long captured){
        return new Program.Snapshot{Captured=captured,Hwnd=581,Pid=192,Position=37.25,View=8.5,
            DocumentId="190.290",ProcessStarted=123450000};
    }
    static int Main(){
        try{return Run();}catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 1;}
    }
    static int Run(){
        string session=Guid.NewGuid().ToString("D"),other=Guid.NewGuid().ToString("D");
        Check(Parsed(Input(session))==session,"official event selects exact session only");
        Check(Parsed(Input(session).Replace("UserPromptSubmit","PreToolUse"))==null,"wrong event ignored");
        Check(Parsed(Input("a/b"))==null,"malformed scope rejected");
        Check(Parsed(Input(session).Replace("test-turn",""))==null,"missing actual turn ignored");
        Check(Parsed(new string('x',1048577))==null,"oversized malformed input ignored");
        var sample=Sample(Stopwatch.GetTimestamp());
        var text=Program.Format(sample);
        Check(text.Contains("\"hookEventName\":\"UserPromptSubmit\"")&&text.Contains("\"additionalContext\":")&&
            text.Contains("37.25%")&&text.Contains("8.5%")&&!text.Contains("581")&&!text.Contains("190.290")&&!text.Contains("DO NOT ECHO"),"official output with geometry only");
        Check(Program.Format(Sample(Stopwatch.GetTimestamp()-Stopwatch.Frequency*13))==null,"stale snapshot never formatted");
        Check(Program.Format(Sample(Stopwatch.GetTimestamp()+Stopwatch.Frequency))==null,"future snapshot rejected");
        sample.View=Double.NaN;Check(Program.Format(sample)==null,"invalid shape produces neither context nor icon");
        sample=Sample(Stopwatch.GetTimestamp());sample.Position=70;sample.View=5;
        text=Program.Format(sample);
        Check(text.Contains("距底约 5.7 屏")&&text.Contains("📶")&&text.Contains("不要沿用历史"),
            "70% position and 5% viewport: 5.7 screens, fresh-turn badge only");
        sample.Position=100;
        text=Program.Format(sample);
        Check(text.Contains("已到底部（距底 0 屏）")&&text.Contains("📶"),"exact bottom is zero");
        sample.Position=99.999;sample.View=0.001;
        text=Program.Format(sample);
        var envelope=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(text);
        var output=(Dictionary<string,object>)envelope["hookSpecificOutput"];
        string context=(string)output["additionalContext"];
        Check(context.Contains("距底约 1.0 屏")&&context.Contains("<100")&&!context.Contains("已到底部"),
            "near 100% on a very tall document may still be a screen from bottom");
        sample.Position=99.99;sample.View=5;
        text=Program.Format(sample);
        Check(text.Contains("距底不足 0.1 屏（未到底）")&&!text.Contains("距底 0 屏"),
            "nonzero near-bottom distance does not round to exact bottom");
        sample.View=Double.Epsilon;
        Check(Program.Format(sample)==null,"unrepresentable inferred extent emits no icon or context");
        sample=Sample(Stopwatch.GetTimestamp());
        using(var server=Program.CreatePipe(session)){
            bool collided=false;try{using(var duplicate=Program.CreatePipe(session)){}}catch(IOException){collided=true;}catch(UnauthorizedAccessException){collided=true;}
            Check(collided,"same ID cannot arm a conflicting concurrent source");
            Check(Program.Receive(other)==null,"another session cannot read or consume this sample");
            var service=Task.Run(()=>{using(server){return Program.ServeOne(server,()=>sample,1500);}});
            var read=Program.Receive(session);
            Check(read!=null&&read.Position==37.25&&service.Result,"real Windows one-shot pipe accepts matching session");
            Check(Program.Receive(session)==null,"second submit cannot reuse consumed sample");
        }
        using(var server=Program.CreatePipe(session)){
            var service=Task.Run(()=>{using(server){return Program.ServeOne(server,()=>null,1500);}});
            Check(Program.Receive(session)==null&&!service.Result,"lost focus or scope returns no geometry");
        }
        using(var server=Program.CreatePipe(session)){
            Check(!Program.ServeOne(server,()=>sample,50),"no submit leaves no watcher or stored snapshot");
        }
        Console.WriteLine("PASS "+n+"/"+n);return 0;
    }
}