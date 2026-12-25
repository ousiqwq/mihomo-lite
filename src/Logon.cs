// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Xml;
using Microsoft.Win32;
namespace MihomoLite {
public static partial class Engine {
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string StartupName="MihomoLite";
    const string LoginArgs="--tray --logon";
    static string StartupCommand=>"\""+Gui+"\" --tray";
    static string LoginSid {get{using(var id=WindowsIdentity.GetCurrent())return id.User.Value;}}
    static string TaskId=>"Mihomo Lite - "+LoginSid;
    // Both the x86 tray and the x64 CLI use the same administrator-managed program directory.
    static string InstallRoot=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Mihomo Lite");
    static string LoginHome=>Path.Combine(InstallRoot,"3.2.3");
    static string LoginGui=>Path.Combine(LoginHome,"MihomoLite.exe");
    static string OriginFile=>Path.Combine(LoginHome,"origin-"+Hash(LoginSid)+".id");
    static bool SamePath(string a,string b)=>string.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);
    static bool KnownCorePath(string path){
        if(SamePath(path,Exe)||SamePath(path,Path.Combine(LoginHome,"mihomo.exe")))return true;
        // The new tray can adopt the already running portable core without interrupting TUN.
        return SamePath(Gui,LoginGui)&&File.Exists(OriginFile)&&
            File.ReadAllText(OriginFile)==Hash(Path.GetFullPath(path).ToUpperInvariant())&&
            Digest(path).SequenceEqual(Digest(Exe));
    }
    static bool PortableLogin(){
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey))
            return string.Equals(key?.GetValue(StartupName) as string,StartupCommand,StringComparison.OrdinalIgnoreCase);
    }
    static void SetPortable(bool on){
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
            string prev=key.GetValue(StartupName) as string;
            if(prev!=null&&!string.Equals(prev,StartupCommand,StringComparison.OrdinalIgnoreCase))
                throw new Exception("同名的启动项已被其他程序使用，未覆盖。");
            if(on)key.SetValue(StartupName,StartupCommand,RegistryValueKind.String);
            else key.DeleteValue(StartupName,false);
        }
    }

    // Keep Task Scheduler COM objects short-lived. No service or background helper is installed.
    sealed class Scheduler:IDisposable {
        object service,folder;
        static object Invoke(object o,string name,BindingFlags flags,params object[] args){
            try{return o.GetType().InvokeMember(name,flags,null,o,args);}
            catch(TargetInvocationException e){throw e.InnerException??e;}
        }
        const BindingFlags Call=BindingFlags.InvokeMethod;
        public Scheduler(){
            try{
                service=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
                Invoke(service,"Connect",Call);
                folder=Invoke(service,"GetFolder",Call,@"\");
            }catch{Dispose();throw;}
        }
        public string Read(){
            object t=null;
            try{
                t=Invoke(folder,"GetTask",Call,TaskId);
                return (string)Invoke(t,"Xml",BindingFlags.GetProperty);
            }catch(Exception e) when(e.HResult==unchecked((int)0x80070002)){return null;}
            finally{if(t!=null)Marshal.ReleaseComObject(t);}
        }
        public void Register(string xml){
            const int createOrUpdate=6,interactive=3;
            string acl="D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGX;;;"+LoginSid+")";
            var t=Invoke(folder,"RegisterTask",Call,TaskId,xml,createOrUpdate,LoginSid,null,interactive,acl);
            if(t!=null)Marshal.ReleaseComObject(t);
        }
        public void Remove(){Invoke(folder,"DeleteTask",Call,TaskId,0);}
        public void Dispose(){
            if(folder!=null)Marshal.ReleaseComObject(folder);
            if(service!=null)Marshal.ReleaseComObject(service);
        }
    }
    static string LoginXml(){
        string sid=LoginSid;
        string Escape(string x)=>System.Security.SecurityElement.Escape(x);
        return @"<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
<RegistrationInfo><Description>Mihomo Lite · 登录时以当前用户的管理员权限在托盘启动内核</Description></RegistrationInfo>
<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>"+sid+@"</UserId></LogonTrigger></Triggers>
<Principals><Principal id=""User""><UserId>"+sid+@"</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>
<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable>
<Enabled>true</Enabled><ExecutionTimeLimit>PT0S</ExecutionTimeLimit></Settings>
<Actions Context=""User""><Exec><Command>"+Escape(LoginGui)+"</Command><Arguments>"+LoginArgs+"</Arguments><WorkingDirectory>"+Escape(LoginHome)+"</WorkingDirectory></Exec></Actions></Task>";
    }
    static bool IsUser(string user){
        if(user==LoginSid)return true;
        try{return new NTAccount(user).Translate(typeof(SecurityIdentifier)).Value==LoginSid;}
        catch{return false;}
    }
    static bool OwnTask(string xml,out bool enabled){
        enabled=false;if(xml==null)return false;
        var doc=new XmlDocument{XmlResolver=null};doc.LoadXml(xml);
        var ns=new XmlNamespaceManager(doc.NameTable);ns.AddNamespace("t",doc.DocumentElement.NamespaceURI);
        string Value(string path)=>doc.SelectSingleNode("/t:Task/t:"+path.Replace("/","/t:"),ns)?.InnerText??"";
        string app=Value("Actions/Exec/Command");
        if(doc.SelectNodes("/t:Task/t:Actions/*",ns).Count!=1||doc.SelectNodes("/t:Task/t:Triggers/*",ns).Count!=1||
           !IsUser(Value("Principals/Principal/UserId"))||!IsUser(Value("Triggers/LogonTrigger/UserId"))||
           Value("Principals/Principal/RunLevel")!="HighestAvailable"||Value("Principals/Principal/LogonType")!="InteractiveToken"||
           Value("Actions/Exec/Arguments")!=LoginArgs||string.IsNullOrEmpty(app)||!SamePath(app,LoginGui))return false;
        enabled=Value("Settings/Enabled")!="false"&&Value("Triggers/LogonTrigger/Enabled")!="false";
        return true;
    }
    static byte[] Digest(string file){
        using(var h=SHA256.Create())using(var f=File.OpenRead(file))return h.ComputeHash(f);
    }
    static void InstallLoginFiles(){
        foreach(string folder in new[]{InstallRoot,LoginHome}){
            if(!Path.IsPathRooted(folder))throw new Exception("未找到 Windows 程序目录。");
            var dir=Directory.CreateDirectory(folder);
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new Exception("安装目录为重定向链接，已取消。");
        }
        foreach(string file in new[]{"MihomoLite.exe","mhctl.exe","MihomoLite.Core.dll","YamlDotNet.dll","mihomo.exe"}){
            string src=Path.Combine(Home,file),dst=Path.Combine(LoginHome,file);
            if(!File.Exists(dst))File.Copy(src,dst,false);
            if((File.GetAttributes(dst)&FileAttributes.ReparsePoint)!=0||!Digest(src).SequenceEqual(Digest(dst)))
                throw new Exception("程序目录中的 "+file+" 与当前版本不符。请检查安装文件，再启用管理员自启。");
        }
        if(!SamePath(Gui,LoginGui)){
            if(File.Exists(OriginFile)&&(File.GetAttributes(OriginFile)&FileAttributes.ReparsePoint)!=0)
                throw new Exception("安装标记异常，已取消。");
            File.WriteAllText(OriginFile,Hash(Path.GetFullPath(Exe).ToUpperInvariant()),Utf);
        }
    }
    // Some Windows installations return E_FAIL on RegisterTask from .NET Framework.
    // Only the registration uses this optional second runtime. The logon action is always the tray executable.
    static void RegisterCompatible(){
        string dotnet;
        using(var machine=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,RegistryView.Registry64))
        using(var key=machine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion"))
            dotnet=Path.Combine((string)key.GetValue("ProgramFilesDir"),"dotnet","dotnet.exe");
        if(!File.Exists(dotnet))throw new Exception("Windows 返回 0x80004005。请安装微软 .NET 8 或更高版本的 x64 运行时，再重新注册。");
        string config=Path.Combine(LoginHome,"mhctl.runtimeconfig.json");
        const string runtime=@"{""runtimeOptions"":{""tfm"":""net8.0"",""rollForward"":""LatestMajor"",""framework"":{""name"":""Microsoft.NETCore.App"",""version"":""8.0.0""}}}";
        if(!File.Exists(config))File.WriteAllText(config,runtime,Utf);
        if((File.GetAttributes(config)&FileAttributes.ReparsePoint)!=0||File.ReadAllText(config)!=runtime)
            throw new Exception("兼容注册组件的运行时配置异常，请检查程序目录。");
        var info=new ProcessStartInfo(dotnet,"\""+Path.Combine(LoginHome,"mhctl.exe")+"\" --register-login"){
            UseShellExecute=false,WorkingDirectory=LoginHome,RedirectStandardError=true,StandardErrorEncoding=Utf,CreateNoWindow=true};
        using(var process=Process.Start(info)){
            var error=process.StandardError.ReadToEndAsync();
            if(!process.WaitForExit(20000)){process.Kill();throw new Exception("注册超过 20 秒。请检查 Windows 任务计划程序服务。");}
            if(process.ExitCode!=0)throw new Exception("Windows 注册失败（0x80004005），兼容注册也未完成。\n"+error.Result.Trim());
        }
    }
    public static void RegisterLoginOnly(){
        if(!Admin||!SamePath(Gui,LoginGui))throw new Exception("请从程序的管理员自启设置中注册。");
        using(var tasks=new Scheduler()){
            var old=tasks.Read();
            if(old!=null&&!OwnTask(old,out _))throw new Exception("同名登录任务不属于当前程序，未修改。");
            tasks.Register(LoginXml());
        }
    }
    public static bool AdminLogin(){
        if(!File.Exists(LoginGui))return false;
        try{using(var tasks=new Scheduler())return OwnTask(tasks.Read(),out bool enabled)&&enabled;}
        catch{return false;}
    }
    public static bool AutoStart()=>PortableLogin()||AdminLogin();
    public static void AutoStart(bool on,bool elevated=false){
        if(on&&!elevated&&AdminLogin())return;
        if(elevated&&!Admin)throw new Exception("注册管理员自启需要一次 Windows 授权。请以管理员身份运行 mhctl autostart admin。");
        if(!elevated&&on){SetPortable(true);return;}
        if(!elevated&&!File.Exists(LoginGui)){SetPortable(false);return;}
        using(var tasks=new Scheduler()){
            var previous=tasks.Read();
            if(previous!=null&&!OwnTask(previous,out _))throw new Exception("同名登录任务不属于当前程序，未修改。");
            if(!on){
                if(previous!=null){
                    if(!Admin)throw new Exception("请在管理员托盘中关闭自启，或以管理员身份运行 mhctl autostart off。");
                    tasks.Remove();
                }
                if(PortableLogin())SetPortable(false);
                return;
            }
            try{InstallLoginFiles();}
            catch(Exception e){throw new Exception("安装管理员自启文件失败。\n"+e.Message,e);}
            bool portable=PortableLogin();
            try{tasks.Register(LoginXml());}
            catch(COMException e) when(e.HResult==unchecked((int)0x80004005)){RegisterCompatible();}
            catch(Exception e){throw new Exception("注册 Windows 登录任务失败（0x"+e.HResult.ToString("X8")+"）。请检查任务计划程序服务和当前账户权限。\n"+e.Message,e);}
            try{
                if(!OwnTask(tasks.Read(),out bool active)||!active)throw new Exception("登录任务未通过检查，已撤销。");
                if(portable)SetPortable(false);
            }catch{
                if(previous==null)tasks.Remove();else tasks.Register(previous);
                if(portable)SetPortable(true);
                throw;
            }
        }
    }
}
}
