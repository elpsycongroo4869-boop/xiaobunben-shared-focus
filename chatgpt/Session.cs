using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Controls;

internal sealed partial class TunnelWindow {
    static readonly string Vault=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LabMem","SharedFocus056","runtime-v56.dpapi");
    static byte[] Seal(string value){
        var data=Encoding.UTF8.GetBytes(value);
        try{return ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser);}
        finally{Array.Clear(data,0,data.Length);}
    }
    static string OpenSecret(byte[] value){
        byte[] data=ProtectedData.Unprotect(value,null,DataProtectionScope.CurrentUser);
        try{return Encoding.UTF8.GetString(data);}
        finally{Array.Clear(data,0,data.Length);}
    }
    byte[] lease;
    PasswordBox id,key;CheckBox remember;
    bool saved,requestedConnection,retryable,authError;
    long retryAt;
    int attempts;
    string scope="",verifiedScope="";
    static readonly string directory=Path.GetDirectoryName(Vault);
    static readonly string blockedFile=Vault+".off";
    void InitVault(){
        id.Password="";
        if(File.Exists(blockedFile))return;
        var file=Vault;
        if(!File.Exists(file))return;
        try{
            string[] parts=OpenSecret(File.ReadAllBytes(file)).Split('\n');
            if(parts.Length!=2||!LocalId.Valid(parts[0])||String.IsNullOrWhiteSpace(parts[1]))throw new InvalidDataException();
            verifiedScope=scope=id.Password=parts[0];lease=Seal(parts[1]);saved=true;
        }catch{diagnosis="无法读取本机保存的授权，请重新输入。";}
    }
    void BlockAuto(){
        saved=false;
        try{Directory.CreateDirectory(directory);File.WriteAllText(blockedFile,"");}
        catch{diagnosis="无法保存停用标记，请检查本机文件权限。";}
    }
    void ForgetFile(){Directory.CreateDirectory(directory);File.WriteAllText(blockedFile,"");if(File.Exists(Vault))File.Delete(Vault);}
    void Forget(){
        // Editing the form never changes the account targeted by a destructive action.
        string target=verifiedScope;
        bool known=LocalId.Valid(target);
        Ask(known?"忘记上次已授权连接的本机密钥和所有配对？未保存的输入和旧版本不受影响。":
            "尚未确认连接。仅忘记本机密钥，保留各对话的配对。","忘记本机授权",()=>{
            if(requestedConnection||child!=null)return;
            try{
                ForgetFile();ClearLease();saved=false;remember.IsChecked=false;key.Clear();
                if(known){
                    string name;
                    using(var h=SHA256.Create())name=BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(target))).Replace("-","").ToLowerInvariant();
                    string folder=Path.Combine(directory,name);Directory.CreateDirectory(folder);
                    File.WriteAllText(Path.Combine(folder,"cards-v3.json"),"{\"next\":1,\"entries\":[],\"revoked\":[]}",new UTF8Encoding(false));
                }
                verifiedScope="";
                Inform(known?"已忘记上次授权的连接，旧版本不受影响。":"已忘记密钥，未更改对话配对。");
            }catch{Inform("未能完整删除，请检查文件权限。");}
        });
    }
    void ClearLease(){if(lease!=null)Array.Clear(lease,0,lease.Length);lease=null;scope="";}
    void Persist(){
        if((saved&&File.Exists(Vault))||remember.IsChecked!=true||lease==null)return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(Vault));
            string tmp=Vault+"."+Guid.NewGuid().ToString("N");
            File.WriteAllBytes(tmp,Seal(scope+"\n"+OpenSecret(lease)));
            if(File.Exists(Vault))File.Replace(tmp,Vault,null);else File.Move(tmp,Vault);
            if(File.Exists(blockedFile))File.Delete(blockedFile);
            saved=true;
        }catch{saved=false;Inform("密钥未能保存，本次仍可使用。");}
    }
    void WaitRetry(){
        Unlink();
        int sec=Math.Min(30,1<<Math.Min(++attempts,5));
        retryAt=clock.ElapsedMilliseconds+sec*1000;
        ShowState("重连中","连接中断，"+sec+" 秒后自动重试。");
    }
    void Offline(){
        Unlink();
        ShowState("重连中","正在等待网络或隧道恢复，将自动继续。");
    }
    void Online(){
        verifiedScope=scope;online=true;authError=false;attempts=0;retryAt=0;queryAt=0;Persist();
        ShowState("已连接","正在恢复已授权的同频卡片。");
    }
}
