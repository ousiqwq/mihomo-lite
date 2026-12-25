// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Net.NetworkInformation;
using System.Threading;
namespace MihomoLite {
public class StartupOptions {
    public bool Tun,Proxy,Resume;
    public string Stack="mixed";
}
public static partial class Engine {
    public static StartupOptions Options(){
        if(File.Exists(PathOf("startup.json")))return Read<StartupOptions>("startup.json");
        var s=Load();
        return new StartupOptions{Tun=s.Tun,Stack=s.Stack,Proxy=OwnProxy(),Resume=Alive(RunInfo())};
    }
    public static void SaveOptions(StartupOptions options){
        Write("startup.json",Json(options));
    }
    public static void Configure(string key,string value){
        var options=Options();
        switch(key){
            case "tun":options.Tun=One(value,"on","off")=="on";break;
            case "system":options.Proxy=One(value,"on","off")=="on";break;
            case "stack":options.Stack=One(value,"mixed","gvisor","system","mips");break;
            default:throw new Exception("请选择 system、tun 或 stack。");
        }
        SaveOptions(options);
    }
    static void SetRuntime(Settings s,bool tun,string stack){
        if(s.Tun==tun&&s.Stack==stack)return;
        s.Tun=tun;s.Stack=stack;s.Revision++;
        Write("settings.json",Json(s));
    }
    static void StartWith(Settings s,StartupOptions options){
        if(options.Tun&&!Admin)throw new Exception("已勾选 TUN。请在窗口启动并允许管理员授权，或用管理员终端启动。");
        bool oldTun=s.Tun;string oldStack=s.Stack;
        s.Tun=options.Tun;s.Stack=options.Stack;
        try{Launch(s);}
        catch{ s.Tun=oldTun;s.Stack=oldStack;CleanLinks(s);throw; }
        try{
            s.Tun=oldTun;s.Stack=oldStack;
            SetRuntime(s,options.Tun,options.Stack);
            if(options.Proxy)ProxyOn();
            options.Resume=true;SaveOptions(options);
        }catch{
            StopCore();SetRuntime(s,oldTun,oldStack);throw;
        }
    }
    public static void Start(Settings s,bool automatic=false){
        if(Alive(RunInfo()))return;
        Recover();
        var next=Options();
        if(automatic&&next.Tun){
            // At sign-in Windows can start the tray before the network is available.
            for(int i=0;i<30&&!NetworkInterface.GetIsNetworkAvailable();i++)Thread.Sleep(400);
        }
        try{StartWith(Load(),next);}
        catch(Exception failed) when(automatic&&next.Proxy&&next.Tun&&!Alive(RunInfo())){
            // Only use a fallback the user explicitly selected. Keep TUN staged for retry.
            var fallback=new StartupOptions{Proxy=true,Stack=next.Stack};
            try{StartWith(Load(),fallback);}
            catch(Exception other){throw new Exception("自动启动失败。\n"+failed.Message+"\n仅启动系统代理也失败了。\n"+other.Message);}
            next.Resume=true;SaveOptions(next);
            throw new Exception("已启动系统代理。TUN 未启用，勾选项已保留。\n"+failed.Message+"\n处理后请点「重启并应用」。");
        }
    }
    public static void Restart(Settings s){
        RestartWith(s,Options());
    }
    // Recreate the listener with startup diagnostics while keeping unrelated staged options pending.
    public static void EnableTun(Settings s){
        if(!Admin)throw new Exception("启用 TUN 需要管理员权限。请以管理员身份运行 mhctl tun on，或在窗口中勾选 TUN 并点「重启并应用」。");
        var next=Options();
        var current=new StartupOptions{Tun=true,Stack=s.Stack,Proxy=OwnProxy()};
        if(!s.Tun||!InspectTun(RunInfo(),s).Active)RestartWith(s,current,next);
        next.Tun=true;next.Resume=true;SaveOptions(next);
    }
    static void RestartWith(Settings s,StartupOptions next,StartupOptions saved=null){
        var rt=RunInfo();
        if(!Alive(rt)){Start(s);return;}
        if((next.Tun||rt.Elevated)&&!Admin)throw new Exception("请用管理员权限重新启动内核。");
        var old=new StartupOptions{Tun=s.Tun,Stack=s.Stack,Proxy=OwnProxy(),Resume=true};
        var trial=Codec().Deserialize<Settings>(Json(s));trial.Tun=next.Tun;trial.Stack=next.Stack;
        NeedNode(trial);Validate(Json(Generate(trial,Fresh())));
        StopCore();
        try{StartWith(s,next);}
        catch(Exception failed){
            try{StartWith(Load(),old);SaveOptions(saved??next);}
            catch(Exception rollback){if(!Alive(RunInfo()))ClearTun();throw new Exception("新设置启动失败。\n"+failed.Message+"\n恢复上次运行方式也失败了。\n"+rollback.Message);}
            throw new Exception("已恢复原运行方式，启动偏好已保留。\n"+failed.Message);
        }
    }
    public static void Stop(bool exiting=false){
        var options=Options();options.Resume=exiting&&(options.Resume||Alive(RunInfo()));
        StopCore();ClearTun();SaveOptions(options);
    }
}
}
