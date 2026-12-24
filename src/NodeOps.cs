// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace MihomoLite {
public static partial class Engine {
    public static string Field(Map m,string key,string fallback=""){
        return m!=null&&m.TryGetValue(key,out var value)&&value!=null?Convert.ToString(value):fallback;
    }
    public static string[] Items(Map m,string key){
        if(m==null||!m.TryGetValue(key,out object a)||a==null)return new string[0];
        if(a is string text)return new[]{text};
        return ((IEnumerable)a).Cast<object>().Select(x=>Convert.ToString(x)).ToArray();
    }
    public static bool Terminal(string raw)=>Regex.IsMatch(raw,@"^\s*(MATCH|FINAL)\s*,",RegexOptions.IgnoreCase);
    static int OutputIndex(string[] parts){
        int i=parts.Length-1;
        while(i>0&&new[]{"no-resolve","src"}.Contains(parts[i].Trim().ToLowerInvariant()))i--;
        if(i<1)throw new Exception("来源规则缺少出口。");
        return i;
    }
    public static string Outlet(string raw){
        string[] p=raw.Split(',');return p[OutputIndex(p)].Trim();
    }
    public static string Condition(string raw){
        string[] p=raw.Split(',');return String.Join(",",p.Take(OutputIndex(p)));
    }
    public static string WithOutlet(string raw,string dest){
        string[] p=raw.Split(',');p[OutputIndex(p)]=dest;return String.Join(",",p);
    }
    public static string[] References(Settings s,string node){
        var f=Data(s);var result=new List<string>();
        if(s.Selected==node)result.Add("默认代理");
        if(s.Fallback=="node:"+node)result.Add("其余流量");
        int n=s.Routes.Values.Count(x=>x=="node:"+node);
        if(n!=0)result.Add(n+" 条自定义分流");
        int g=f.Groups.Count(x=>Items(x,"proxies").Contains(node));
        if(g>0)result.Add(g+" 个策略组");
        if(f.Rules.Any(r=>Outlet(r)==node)||s.SourceTargets.Values.Contains("node:"+node))result.Add("来源规则");
        if(f.Proxies.Any(x=>Field(x,"dialer-proxy")==node))result.Add("来源链式代理");
        foreach(var c in s.Chains.Where(c=>c.Hops.Contains(node)))result.Add("代理链「"+c.Name+"」");
        foreach(var pair in s.OtherPlans){
            var p=pair.Value;
            if(p.Selected==node||p.Fallback=="node:"+node||p.Routes.ContainsValue("node:"+node)||p.SourceTargets.ContainsValue("node:"+node)||p.Selections.ContainsValue(node))result.Add("方案「"+pair.Key+"」");
        }
        return result.ToArray();
    }
    static void RedirectPlans(Settings s,string old,string replacement) {
        bool direct=replacement=="DIRECT";
        string to=direct?"direct":"node:"+replacement;
        foreach(var plan in Plans(s)){
            if(plan.Selected==old)plan.Selected=direct?s.Nodes.FirstOrDefault()??"":replacement;
            string Change(string x)=>x=="node:"+old||x=="proxy"&&plan.Selected==""?to:x;
            plan.Fallback=Change(plan.Fallback);
            foreach(var d in new[]{plan.Routes,plan.SourceTargets})foreach(string k in d.Keys.ToList())d[k]=Change(d[k]);
            foreach(string k in plan.Selections.Keys.ToList())if(plan.Selections[k]==old)plan.Selections[k]=replacement;
        }
        if(s.Selected==""&&(s.Mode=="global"||s.ForceProxy))ResumePlan(s);
    }
    static void Redirect(Settings s,Profile f,string old,string replacement) {
        RedirectPlans(s,old,replacement);
        foreach(var chain in s.Chains.Where(c=>c.Hops.Contains(old))){
            if(replacement=="DIRECT"||chain.Hops.Contains(replacement))throw new Exception("请先编辑或移除代理链「"+chain.Name+"」，或选择链外的替代节点。");
            chain.Hops=chain.Hops.Select(n=>n==old?replacement:n).ToArray();
        }
        foreach(var group in f.Groups){
            var list=Items(group,"proxies");
            if(list.Contains(old))group["proxies"]=list.Select(n=>n==old?replacement:n).Distinct().ToArray();
        }
        foreach(var p in f.Proxies)if(Field(p,"dialer-proxy")==old)p["dialer-proxy"]=replacement;
        for(int i=0;i<f.Rules.Count;i++){
            string r=f.Rules[i];if(Outlet(r)!=old)continue;
            string next=WithOutlet(r,replacement);
            foreach(var p in Plans(s))if(p.SourceTargets.TryGetValue(r,out var dest)){p.SourceTargets.Remove(r);p.SourceTargets[next]=dest;}
            f.Rules[i]=next;
        }
    }
    public static void SaveNode(Settings s,Map item,string old=null){
        var f=Data(s);string name=Name(item);CheckName(name);
        if(name.StartsWith("线路 · ")||name.Length>120)throw new Exception("请选择更短的名称，并避开「线路 · 」前缀。");
        if(name!=old&&s.Has(name))throw new Exception("已存在同名节点或组。");
        if(old==null){
            f.Proxies.Add(item);f.Local.Add(name);s.Nodes=new[]{name}.Concat(s.Nodes).ToArray();
            foreach(var p in Plans(s))if(p.Selected=="")p.Selected=name;
        }else{
            int i=f.Proxies.FindIndex(p=>Name(p)==old);
            if(i<0)throw new Exception("此节点来自分享链接，请通过来源更新，或手动新建后替换。");
            f.Proxies[i]=item;
            if(name!=old){
                s.Nodes=s.Nodes.Select(n=>n==old?name:n).ToArray();
                if(f.Local.Remove(old))f.Local.Add(name);
                Redirect(s,f,old,name);
            }
        }
        s.Profile=Protect(Json(f));
    }
    public static void RenameNode(Settings s,string old,string name){
        name=name.Trim();CheckName(name);
        if(!s.Nodes.Contains(old))throw new Exception("没有找到该节点。");
        if(name==old)return;
        if(name.StartsWith("线路 · ")||name.Length>120||s.Has(name))throw new Exception("名称已占用、过长或使用了保留前缀。");
        var f=Data(s);var item=f.Proxies.FirstOrDefault(x=>Name(x)==old);
        if(item!=null){item["name"]=name;SaveNode(s,item,old);return;}
        var raw=f.Aliases.TryGetValue(old,out string original)?original:old;
        f.Aliases.Remove(old);if(name!=raw)f.Aliases[name]=raw;
        s.Nodes=s.Nodes.Select(n=>n==old?name:n).ToArray();
        Redirect(s,f,old,name);s.Profile=Protect(Json(f));
    }
    public static void RemoveNode(Settings s,string name,string replacement){
        var f=Data(s);
        if(!s.Nodes.Contains(name))throw new Exception("节点已被移除。");
        if(replacement==name||replacement!="DIRECT"&&!s.Nodes.Contains(replacement))throw new Exception("请先选择有效的替代节点。");
        if(replacement=="DIRECT"&&s.Selected==name&&s.Nodes.Length>1)throw new Exception("请选择新的默认节点。");
        s.Nodes=s.Nodes.Where(n=>n!=name).ToArray();
        if(f.Proxies.RemoveAll(p=>Name(p)==name)==0){
            f.Hidden.Add(f.Aliases.TryGetValue(name,out string raw)?raw:name);f.Aliases.Remove(name);
            if(s.Nodes.All(n=>f.Local.Contains(n))){f.Links="";f.Hidden.Clear();}
        }
        f.Local.Remove(name);
        Redirect(s,f,name,replacement);
        s.Profile=Protect(Json(f));
    }
    public static void UpdateRoute(Settings s,string old,string input,string target){
        string[] keys=Entries(input).ToArray();
        if(keys.Length==0)throw new Exception("请填写域名、IP 或网段。");
        if(old!=null)s.Routes.Remove(old);
        foreach(string k in keys)s.Routes[k]=Target(s,target);
    }
}
}
