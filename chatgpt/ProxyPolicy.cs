using System;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using Microsoft.Win32;

internal enum ProxyRoute { Unchanged, Explicit, Loopback }

internal static class ProxyPolicy {
    static bool Has(string value){return !String.IsNullOrWhiteSpace(value);}
    static bool Explicit(StringDictionary env){return env.ContainsKey("HTTP_PROXY")||env.ContainsKey("HTTPS_PROXY")||env.ContainsKey("ALL_PROXY");}
    static bool Available(IPEndPoint[] endpoints,IPAddress address,int port){
        return endpoints.Any(entry=>entry.Port==port&&(entry.Address.Equals(address)||
            (address.Equals(IPAddress.Loopback)&&entry.Address.Equals(IPAddress.Any))||
            (address.Equals(IPAddress.IPv6Loopback)&&entry.Address.Equals(IPAddress.IPv6Any))));
    }
    internal static ProxyRoute Configure(StringDictionary env,bool enabled,string settings,bool pac,IPEndPoint[] endpoints){
        if(Explicit(env))return ProxyRoute.Explicit;
        if(!enabled||pac||!Has(settings)||endpoints==null)return ProxyRoute.Unchanged;
        // Support an unambiguous HTTP loopback endpoint. Do not parse/evaluate PAC, remote, socks or credentialed URLs.
        var m=Regex.Match(settings.Trim(),@"\A(?:http://)?(127[.]0[.]0[.]1|localhost|\[::1\]):([0-9]{1,5})/?\z",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        int port;
        if(!m.Success||!Int32.TryParse(m.Groups[2].Value,NumberStyles.None,CultureInfo.InvariantCulture,out port)||
            port<1||port>65535)return ProxyRoute.Unchanged;
        string host=m.Groups[1].Value;
        bool ipv4=(host=="127.0.0.1"||host.Equals("localhost",StringComparison.OrdinalIgnoreCase))&&
            Available(endpoints,IPAddress.Loopback,port);
        bool ipv6=(host=="[::1]"||host.Equals("localhost",StringComparison.OrdinalIgnoreCase))&&
            Available(endpoints,IPAddress.IPv6Loopback,port);
        if(!ipv4&&!ipv6)return ProxyRoute.Unchanged;
        string value="http://"+(ipv4?"127.0.0.1":"[::1]")+":"+port.ToString(CultureInfo.InvariantCulture);
        env["HTTP_PROXY"]=value;env["HTTPS_PROXY"]=value;
        // Preserve even an explicitly empty bypass setting; only fill a missing one.
        if(!env.ContainsKey("NO_PROXY"))env["NO_PROXY"]="localhost,127.0.0.1,::1";
        return ProxyRoute.Loopback;
    }
    internal static ProxyRoute ApplyWindows(StringDictionary env){
        if(Explicit(env))return ProxyRoute.Explicit;
        try{
            using(var settings=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings",false)){
                if(settings==null||!Object.Equals(settings.GetValue("ProxyEnable",0),1))return ProxyRoute.Unchanged;
                bool pac=Has(settings.GetValue("AutoConfigURL",null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string);
                if(pac)return ProxyRoute.Unchanged;
                var value=settings.GetValue("ProxyServer",null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                return Configure(env,true,value,false,IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners());
            }
        }catch(System.Security.SecurityException){return ProxyRoute.Unchanged;}
         catch(UnauthorizedAccessException){return ProxyRoute.Unchanged;}
         catch(System.IO.IOException){return ProxyRoute.Unchanged;}
         catch(NetworkInformationException){return ProxyRoute.Unchanged;}
    }
}
