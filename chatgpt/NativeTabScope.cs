using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

// This reads the chosen window's native chrome only. No accessible names, URLs, content,
// coordinates from the tab strip, or tab identifiers leave this process or go to disk.
internal sealed class NativeTabScope {
    internal const string WindowOnly="independent-window";
    readonly AutomationElement strip;
    readonly SelectionPattern selection;
    readonly string stripId;
    readonly int pid;
    // An unavailable cached provider is not rebuilt into a weaker policy.
    readonly object selectionGate=new object();
    NativeTabScope(AutomationElement strip,SelectionPattern selection,string stripId,int pid){
        this.strip=strip;this.selection=selection;this.stripId=stripId;this.pid=pid;
    }
    internal static string Token(AutomationElement element){
        int[] id=element.GetRuntimeId();
        return id==null||id.Length==0?null:String.Join(".",id);
    }
    static bool TabCapableProcess(int pid){
        try{
            using(var process=Process.GetProcessById(pid)){
                var n=process.ProcessName.ToLowerInvariant();
                return n=="chrome"||n=="msedge"||n=="brave"||n=="chromium"||n=="firefox"||
                    n=="waterfox"||n=="opera"||n=="vivaldi"||n=="zen"||n=="arc"||n=="thorium"||n=="browser";
            }
        }catch{return true;}
    }
    // A nonbrowser window with no native strip and no document can retain the legacy one-window mode.
    // A web window never falls back when its provider is incomplete, hidden, or ambiguous.
    internal static bool TryCapture(IntPtr hwnd,int pid,out NativeTabScope scope,out string token){
        scope=null;token=null;
        try{
            var root=AutomationElement.FromHandle(hwnd);
            if(root==null||root.Current.ProcessId!=pid)return false;
            var work=new Queue<Tuple<AutomationElement,int>>();
            work.Enqueue(Tuple.Create(root,0));
            var walk=TreeWalker.ControlViewWalker;
            AutomationElement tab=null;
            SelectionPattern tabSelection=null;
            bool document=false, uncertain=false;
            int visited=0;
            while(work.Count>0){
                if(++visited>240)return false;
                var entry=work.Dequeue();var e=entry.Item1;var type=e.Current.ControlType;
                if(type==ControlType.Document){document=true;continue;} // never traverse a web page
                if(type==ControlType.Tab){
                    object pattern;
                    if(tab!=null||e.Current.ProcessId!=pid||
                        !e.TryGetCurrentPattern(SelectionPattern.Pattern,out pattern))return false;
                    tab=e;tabSelection=(SelectionPattern)pattern;
                    continue;
                }
                if(entry.Item2>=9){uncertain=true;continue;}
                for(var child=walk.GetFirstChild(e);child!=null;child=walk.GetNextSibling(child)){
                    if(work.Count>240)return false;
                    work.Enqueue(Tuple.Create(child,entry.Item2+1));
                }
            }
            if(tab==null){
                if(document||uncertain||TabCapableProcess(pid))return false;
                token=WindowOnly;return true;
            }
            string group=Token(tab);
            if(group==null)return false;
            var result=new NativeTabScope(tab,tabSelection,group,pid);
            token=result.CurrentToken();
            if(token==null)return false;
            scope=result;return true;
        }catch(ElementNotAvailableException){return false;}
         catch(InvalidOperationException){return false;}
         catch(COMException){return false;}
    }
    internal string CurrentToken(){
        // Do not let overlapping provider calls mistake stale completions for a fresh selection.
        var elapsed=Stopwatch.StartNew();
        if(!Monitor.TryEnter(selectionGate,45))return null;
        try{
            if(strip.Current.ProcessId!=pid||strip.Current.IsOffscreen||Token(strip)!=stripId)return null;
            var selected=selection.Current.GetSelection();
            if(selected==null||selected.Length!=1)return null;
            var item=selected[0];
            if(item.Current.ControlType!=ControlType.TabItem||item.Current.ProcessId!=pid||item.Current.IsOffscreen)
                return null;
            var parent=TreeWalker.ControlViewWalker.GetParent(item);
            if(parent==null||Token(parent)!=stripId)return null;
            string id=Token(item);
            return id==null||elapsed.ElapsedMilliseconds>750?null:"t:"+stripId+"/"+id;
        }catch(ElementNotAvailableException){return null;}
         catch(InvalidOperationException){return null;}
         catch(COMException){return null;}
        finally{Monitor.Exit(selectionGate);}
    }
}
