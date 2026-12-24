// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
namespace MihomoLite {
public static partial class Engine {
    public const string DefaultPlan="规则分流";
    public static string EffectivePreset(Settings s)=>s.ForceProxy?"plain":s.Preset;
    public static string EffectiveFallback(Settings s)=>s.ForceProxy?"proxy":s.Fallback;
    public static string ActiveLabel(Settings s)=>s.Mode=="global"?"全局代理":s.Mode=="direct"?"全部直连":s.ForceProxy?"代理并保留分流":s.Plan;
    public static IEnumerable<RoutePlan> Plans(Settings s){yield return s;foreach(var p in s.OtherPlans.Values)yield return p;}
    public static string[] PlanNames(Settings s)=>s.OtherPlans.Keys.Concat(new[]{s.Plan}).OrderBy(n=>n!=DefaultPlan).ThenBy(n=>n).ToArray();
    public static void ResumePlan(Settings s){s.Mode="rule";s.ForceProxy=false;}
    static RoutePlan Snapshot(RoutePlan p)=>new RoutePlan{
        Sets=p.Sets.Select(x=>x.Clone()).ToList(),ByGroup=p.ByGroup,
        Selected=p.Selected,Preset=p.Preset,Fallback=p.Fallback,
        Routes=new Dictionary<string,string>(p.Routes),Selections=new Dictionary<string,string>(p.Selections),
        SourceTargets=new Dictionary<string,string>(p.SourceTargets)
    };
    static void Activate(Settings s,string name,RoutePlan p){
        s.Sets=p.Sets;s.ByGroup=p.ByGroup;
        s.Plan=name;s.Selected=p.Selected;s.Preset=p.Preset;s.Fallback=p.Fallback;
        s.Routes=p.Routes;s.SourceTargets=p.SourceTargets;s.Selections=p.Selections;ResumePlan(s);
    }
    static string CheckPlanName(Settings s,string name){
        name=name.Trim();
        if(name.Length==0||name.Length>36||name.Any(Char.IsControl)||new[]{"__type","自定义","全局代理","全部直连","代理并保留分流","保留分流"}.Contains(name))
            throw new Exception("请为方案填写 1 至 36 个字符的独立名称。");
        if(PlanNames(s).Contains(name,StringComparer.OrdinalIgnoreCase))throw new Exception("方案名称已存在，请换一个。");
        return name;
    }
    public static void UsePlan(Settings s,string name){
        if(name==s.Plan){ResumePlan(s);return;}
        if(!s.OtherPlans.TryGetValue(name,out var target))throw new Exception("找不到该方案。");
        s.OtherPlans.Remove(name);s.OtherPlans.Add(s.Plan,Snapshot(s));Activate(s,name,target);
    }
    public static void CreatePlan(Settings s,string name,bool copy){
        name=CheckPlanName(s,name);
        var p=copy?Snapshot(s):new RoutePlan{Selected=s.Selected};
        s.OtherPlans.Add(s.Plan,Snapshot(s));Activate(s,name,p);
    }
    public static void RenamePlan(Settings s,string from,string name){
        if(from==DefaultPlan)throw new Exception("默认方案名称固定，可另存为自定义方案。");
        name=CheckPlanName(s,name);
        if(from==s.Plan){s.Plan=name;return;}
        if(!s.OtherPlans.TryGetValue(from,out var p))throw new Exception("找不到该方案。");
        s.OtherPlans.Remove(from);s.OtherPlans.Add(name,p);
    }
    public static void DeletePlan(Settings s,string name){
        if(name==DefaultPlan)throw new Exception("默认方案不能删除。");
        if(s.Plan==name)UsePlan(s,DefaultPlan);
        if(!s.OtherPlans.Remove(name))throw new Exception("找不到该方案。");
    }
    public static void ValidatePlans(Settings s){
        foreach(var p in Plans(s)){
            foreach(string dst in p.Routes.Values.Concat(p.SourceTargets.Values).Concat(new[]{p.Fallback}).Distinct())
                if(dst.StartsWith("node:")&&!s.Has(dst.Substring(5))){
                    string name=p==s?s.Plan:s.OtherPlans.First(k=>k.Value==p).Key;
                    throw new Exception("方案「"+name+"」使用了缺失节点「"+dst.Substring(5)+"」。请先修改出口，原设置已保留。");
                }
        }
    }
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string StartupName="MihomoLite";
    static string StartupCommand=>"\""+Gui+"\" --tray";
    public static bool AutoStart(){
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey))
            return string.Equals(key?.GetValue(StartupName) as string,StartupCommand,StringComparison.OrdinalIgnoreCase);
    }
    public static void AutoStart(bool on){
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
            string prev=key.GetValue(StartupName) as string;
            if(prev!=null&&!string.Equals(prev,StartupCommand,StringComparison.OrdinalIgnoreCase))
                throw new Exception("同名的启动项已被其他程序使用，未覆盖。");
            if(on)key.SetValue(StartupName,StartupCommand,RegistryValueKind.String);
            else key.DeleteValue(StartupName,false);
        }
        if(AutoStart()!=on)throw new Exception("未能更新登录启动项。");
    }
}
}
