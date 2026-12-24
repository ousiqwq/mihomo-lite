// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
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
    public static void Start(Settings s){
        if(Alive(RunInfo()))return;
        Recover();
        StartWith(Load(),Options());
    }
    public static void Restart(Settings s){
        var rt=RunInfo();
        if(!Alive(rt)){Start(s);return;}
        var next=Options();
        if((next.Tun||rt.Elevated)&&!Admin)throw new Exception("请用管理员权限重新启动内核。");
        var old=new StartupOptions{Tun=s.Tun,Stack=s.Stack,Proxy=OwnProxy(),Resume=true};
        var trial=Codec().Deserialize<Settings>(Json(s));trial.Tun=next.Tun;trial.Stack=next.Stack;
        NeedNode(trial);Validate(Json(Generate(trial,Fresh())));
        StopCore();
        try{StartWith(s,next);}
        catch(Exception failed){
            try{StartWith(Load(),old);SaveOptions(next);}
            catch{ClearTun();throw new Exception("新旧设置均未能启动，请检查端口、权限和网络。"+failed.Message);}
            throw new Exception("启动失败，已恢复原运行方式。"+failed.Message);
        }
    }
    public static void Stop(bool exiting=false){
        var options=Options();options.Resume=exiting&&Alive(RunInfo());
        StopCore();ClearTun();SaveOptions(options);
    }
}
}
