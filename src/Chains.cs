// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Collections.Generic;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace MihomoLite {
public class ProxyChain {
    public string Name;
    public string[] Hops;
    public string PathText()=>string.Join(" → ",Hops);
}
public static partial class Engine {
    public static ProxyChain Chain(Settings s,string name)=>s.Chains.FirstOrDefault(c=>c.Name==name);
    public static ProxyChain FindChain(Settings s,string name)=>Chain(s,name)??throw new Exception("未找到代理链「"+name+"」。");
    public static string[] Outbounds(Settings s)=>s.Chains.Select(c=>c.Name).Concat(s.Groups).Concat(s.Nodes).ToArray();
    public static string Describe(Settings s,string name){
        var chain=Chain(s,name);
        return chain!=null?"代理链 · "+name+"   /   "+chain.Hops.Length+" 跳":s.Groups.Contains(name)?"策略组 · "+name:name;
    }
    static void CheckChain(Settings s,ProxyChain chain,Profile f){
        string label="代理链「"+chain.Name+"」";
        CheckName(chain.Name);
        if(chain.Name.StartsWith("线路 · ")||chain.Name.Length>60||chain.Name.StartsWith("MHL_")||chain.Name=="__type")
            throw new Exception("代理链名称最长 60 字，不能用保留前缀「线路 · 」或 MHL_。");
        if(s.Nodes.Contains(chain.Name)||s.Groups.Contains(chain.Name))throw new Exception(label+"与节点或策略组重名。");
        if(chain.Hops.Length<2)throw new Exception("请至少选择两个不同节点，分别作为入口和出口。");
        var seen=new HashSet<string>();
        foreach(var n in chain.Hops){
            if(!s.Nodes.Contains(n))throw new Exception(label+"找不到节点「"+n+"」。请先调整链路，原设置已保留。");
            if(!seen.Add(n))throw new Exception(label+"重复使用了「"+n+"」。每一跳请选择不同节点。");
            var m=f.Proxies.FirstOrDefault(p=>Name(p)==n);
            if(Field(m,"dialer-proxy")!="")throw new Exception("「"+n+"」在来源中已有前置代理，请选择独立节点，避免重复中转。");
            if(m==null&&f.Links=="")throw new Exception(label+"缺少节点参数。");
            if(new[]{"direct","reject","dns","pass","compatible"}.Contains(Field(m,"type").ToLowerInvariant()))
                throw new Exception("「"+n+"」不能作为代理链节点。");
        }
    }
    public static void SaveChain(Settings s,string old,string name,string[] hops){
        name=name.Trim();
        var previous=old==null?null:FindChain(s,old);
        if(s.Chains.Any(x=>x!=previous&&string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase)))throw new Exception("已有同名代理链。");
        var chain=new ProxyChain{Name=name,Hops=hops.ToArray()};
        CheckChain(s,chain,Data(s));
        if(previous==null)s.Chains.Insert(0,chain);
        else{
            s.Chains[s.Chains.IndexOf(previous)]=chain;
            if(old!=name)RedirectPlans(s,old,name);
        }
    }
    public static void DeleteChain(Settings s,string name,string replace=null){
        var item=FindChain(s,name);
        if(References(s,name).Length!=0){
            if(replace==name||!s.Has(replace))throw new Exception("此代理链仍在使用，请先更换出口或指定替代节点。");
            RedirectPlans(s,name,replace);
        }
        s.Chains.Remove(item);
    }
    // Reuse the first hop, then give each later hop its own dialer without changing the original.
    static void GenerateChains(Settings s,Profile f,Map cfg,Func<string,string> node){
        foreach(var chain in s.Chains){
            CheckChain(s,chain,f);
            string previous=node(chain.Hops[0]);
            for(int i=1;i<chain.Hops.Length;i++){
                string current=chain.Hops[i];
                string id="MHL_"+Hash(chain.Name)+"_"+i;
                string alias=i==chain.Hops.Length-1?chain.Name:id;
                if(s.Has(id))throw new Exception("内部线路名称冲突，请更换代理链名称。");
                var raw=f.Proxies.FirstOrDefault(p=>Name(p)==current);
                if(raw!=null){
                    var copy=new Map(raw);
                    copy["name"]=alias;copy["dialer-proxy"]=previous;
                    f.Proxies.Add(copy);
                }else{
                    var providers=(Map)cfg["proxy-providers"];
                    string original=f.Aliases.TryGetValue(current,out string n)?n:current;
                    var pool=new Map{{"type","file"},{"path",((Map)providers["MHL_LINKS"])["path"]},
                        {"filter","^"+LiteralRE(original)+"$"},{"override",new Map{{"dialer-proxy",previous}}}};
                    providers[id]=pool;
                    f.Groups.Add(new Map{{"type","select"},{"name",alias},{"use",new[]{id}},{"empty-fallback","REJECT"}});
                }
                previous=alias;
            }
        }
    }
}
}
