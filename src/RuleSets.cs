// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
namespace MihomoLite {
public class RuleSet{
    public string Name="",Icon="globe";
    public bool Enabled=true;
    public List<string> Keys=new List<string>();
    public RuleSet Clone()=>new RuleSet{Name=Name,Icon=Icon,Enabled=Enabled,Keys=new List<string>(Keys)};
}
public static partial class Engine {
    public static readonly string[] Icons={"globe","work","home","server","games","video","music","code","cloud","school","chat","mail","store","lock","star","block"};
    public static readonly string[] ChinaKeys={"local","lan","127.0.0.0/8","10.0.0.0/8","172.16.0.0/12","192.168.0.0/16","fc00::/7","::1","geosite:cn","geoip:cn"};
    public static string SetTarget(RoutePlan s,RuleSet set)=>s.Routes[set.Keys[0]];
    static string FreeName(RoutePlan s,string name){
        string root=name.Length>30?name.Substring(0,30):name;
        name=root;int i=2;
        while(s.Sets.Any(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)))name=root+" "+i++;
        return name;
    }
    // Old flat routes and old CLI edits stay compatible. A named set always has one common outlet.
    public static void Reconcile(RoutePlan s){
        var used=new HashSet<string>();
        foreach(var set in s.Sets.ToArray()){
            var kept=new List<string>();string dst=null;
            foreach(var key in set.Keys){
                if(!s.Routes.TryGetValue(key,out string value)||used.Contains(key))continue;
                if(dst==null)dst=value;
                if(dst==value){kept.Add(key);used.Add(key);}
            }
            if(kept.Count==0)s.Sets.Remove(set);else set.Keys=kept;
        }
        foreach(var part in s.Routes.Where(x=>!used.Contains(x.Key)).GroupBy(x=>x.Value)){
            string n=part.Key=="direct"?"直连清单":part.Key=="proxy"?"代理清单":part.Key=="reject"?"拦截清单":"指定 · "+part.Key.Substring(5);
            var set=s.Sets.FirstOrDefault(x=>x.Name==n&&x.Enabled&&SetTarget(s,x)==part.Key);
            if(set==null){
                set=new RuleSet{Name=FreeName(s,n),Icon=part.Key=="direct"?"home":part.Key=="proxy"?"globe":part.Key=="reject"?"block":"server"};
                s.Sets.Add(set);
            }
            set.Keys.AddRange(part.Select(x=>x.Key));
        }
    }
    public static IEnumerable<string> ActiveKeys(RoutePlan s){
        Reconcile(s);
        var keys=s.Sets.Where(x=>x.Enabled).SelectMany(x=>x.Keys.OrderByDescending(Weight));
        return s.ByGroup?keys:keys.OrderByDescending(Weight);
    }
    public static RuleSet FindSet(RoutePlan s,string name){
        var set=s.Sets.FirstOrDefault(x=>x.Name.Equals(name,StringComparison.OrdinalIgnoreCase));
        if(set==null)throw new Exception("没有找到规则组「"+name+"」。");
        return set;
    }
    public static void SetOutlet(Settings s,RuleSet set,string value){
        string dest=Target(s,value);foreach(string k in set.Keys)s.Routes[k]=dest;
    }
    public static void DropSet(Settings s,RuleSet set){
        foreach(var k in set.Keys)s.Routes.Remove(k);s.Sets.Remove(set);
    }
    public static void MoveSet(Settings s,RuleSet set,int pos){
        if(pos<0||pos>=s.Sets.Count)throw new Exception("请选择有效的组顺序。");
        s.Sets.Remove(set);s.Sets.Insert(pos,set);
    }
    public static void PutSet(Settings s,string old,string name,string icon,string target,IEnumerable<string> keys,bool enabled,bool take=false){
        name=name.Trim();
        if(name.Length==0||name.Length>36||name.Any(Char.IsControl)||name=="__type")throw new Exception("请填写 1 至 36 个字符的组名。");
        if(!Icons.Contains(icon))throw new Exception("图标可选 "+string.Join(" / ",Icons));
        var set=old==null?null:FindSet(s,old);
        if(s.Sets.Any(x=>x!=set&&string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)))throw new Exception("这个组名已经使用。");
        var entries=keys.Select(Normal).Distinct().ToList();
        if(entries.Count==0)throw new Exception("至少保留一个条件。要删除整个组，请使用组菜单。");
        var mine=set==null?new HashSet<string>():new HashSet<string>(set.Keys);
        if(!take&&entries.Any(x=>s.Routes.ContainsKey(x)&&!mine.Contains(x)))throw new Exception("已有其他组使用相同条件，请先从原组移除。");
        string dest=Target(s,target);
        if(set==null){set=new RuleSet();s.Sets.Add(set);}
        foreach(string k in set.Keys)s.Routes.Remove(k);
        if(take){
            var move=new HashSet<string>(entries);
            foreach(var other in s.Sets.ToArray()){
                if(other==set)continue;
                other.Keys.RemoveAll(x=>move.Contains(x));if(other.Keys.Count==0)s.Sets.Remove(other);
            }
        }
        set.Name=name;set.Icon=icon;set.Keys=entries;set.Enabled=enabled;
        foreach(string k in entries)s.Routes[k]=dest;
    }
    public static void UpdateFlat(Settings s,string[] entries,string target){
        var moving=new HashSet<string>(entries.Where(x=>target==null||!s.Routes.ContainsKey(x)||s.Routes[x]!=target));
        foreach(var set in s.Sets)set.Keys.RemoveAll(k=>moving.Contains(k));
        foreach(string k in entries){if(target==null)s.Routes.Remove(k);else s.Routes[k]=target;}
        Reconcile(s);
    }
}
}
