// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace MihomoLite {
public static partial class Engine {
    public static bool Admin=>new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
    public static string Gui=>Path.Combine(Home,"MihomoLite.exe");
    static Runtime Fresh() {
        var l=new TcpListener(IPAddress.Loopback,0); l.Start(); int port=((IPEndPoint)l.LocalEndpoint).Port;l.Stop();
        return new Runtime{Api=port,Key=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N")};
    }
    [DllImport("kernel32.dll",SetLastError=true)]static extern IntPtr OpenProcess(int access,bool inherit,int pid);
    [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetProcessTimes(IntPtr h,out long start,out long end,out long kernel,out long user);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern bool QueryFullProcessImageName(IntPtr h,int flags,System.Text.StringBuilder path,ref int length);
    public static bool Alive(Runtime r,bool checkFullPath=false){
        if(r.Pid==0)return false;
        var h=OpenProcess(0x1000,false,r.Pid);
        if(h==IntPtr.Zero){
            int error=Marshal.GetLastWin32Error();
            if(error==87)return false;
            throw new Exception("无法读取内核状态，请以管理员身份重新打开。");
        }
        try{
            if(!GetProcessTimes(h,out long start,out long end,out long kernel,out long user))throw new Exception("无法验证内核启动时间。");
            if(end!=0||DateTime.FromFileTimeUtc(start).Ticks!=r.Created)return false;
            var name=new System.Text.StringBuilder(32768);int n=name.Capacity;
            if(!QueryFullProcessImageName(h,0,name,ref n))throw new Exception("无法核对内核程序。");
            if(checkFullPath)return KnownCorePath(name.ToString());
            return Path.GetFileName(name.ToString()).Equals("mihomo.exe",StringComparison.OrdinalIgnoreCase);
        }finally{CloseHandle(h);}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Startup { public int size; public IntPtr reserved,desktop,title; public int x,y,w,h,cols,rows,fill,flags;public short show,bytes;public IntPtr data,input,output,error; }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcInfo { public IntPtr process,thread;public int pid,tid; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string app,System.Text.StringBuilder cmd,IntPtr proc,IntPtr thr,bool inherit,int flags,IntPtr env,string cwd,ref Startup si,out ProcInfo pi);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
    // Do not let a long-lived core or tray process retain the CLI's standard streams.
    public static Process Detached(string file,string arguments,string dir){
        var si=new Startup{size=Marshal.SizeOf(typeof(Startup))};ProcInfo info;
        var cmd=new System.Text.StringBuilder("\""+file+"\" "+arguments);
        if(!CreateProcess(file,cmd,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,dir,ref si,out info))throw new System.ComponentModel.Win32Exception();
        try{return Process.GetProcessById(info.pid);}finally{CloseHandle(info.thread);CloseHandle(info.process);}
    }
    static Process Spawn(string dir,string file,bool test=false,StartupTrace trace=null){
        var psi=new ProcessStartInfo(Exe,(test?"-t ":"")+"-d \""+dir+"\" -f \""+Path.Combine(dir,file)+"\""){
            WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=test,RedirectStandardError=test};
        if(trace!=null)return trace.Start(psi);
        if(test){psi.StandardOutputEncoding=Utf;psi.StandardErrorEncoding=Utf;return Process.Start(psi);}
        return Detached(Exe,psi.Arguments,dir);
    }
    static void Kill(Process p){
        if(!p.HasExited){p.Kill();if(!p.WaitForExit(5000))throw new Exception("内核仍在退出，请稍后重试。");}
    }
    static Map Api(Runtime r,string route,string method="GET",object body=null,int timeout=2000){
        var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+r.Api+route);
        req.Proxy=null;req.Method=method;req.KeepAlive=false;req.AllowAutoRedirect=false;
        req.Timeout=timeout;req.ReadWriteTimeout=timeout;req.Headers["Authorization"]="Bearer "+r.Key;
        if(body!=null){
            byte[] data=Utf.GetBytes(Json(body));req.ContentType="application/json";req.ContentLength=data.Length;
            using(var w=req.GetRequestStream())w.Write(data,0,data.Length);
        }
        try{
            using(var res=(HttpWebResponse)req.GetResponse())using(var reader=new StreamReader(res.GetResponseStream(),Utf)){
                string text=reader.ReadToEnd();
                return text.Length==0?new Map():Codec().Deserialize<Map>(text);
            }
        }catch(WebException e){
            using(var res=e.Response as HttpWebResponse){
                if(res!=null){
                    int code=(int)res.StatusCode;
                    string hint=code==401?"控制密钥已失效，请重启内核。":code==400?"请运行 mhctl check 检查节点和分流配置。":"请刷新状态，若反复失败请重启内核。";
                    throw new Exception("内核拒绝 "+method+" "+route+"（HTTP "+code+"）。"+hint);
                }
                throw new Exception("无法访问内核控制端口 "+r.Api+"（"+e.Status+"）。请稍后刷新，若仍未响应请重启内核。");
            }
        }
    }
    static Map Ready(Runtime r,Process p,StartupTrace trace=null){
        var watch=Stopwatch.StartNew();string last="";
        while(watch.ElapsedMilliseconds<20000){
            trace?.Drain();
            if(p.HasExited)throw new Exception("内核启动时退出（退出码 "+p.ExitCode+"）。请运行 mhctl check 校验配置，并检查端口占用。");
            try{return Api(r,"/configs","GET",null,600);}catch(Exception e){last=e.Message;Thread.Sleep(90);}
        }
        throw new Exception("等待内核就绪超过 20 秒。请检查网络、远程规则集和控制端口。\n"+last);
    }
    static string[] Discover(string text){
        var r=Fresh();string dir=PathOf("parse-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try{
            File.WriteAllText(Path.Combine(dir,"input.txt"),text,Utf);
            var cfg=new Map{{"external-controller","127.0.0.1:"+r.Api},{"secret",r.Key},{"log-level","silent"},
                {"proxy-providers",new Map{{"Pool",new Map{{"type","file"},{"path","./input.txt"}}}}},
                {"proxy-groups",new[]{new Map{{"name","List"},{"type","select"},{"use",new[]{"Pool"}}}}}};
            File.WriteAllText(Path.Combine(dir,"probe.json"),Json(cfg),Utf);
            using(var p=Spawn(dir,"probe.json")){
                try {
                    Ready(r,p);
                    for(int i=0;i<20;i++){
                        var src=Api(r,"/providers/proxies/Pool");
                        if(src.TryGetValue("proxies",out var found)&&found is IEnumerable values){
                            var names=values.Cast<Map>().Select(v=>v["name"].ToString()).ToArray();
                            if(names.Length>0)return names;
                        }
                        Thread.Sleep(100);
                    }
                    throw new Exception("内核未识别到节点，请检查分享链接。");
                }finally{Kill(p);}
            }
        }finally{
            foreach(string f in new[]{"input.txt","probe.json","cache.db"})File.Delete(Path.Combine(dir,f));
            if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
        }
    }
    static void Prepare() {
        foreach(string item in new[]{"geosite.dat","geoip.metadb","country.mmdb"}){
            string src=Path.Combine(Home,"data",item);
            if(!File.Exists(PathOf(item))&&File.Exists(src))File.Copy(src,PathOf(item));
        }
    }
    static void Validate(string json){
        Prepare();
        Write("check.json",json);
        try{
            using(var p=Spawn(Dir,"check.json",true)){
                var output=p.StandardOutput.ReadToEndAsync();var err=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(25000)){Kill(p);throw new Exception("配置校验超时。请检查外部规则集。");}
                if(p.ExitCode!=0){
                    string reason=(output.Result+"\n"+err.Result).Split('\n').FirstOrDefault(l=>l.Contains("level=fatal")||l.Contains("level=error"))??"配置未通过 mihomo -t。";
                    int start=reason.IndexOf("msg=");if(start>=0)reason=reason.Substring(start+4);
                    if(reason.Contains("://")||reason.Length>230||System.Text.RegularExpressions.Regex.IsMatch(reason,"password|uuid|secret|token|private-key",System.Text.RegularExpressions.RegexOptions.IgnoreCase))reason="请检查节点参数、规则和策略组引用。";
                    throw new Exception("内核配置校验失败，未保存。\n"+reason);
                }
            }
        }finally{File.Delete(PathOf("check.json"));}
    }
    static void Verify(Settings s,Runtime r,Map first=null,StartupTrace trace=null){
        var c=first??Api(r,"/configs");
        var watch=Stopwatch.StartNew();
        while(true){
            trace?.Drain();
            var tun=ReadTun(c,r);
            string mode=Convert.ToString(c["mode"]);int port=Convert.ToInt32(c["mixed-port"]);
            string issue=null;
            if(mode!=s.Mode)issue="流量模式应为 "+s.Mode+"，内核返回 "+mode+"。请重新选择方案并重启内核。";
            else if(port!=s.Port)issue="混合端口应为 "+s.Port+"，内核返回 "+port+"。请检查端口占用或在概览修改端口。";
            else if(s.Tun&&!tun.Enabled)issue="TUN 启动失败。已请求开启 "+r.Device+"（"+s.Stack+"），内核返回关闭。";
            else if(!s.Tun&&tun.Enabled)issue="已请求关闭 TUN，但内核仍在使用 "+tun.Device+"。请以管理员身份停止内核后再启动。";
            else if(s.Tun&&tun.Stack!=s.Stack)issue="TUN 协议栈应为 "+s.Stack+"，内核返回 "+tun.Stack+"。请重新选择协议栈并重启内核。";
            else if(s.Tun&&!tun.Up)issue=tun.Problem;
            if(issue==null)break;
            if(watch.ElapsedMilliseconds>=(s.Tun?5000:1500)||trace?.Reason().Contains("Start TUN listening error")==true){
                if(s.Tun&&!tun.Enabled&&trace==null)issue+="\n"+TunHint("");
                throw new Exception(issue);
            }
            Thread.Sleep(140);c=Api(r,"/configs");
        }
        bool ok=false;
        for(int i=0;i<25;i++){
            if(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(ep=>ep.Port==s.Port && ep.Address.Equals(IPAddress.Loopback))){ok=true;break;}
            Thread.Sleep(80);
        }
        if(!ok)throw new Exception("内核未监听 127.0.0.1:"+s.Port+"。请释放此端口，或在概览修改混合端口。");
    }
    static void Apply(string json,Runtime r){
        Api(r,"/configs?force=true","PUT",new {payload=json},30000);
    }
    static void PortFree(int port) {
        if(port<1024||port>65535)throw new Exception("端口范围为 1024 到 65535。");
        var ips=IPGlobalProperties.GetIPGlobalProperties();
        bool Busy(IPEndPoint ep)=>ep.Port==port&&(ep.Address.Equals(IPAddress.Loopback)||ep.Address.Equals(IPAddress.Any)||ep.Address.Equals(IPAddress.IPv6Any));
        string protocol=ips.GetActiveTcpListeners().Any(Busy)?"TCP":ips.GetActiveUdpListeners().Any(Busy)?"UDP":null;
        if(protocol!=null)throw new Exception(protocol+" 端口 "+port+" 已占用。请关闭占用该端口的应用，或在概览点击端口旁的铅笔更换混合端口。");
    }
    static void NeedNode(Settings s){
        if(s.Selected==""&&s.Mode!="direct"&&(s.Mode=="global"||EffectiveFallback(s)=="proxy"||ActiveKeys(s).Any(k=>s.Routes[k]=="proxy")))throw new Exception("请先导入节点并选择默认代理。");
    }
    static void CleanLinks(Settings s){
        string keep=Alive(RunInfo())&&s.Profile!=""&&s.Kind.EndsWith("分享链接")?"links-"+Hash(Data(s).Links)+".txt":"";
        foreach(string file in Directory.EnumerateFiles(Dir,"links-*.txt")){
            if(Path.GetFileName(file)!=keep&&System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(file),@"^links-[A-F0-9]{24}\.txt$"))try{File.Delete(file);}catch(IOException){}
        }
    }
    public static Settings Commit(Settings s,bool checkOnly=false){
        var before=Load();
        if(before.Revision!=s.Revision)throw new Exception("设置已在其他窗口修改。请刷新后重试。");
        var rt=RunInfo(); bool running=Alive(rt);
        if(!running&&s.Tun)throw new Exception("请先启动内核，再开启 TUN。");
        foreach(var p in Plans(s))Reconcile(p);
        ValidatePlans(s);
        if(!running)rt=Fresh();
        if(s.Port!=before.Port){
            if(OwnProxy())throw new Exception("请先关闭本程序的系统代理，再修改端口。");
            PortFree(s.Port);
        }
        if(running){
            NeedNode(s);
            if((s.Tun!=before.Tun||s.Tun&&s.Stack!=before.Stack)&&!Admin)throw new Exception("切换 TUN 或其协议栈需要管理员权限。请在首页以管理员身份重新打开。");
        }
        if(checkOnly&&!running){var next=Options();s.Tun=next.Tun;s.Stack=next.Stack;}
        string json=Json(Generate(s,rt));
        try{
            Validate(json);
            if(checkOnly)return s;
            // Reloading a non-elevated process cannot grant it permission to create a TUN interface.
            if(running&&s.Tun&&!rt.Elevated){
                Restart(before);rt=RunInfo();json=Json(Generate(s,rt));
            }
            try {
                if(running){
                    Apply(json,rt);Verify(s,rt);
                    Write("active.json",json);
                }
                s.Revision++;
                Write("settings.json",Json(s));
            }catch(Exception error){
                if(running){
                    try{var old=Json(Generate(before,rt));Apply(old,rt);Verify(before,rt);Write("active.json",old);}
                    catch{throw new Exception("应用失败，回滚也未完成。请停止内核并重新启动。"+error.Message);}
                }
                throw;
            }
            return s;
        }finally{CleanLinks(Load());}
    }
    static void ClearTun(){
        var s=Load();
        if(s.Tun){s.Tun=false;s.Revision++;Write("settings.json",Json(s));}
    }
    static void Launch(Settings s){
        NeedNode(s);
        if(s.Tun&&!Admin)throw new Exception("TUN 需要管理员权限，请在首页以管理员身份重新打开。");
        PortFree(s.Port);
        var r=Fresh();
        if(s.Tun)r.Device=AvailableDevice();
        try{LaunchCore(s,r);}
        catch(Exception first) when(s.Tun&&first.Message.Contains("Start TUN listening error")&&DeviceConflict(first.Message)){
            // Windows can keep an adapter reservation even after it disappears from enumeration.
            var retry=Fresh();retry.Device=AvailableDevice(r.Device);
            try{LaunchCore(s,retry);}
            catch(Exception second){throw new Exception("已避开网卡 "+r.Device+" 并重试。\n"+second.Message,second);}
        }
    }
    static void LaunchCore(Settings s,Runtime r){
        string json=Json(Generate(s,r));Validate(json);
        Write("active.json",json);
        try{
            using(var trace=new StartupTrace())
            using(var p=Spawn(Dir,"active.json",trace:trace)){
                try {
                    r.Pid=p.Id;r.Created=p.StartTime.ToUniversalTime().Ticks;r.Elevated=Admin;
                    Verify(s,r,Ready(r,p,trace),trace);
                    Write("runtime.json",Json(r));
                }catch(Exception e){
                    string reason="";
                    try{
                        reason=trace.Reason();
                        if(s.Tun&&!p.HasExited)ReleaseTun(r);
                    }finally{Kill(p);}
                    string detail=reason==""?"":"\n内核报告 "+reason;
                    if(e.Message.StartsWith("TUN 启动失败")||reason.Contains("Start TUN listening error"))detail+="\n"+TunHint(reason);
                    throw new Exception(e.Message+detail,e);
                }
            }
        }catch{File.Delete(PathOf("active.json"));throw;}
    }
    static void StopCore(){
        var rt=RunInfo();
        if(Alive(rt)&&rt.Elevated&&!Admin)throw new Exception("内核以管理员权限运行，请在管理员终端或托盘中停止。");
        ProxyOff();
        if(Alive(rt)){
            using(var p=Process.GetProcessById(rt.Pid)){
                if(!Alive(rt,true))
                    throw new Exception("内核路径不匹配，已取消停止操作。");
                if(Load().Tun)ReleaseTun(rt);
                Kill(p);
            }
        }
        File.Delete(PathOf("runtime.json"));File.Delete(PathOf("active.json"));CleanLinks(Load());
    }
    public static void Recover(){
        if(!File.Exists(PathOf("startup.json")))SaveOptions(Options());
        if(!Alive(RunInfo())){ProxyOff();File.Delete(PathOf("runtime.json"));File.Delete(PathOf("active.json"));ClearTun();CleanLinks(Load());}
    }
    public static object Status(){
        var s=Load();var r=RunInfo();bool running=Alive(r);
        var info=new Map{{"running",running},{"mode",s.Mode},{"tun",s.Tun},{"stack",s.Stack},{"systemProxy",OwnProxy()},{"port",s.Port},
            {"selected",s.Selected},{"preset",s.Preset},{"fallback",s.Fallback},{"routes",s.Routes.Count},{"nodes",s.Nodes.Length},{"groups",s.Groups.Length},{"sourceRules",s.Rules},{"source",s.Kind},{"updated",s.Stamp},{"revision",s.Revision},{"admin",Admin}};
        bool adminLogin=AdminLogin();info["adminAutoStart"]=adminLogin;info["autoStart"]=adminLogin||PortableLogin();info["active"]=ActiveLabel(s);info["plan"]=s.Plan;info["preset"]=EffectivePreset(s);info["fallback"]=EffectiveFallback(s);info["tun"]=running&&s.Tun;
        info["ruleSets"]=s.Sets.Count;info["enabledSets"]=s.Sets.Count(x=>x.Enabled);info["order"]=s.ByGroup?"group":"specific";
        info["routes"]=s.Routes.Count;info["chains"]=s.Chains.Count;
        var next=Options();
        info["startSystem"]=next.Proxy;info["startTun"]=next.Tun;info["startStack"]=next.Stack;info["resumeCore"]=next.Resume;
        info["pendingRestart"]=running&&(next.Proxy!=OwnProxy()||next.Tun!=s.Tun||next.Tun&&next.Stack!=s.Stack);
        if(!running)info["stack"]=next.Stack;
        if(running){
            var c=Api(r,"/configs");var tun=InspectTun(r,s,c);
            info["liveMode"]=c["mode"];info["liveTun"]=tun.Enabled;info["pid"]=r.Pid;
            info["liveStack"]=tun.Stack;info["tunDevice"]=tun.Device;info["tunReady"]=tun.Active;info["coreAdmin"]=r.Elevated;
            info["tunProblem"]=tun.Problem;
            info["pendingRestart"]=next.Proxy!=OwnProxy()||tun.Pending(s,next);
            info["global"]=Api(r,"/proxies/GLOBAL")["now"];
        }
        return info;
    }
    public static string[] Members(Profile f,string group) {
        var g=f.Groups.FirstOrDefault(x=>Name(x)==group);
        if(g==null||Convert.ToString(g["type"])!="select"||!g.ContainsKey("proxies"))return new string[0];
        return ((IEnumerable)g["proxies"]).Cast<string>().ToArray();
    }
    public static void Pick(Settings s,string group,string name) {
        if(!Members(Data(s),group).Contains(name))throw new Exception("请选择该手动策略组中的有效成员。");
        s.Selections[group]=name;
    }
    public static object LiveRules(){
        var r=RunInfo();if(!Alive(r))throw new Exception("请先启动内核。");
        return Api(r,"/rules")["rules"];
    }
    [DllImport("wininet.dll",SetLastError=true)]static extern bool InternetSetOption(IntPtr h,int opt,IntPtr buf,int len);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr h,int m,IntPtr w,string param,int flags,int timeout,out IntPtr result);
    const string KeyPath=@"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
    static void NotifyProxy(){
        InternetSetOption(IntPtr.Zero,39,IntPtr.Zero,0);InternetSetOption(IntPtr.Zero,37,IntPtr.Zero,0);
        IntPtr dummy;SendMessageTimeout((IntPtr)0xffff,26,IntPtr.Zero,"Internet Settings",2,300,out dummy);
    }
    static bool Same(RegistryKey k,Map saved)=>Convert.ToInt32(k.GetValue("ProxyEnable",0))==1&&Convert.ToString(k.GetValue("ProxyServer"))==Convert.ToString(saved["ours"])&&Convert.ToString(k.GetValue("ProxyOverride"))=="<local>;localhost;127.*;[::1]";
    public static bool OwnProxy(){
        if(!File.Exists(PathOf("proxy.json")))return false;
        using(var k=Registry.CurrentUser.OpenSubKey(KeyPath))return Same(k,Read<Map>("proxy.json"));
    }
    public static void ProxyOn(){
        if(OwnProxy())return;
        var r=RunInfo();if(!Alive(r))throw new Exception("请先启动内核。");
        var s=Load();Verify(s,r);
        string ours="127.0.0.1:"+s.Port;
        using(var k=Registry.CurrentUser.OpenSubKey(KeyPath,true)){
            var backup=new Map{{"ours",ours}};
            foreach(string key in new[]{"ProxyEnable","ProxyServer","ProxyOverride"})backup[key]=k.GetValue(key);
            Write("proxy.json",Json(backup));
            try {
                k.SetValue("ProxyServer",ours);k.SetValue("ProxyOverride","<local>;localhost;127.*;[::1]");k.SetValue("ProxyEnable",1,RegistryValueKind.DWord);
            }catch{Restore(k,backup);throw;}
        }
        NotifyProxy();
    }
    static void Restore(RegistryKey k,Map saved){
        foreach(string key in new[]{"ProxyServer","ProxyOverride","ProxyEnable"}){
            if(saved[key]==null)k.DeleteValue(key,false);else k.SetValue(key,saved[key],key=="ProxyEnable"?RegistryValueKind.DWord:RegistryValueKind.String);
        }
    }
    public static void ProxyOff(){
        if(!File.Exists(PathOf("proxy.json")))return;
        var saved=Read<Map>("proxy.json");
        using(var k=Registry.CurrentUser.OpenSubKey(KeyPath,true)){
            if(Same(k,saved)){Restore(k,saved);NotifyProxy();}
        }
        File.Delete(PathOf("proxy.json"));
    }
}
}
