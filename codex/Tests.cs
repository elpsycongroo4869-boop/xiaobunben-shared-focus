using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Threading.Tasks;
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
        sample.View=Double.NaN;Check(Program.Format(sample)==null,"invalid shape ignored");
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