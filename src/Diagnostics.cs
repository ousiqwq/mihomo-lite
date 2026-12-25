// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace MihomoLite {
public sealed class TunStatus {
    public string Device="",Stack="",Problem="";
    public bool Enabled,Up;
    public bool Active=>Enabled&&Up;
    public bool Pending(Settings s,StartupOptions next)=>
        Problem!=""||Enabled!=s.Tun||Active!=next.Tun||
        Active&&!string.Equals(Stack,next.Stack,StringComparison.OrdinalIgnoreCase);
}

public static partial class Engine {
    // Keep bounded startup diagnostics only. Do not retain a log, subscriber or worker thread.
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool PeekNamedPipe(IntPtr pipe,IntPtr buffer,int size,IntPtr read,out int available,IntPtr left);
    [StructLayout(LayoutKind.Sequential)]
    struct ExtendedStartup {public Startup basic;public IntPtr attributes;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string app,StringBuilder cmd,IntPtr proc,IntPtr thr,bool inherit,int flags,IntPtr env,string cwd,ref ExtendedStartup si,out ProcInfo pi);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr size);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool UpdateProcThreadAttribute(IntPtr list,int flags,IntPtr attribute,IntPtr value,IntPtr size,IntPtr previous,IntPtr result);
    [DllImport("kernel32.dll")]static extern void DeleteProcThreadAttributeList(IntPtr list);
    sealed class StartupTrace:IDisposable {
        readonly AnonymousPipeServerStream pipe=new AnonymousPipeServerStream(PipeDirection.In,HandleInheritability.Inheritable,65536);
        readonly StringBuilder tail=new StringBuilder();
        public Process Start(ProcessStartInfo p){
            // Inherit only our diagnostic pipe. An inherited shell pipe would block "mhctl start".
            var size=IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero,1,0,ref size);
            var list=Marshal.AllocHGlobal(size);
            var handle=Marshal.AllocHGlobal(IntPtr.Size);
            bool initialized=false;
            try{
                var output=pipe.ClientSafePipeHandle.DangerousGetHandle();
                Marshal.WriteIntPtr(handle,output);
                initialized=InitializeProcThreadAttributeList(list,1,0,ref size);
                const int handleList=0x20002, useStdHandles=0x100, extended=0x80000, noWindow=0x08000000;
                if(!initialized||!UpdateProcThreadAttribute(list,0,(IntPtr)handleList,handle,(IntPtr)IntPtr.Size,IntPtr.Zero,IntPtr.Zero))
                    throw new System.ComponentModel.Win32Exception();
                var si=new ExtendedStartup{attributes=list,basic=new Startup{size=Marshal.SizeOf(typeof(ExtendedStartup)),flags=useStdHandles,output=output,error=output}};
                var cmd=new StringBuilder("\""+p.FileName+"\" "+p.Arguments);
                if(!CreateProcess(p.FileName,cmd,IntPtr.Zero,IntPtr.Zero,true,extended|noWindow,IntPtr.Zero,p.WorkingDirectory,ref si,out var pi))
                    throw new System.ComponentModel.Win32Exception();
                try{return Process.GetProcessById(pi.pid);}finally{CloseHandle(pi.thread);CloseHandle(pi.process);}
            }finally{
                if(initialized)DeleteProcThreadAttributeList(list);
                Marshal.FreeHGlobal(handle);Marshal.FreeHGlobal(list);pipe.DisposeLocalCopyOfClientHandle();
            }
        }
        public void Drain(){
            for(int i=0;i<4;i++){
                if(!PeekNamedPipe(pipe.SafePipeHandle.DangerousGetHandle(),IntPtr.Zero,0,IntPtr.Zero,out int size,IntPtr.Zero)||size<=0)break;
                var buffer=new byte[Math.Min(size,16384)];
                int n=pipe.Read(buffer,0,buffer.Length);
                tail.Append(Utf.GetString(buffer,0,n));
                if(tail.Length>32768)tail.Remove(0,tail.Length-32768);
            }
        }
        public string Reason(){
            Drain();
            var lines=tail.ToString().Split('\n');
            string line=lines.LastOrDefault(x=>x.IndexOf("Start TUN listening error",StringComparison.OrdinalIgnoreCase)>=0)
                ??lines.LastOrDefault(x=>x.Contains("level=fatal")||x.Contains("level=error")&&x.Contains("listening"));
            if(line==null)return "";
            int i=line.IndexOf("msg=");
            if(i<0)return "";
            string reason=line.Substring(i+4).Trim().Trim('"');
            if(reason.Length>360||Regex.IsMatch(reason,@"(?i)://|password|uuid|secret|token|private.key|@|[A-Z]:[\\/]|[A-Za-z0-9_=-]{40,}"))return "";
            return Regex.Replace(reason,@"[\x00-\x1f]"," ");
        }
        public void Dispose(){pipe.Dispose();}
    }
    static bool DeviceConflict(string reason)=>Regex.IsMatch(reason,@"(?i)already exists|already in use|duplicate|已存在|已经存在|正在使用|占用");
    static string TunHint(string reason){
        if(Regex.IsMatch(reason,@"(?i)access.*denied|privilege|permission|拒绝访问|权限|administrator"))
            return "Windows 拒绝创建网卡。请以管理员身份打开并允许授权，检查驱动是否被安全策略拦截。";
        if(DeviceConflict(reason))
            return "网卡名称、地址或路由发生冲突。请关闭其他 VPN 的 TUN，等网卡释放后重试。";
        if(Regex.IsMatch(reason,@"(?i)default interface|default route|network is unreachable|找不到网络"))
            return "未找到可用的默认网络。请连接网络，等待获取 IP 后重试。";
        if(Regex.IsMatch(reason,@"(?i)driver|wintun|create.*adapter|驱动"))
            return "Windows 虚拟网卡创建失败。请检查设备管理器中的 Meta Tunnel 驱动及系统安装限制，再以管理员身份重试。";
        if(Regex.IsMatch(reason,@"(?i)route|路由"))
            return "TUN 路由设置失败。请确认网络已连接，关闭其他 VPN 的自动路由后重试。";
        return "请确认网络已连接，以管理员身份重试。若仍失败，请关闭其他 VPN 的 TUN 并检查 Meta Tunnel 驱动。";
    }
    static string AvailableDevice(string avoid=null){
        var names=NetworkInterface.GetAllNetworkInterfaces().Select(n=>n.Name).ToList();
        for(int i=1;i<=16;i++){
            string name=i==1?"MihomoLite":"MihomoLite"+i;
            if(name!=avoid&&!names.Contains(name,StringComparer.OrdinalIgnoreCase))return name;
        }
        throw new Exception("MihomoLite 虚拟网卡名称均已被占用。请关闭其他 VPN，检查设备管理器中的隐藏网卡后重试。");
    }
    static bool DeviceUp(string name)=>NetworkInterface.GetAllNetworkInterfaces().Any(n=>
        string.Equals(n.Name,name,StringComparison.OrdinalIgnoreCase)&&n.OperationalStatus==OperationalStatus.Up);
    static TunStatus ReadTun(Map c,Runtime r){
        if(!c.TryGetValue("tun",out var data)||!(data is Map t)||!t.ContainsKey("enable"))
            throw new Exception("内核没有返回 TUN 状态。请检查 mihomo.exe 版本并重启内核。");
        var v=new TunStatus{Enabled=Convert.ToBoolean(t["enable"]),Device=r.Device};
        if(t.TryGetValue("stack",out var stack))v.Stack=Convert.ToString(stack).ToLowerInvariant();
        if(t.TryGetValue("device",out var device)&&!string.IsNullOrEmpty(device as string))v.Device=(string)device;
        if(v.Enabled){
            v.Up=DeviceUp(v.Device);
            if(!v.Up)v.Problem="内核已启用 TUN，但网卡 "+v.Device+" 未连接。请检查其他 VPN 并点「重启并应用」。";
        }
        return v;
    }
    static TunStatus InspectTun(Runtime r,Settings s,Map c){
        var v=ReadTun(c,r);
        if(s.Tun&&!v.Enabled)v.Problem="TUN 已配置，但内核返回关闭。请以管理员身份点「重启并应用」。";
        else if(!s.Tun&&v.Enabled)v.Problem="配置为关闭，但内核仍启用了 TUN。请点「重启并应用」。";
        else if(v.Active&&v.Stack!=s.Stack)v.Problem="已配置 "+s.Stack+"，内核使用 "+v.Stack+"。请点「重启并应用」。";
        return v;
    }
    public static TunStatus InspectTun(Runtime r,Settings s){
        try{return InspectTun(r,s,Api(r,"/configs","GET",null,800));}
        catch(Exception e){return new TunStatus{Problem=e.Message};}
    }
    static void ReleaseTun(Runtime r){
        // Allow mihomo to remove the driver session and routes before terminating the process.
        try{
            Api(r,"/configs","PATCH",new {tun=new {enable=false}},3500);
            for(int i=0;i<20&&DeviceUp(r.Device);i++)Thread.Sleep(80);
        }catch(Exception){/* An unreachable core must still be stoppable. */}
    }
}
}
