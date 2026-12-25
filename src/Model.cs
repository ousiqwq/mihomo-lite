// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace MihomoLite {
public class RoutePlan {
    public List<RuleSet> Sets=new List<RuleSet>();
    public bool ByGroup;
    public string Preset="plain",Fallback="direct",Selected="";
    public Dictionary<string,string> Routes=new Dictionary<string,string>();
    public Dictionary<string,string> Selections=new Dictionary<string,string>();
    public Dictionary<string,string> SourceTargets=new Dictionary<string,string>();
}
public class Settings:RoutePlan {
    public int Port=17890;
    public string Mode="rule", Stack="mixed", Plan=Engine.DefaultPlan;
    public bool Tun=false,ForceProxy=false;
    public Dictionary<string,RoutePlan> OtherPlans=new Dictionary<string,RoutePlan>();
    public string[] Nodes=new string[0], Groups=new string[0];
    public string Profile="", Kind="", Stamp="";
    public int Rules;
    public int Revision;
    public List<ProxyChain> Chains=new List<ProxyChain>();
    public bool Has(string name) => Nodes.Contains(name) || Groups.Contains(name) || Chains.Any(c=>c.Name==name);
}
public class Profile {
    public Dictionary<string,string> Aliases=new Dictionary<string,string>();
    public string Source="", Links="";
    public List<Map> Proxies=new List<Map>(), Groups=new List<Map>();
    public List<string> Rules=new List<string>();
    public List<string> Local=new List<string>(), Hidden=new List<string>();
    public Map RuleProviders=new Map();
}
public class Runtime {
    public int Pid, Api;
    public bool Elevated;
    public string Device="MihomoLite";
    public long Created;
    public string Key;
}
public static partial class Engine {
    public static readonly string Home=AppDomain.CurrentDomain.BaseDirectory;
    public static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MihomoLite");
    public static readonly string Exe=Path.Combine(Home,"mihomo.exe");
    public static readonly Encoding Utf=new UTF8Encoding(false);
    public static string PathOf(string name)=> Path.Combine(Dir,name);
    public static JavaScriptSerializer Codec()=>new JavaScriptSerializer{MaxJsonLength=48*1024*1024, RecursionLimit=90};
    public static string Json(object value)=>Codec().Serialize(value);
    public static T Read<T>(string name) where T:new(){
        string path=PathOf(name);
        return File.Exists(path)? Codec().Deserialize<T>(File.ReadAllText(path,Utf)) : new T();
    }
    public static void Write(string name,string data) {
        string path=PathOf(name), tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(tmp,data,Utf);
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static string Protect(string text)=>Convert.ToBase64String(ProtectedData.Protect(Utf.GetBytes(text),null,DataProtectionScope.CurrentUser));
    public static string Reveal(string text)=>Utf.GetString(ProtectedData.Unprotect(Convert.FromBase64String(text),null,DataProtectionScope.CurrentUser));
    public static Profile Data(Settings s)=>s.Profile==""?new Profile():Codec().Deserialize<Profile>(Reveal(s.Profile));
    public static Settings Load(){
        var s=Read<Settings>("settings.json");
        foreach(var plan in Plans(s))Reconcile(plan);
        return s;
    }
    public static Runtime RunInfo()=>Read<Runtime>("runtime.json");
    public static T Locked<T>(Func<T> work) {
        using(var m=new Mutex(false,@"Local\MihomoLite.Data."+Environment.UserName)){
            try{if(!m.WaitOne(45000))throw new Exception("另一项操作尚未完成。");}catch(AbandonedMutexException){}
            try{Directory.CreateDirectory(Dir); return work();}finally{m.ReleaseMutex();}
        }
    }
    public static string One(string val,params string[] allowed) {
        val=val.ToLowerInvariant();
        if(!allowed.Contains(val))throw new Exception("可选值为 "+String.Join(" / ",allowed));
        return val;
    }
    public static void SetMode(Settings s,string value){
        value=One(value,"rule","global","direct","proxy");
        if(value=="rule"){UsePlan(s,DefaultPlan);return;}
        s.ForceProxy=value=="proxy";s.Mode=s.ForceProxy?"rule":value;
    }
    public static string Normal(string input) {
        string x=input.Trim();
        if(x.Length==0 || x.Length>300)throw new Exception("请输入域名、IP 或 CIDR。");
        if(Regex.IsMatch(x,@"^(geosite|geoip):[a-z0-9_@!-]+$",RegexOptions.IgnoreCase))return x.ToLowerInvariant();
        var parts=x.Split('/');
        IPAddress ip;
        if(IPAddress.TryParse(parts[0],out ip)){
            bool v4=ip.AddressFamily==AddressFamily.InterNetwork;
            if((v4&&!Regex.IsMatch(parts[0],@"^(0|[1-9]\d{0,2})(\.(0|[1-9]\d{0,2})){3}$")) || parts.Length>2 || x.Contains("%"))throw new Exception("IP 格式有误 "+x);
            if(parts.Length==1)return ip.ToString();
            int n, bits=v4?32:128;
            if(!Int32.TryParse(parts[1],NumberStyles.None,CultureInfo.InvariantCulture,out n)||n>bits)throw new Exception("CIDR 前缀长度有误 "+x);
            byte[] b=ip.GetAddressBytes();
            for(int i=n;i<bits;i++) b[i/8]=(byte)(b[i/8]&~(128>>(i%8)));
            return new IPAddress(b).ToString()+(n==bits?"":"/"+n);
        }
        bool exact=x.StartsWith("=");
        if(exact)x=x.Substring(1);
        else if(x.StartsWith("*.")||x.StartsWith("+."))x=x.Substring(2);
        x=x.TrimEnd('.');
        try{x=new IdnMapping{UseStd3AsciiRules=true}.GetAscii(x).ToLowerInvariant();}catch{throw new Exception("域名格式有误 "+input);}
        if(x.Length>253||Regex.IsMatch(x,@"^[0-9.]+$")||x.Split('.').Any(p=>!Regex.IsMatch(p,@"^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?$")))throw new Exception("仅填写域名或 IP，不含协议和路径。");
        return (exact?"=":"")+x;
    }
    public static int Weight(string item) {
        if(item.StartsWith("geoip:"))return 0;
        if(item.StartsWith("geosite:"))return 1;
        if(item.StartsWith("="))return 2000;
        var p=item.Split('/'); IPAddress ip;
        if(IPAddress.TryParse(p[0],out ip))return 100+(p.Length==1?128:Int32.Parse(p[1]));
        return 1000+item.Length;
    }
    static string Rule(string item,string outbound){
        if(item.StartsWith("geosite:")||item.StartsWith("geoip:"))return item.Split(':')[0].ToUpperInvariant()+","+item.Split(':')[1]+","+outbound;
        IPAddress ip;
        if(IPAddress.TryParse(item.Split('/')[0],out ip)){
            bool v4=ip.AddressFamily==AddressFamily.InterNetwork;
            return (v4?"IP-CIDR,":"IP-CIDR6,")+item+(item.Contains("/")?"":(v4?"/32":"/128"))+","+outbound;
        }
        return (item.StartsWith("=")?"DOMAIN,"+item.Substring(1):"DOMAIN-SUFFIX,"+item)+","+outbound;
    }
    public static string Target(Settings s,string value){
        if(value=="direct"||value=="proxy"||value=="reject")return value;
        string name=value.StartsWith("node:")?value.Substring(5):value;
        if(!s.Has(name))throw new Exception("找不到节点或组「"+name+"」。请检查分流及默认出口。");
        return "node:"+name;
    }
    public static IEnumerable<string> Entries(string text) =>Regex.Split(text,@"[\s,，;；]+").Where(p=>p!=""&&!p.StartsWith("#")).Select(Normal).Distinct();
    static string Name(Map item) =>item.ContainsKey("name")?Convert.ToString(item["name"]):"";
    static void CheckName(string name) {
        if(String.IsNullOrWhiteSpace(name)||name.Any(Char.IsControl)||name.Contains(",")||name.Trim()!=name||new[]{"GLOBAL","DIRECT","PASS","REJECT","REJECT-DROP","COMPATIBLE","MATCH","MHL_LINKS"}.Contains(name))
            throw new Exception("节点或组名不可为空、保留字、包含逗号或控制字符。请检查来源。");
    }
    public static void Import(Settings s,string text,string url=""){
        if(text.Length>8*1024*1024)throw new Exception("来源超过 8 MB。");
        text=text.Trim().TrimStart('\uFEFF');
        Profile f=new Profile{Source=url}; string[] names;
        if(Regex.IsMatch(text,@"(?m)^\s*['""]?(proxies|proxy-groups|proxy-providers)['""]?\s*:")||text.StartsWith("{")){
            ImportYaml(text,f);
            names=f.Proxies.Select(Name).ToArray();
        } else {
            if(!text.Contains("://")){
                try { string b=Regex.Replace(text,@"\s","").Replace('-','+').Replace('_','/');
                      text=Utf.GetString(Convert.FromBase64String(b.PadRight((b.Length+3)/4*4,'='))); }
                catch{throw new Exception("未识别到 Clash YAML、分享链接或 Base64 订阅。");}
            }
            if(!Regex.IsMatch(text,@"(?m)^\s*[a-zA-Z0-9+.-]+://"))throw new Exception("没有可解析的节点链接。");
            f.Links=text; names=Discover(text);
        }
        if(names.Length==0)throw new Exception("没有有效节点。请提供含 proxies 的 YAML 或分享链接。");
        var old=Data(s);
        f.Local=old.Local;
        if(f.Links!=""&&old.Source==url){
            foreach(var alias in old.Aliases)if(names.Contains(alias.Value))f.Aliases[alias.Key]=alias.Value;
            var viewNames=f.Aliases.ToDictionary(k=>k.Value,k=>k.Key);
            names=names.Select(n=>viewNames.TryGetValue(n,out string view)?view:n).ToArray();
        }
        f.Proxies.AddRange(old.Proxies.Where(p=>f.Local.Contains(Name(p))));
        names=f.Local.Concat(names).ToArray();
        var groups=f.Groups.Select(Name).ToArray();
        var seen=new HashSet<string>();
        foreach(string name in names.Concat(groups)){CheckName(name);if(!seen.Add(name))throw new Exception("重名节点或组 "+name);}
        s.Nodes=names; s.Groups=groups; s.Rules=f.Rules.Count;
        foreach(var p in Plans(s)){
            p.SourceTargets=p.SourceTargets.Where(x=>f.Rules.Contains(x.Key)).ToDictionary(x=>x.Key,x=>x.Value);
            if(!s.Has(p.Selected))p.Selected=names.First();
            foreach(string k in p.Selections.Keys.ToList())if(!groups.Contains(k)||!(s.Has(p.Selections[k])||p.Selections[k]=="DIRECT"))p.Selections.Remove(k);
            if(p.Preset=="source"&&s.Rules==0)p.Preset="plain";
        }
        s.Kind=(url==""?"本地导入":"HTTPS 订阅")+(f.Links==""?" · YAML":" · 分享链接");
        s.Stamp=DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        s.Profile=Protect(Json(f));
    }
    public static string Download(string link) {
        Uri u;
        if(!Uri.TryCreate(link,UriKind.Absolute,out u)||u.Scheme!="https")throw new Exception("订阅地址必须使用 HTTPS。");
        try {
            for(int n=0;n<5;n++){
                var req=(HttpWebRequest)WebRequest.Create(u);
                req.UserAgent="clash.meta/MihomoLite";req.Timeout=15000;req.ReadWriteTimeout=15000;
                req.AllowAutoRedirect=false;req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
                using(var res=(HttpWebResponse)req.GetResponse()){
                    if((int)res.StatusCode/100==3){
                        u=new Uri(u,res.Headers["Location"]); if(u.Scheme!="https")break;
                        continue;
                    }
                    using(var stream=res.GetResponseStream())using(var buf=new MemoryStream()){
                        byte[] b=new byte[16384];int count;
                        while((count=stream.Read(b,0,b.Length))>0){if(buf.Length+count>8388608)throw new Exception();buf.Write(b,0,count);}
                        return Utf.GetString(buf.ToArray());
                    }
                }
            }
        }catch(WebException e){throw new Exception("订阅下载失败 ("+e.Status+")。请检查网络、地址与权限。");}
        catch{throw new Exception("无法读取订阅。请确认大小不超过 8 MB。");}
        throw new Exception("订阅重定向异常。");
    }
    static object ConvertYaml(YamlNode node,int depth,ref int space){
        if(depth>40 || --space<0)throw new Exception("YAML 嵌套或引用过多。");
        if(node is YamlMappingNode m){
            var d=new Map();
            foreach(var x in m.Children){
                if(!(x.Key is YamlScalarNode key)||key.Value=="__type")throw new Exception("配置包含不支持的键。");
                object v=ConvertYaml(x.Value,depth+1,ref space);
                if(key.Value=="<<"&&v is Map copy){foreach(var y in copy)if(!d.ContainsKey(y.Key))d[y.Key]=y.Value;}
                else d[key.Value]=v;
            }
            return d;
        }
        if(node is YamlSequenceNode seq){
            var list=new List<object>();foreach(var c in seq.Children)list.Add(ConvertYaml(c,depth+1,ref space));return list;
        }
        var a=(YamlScalarNode)node; string val=a.Value??"";
        if(a.Style==ScalarStyle.Plain){
            if(val=="true"||val=="false")return val=="true";
            if(Regex.IsMatch(val,@"^-?(0|[1-9]\d{0,8})$"))return Int32.Parse(val,CultureInfo.InvariantCulture);
        }
        return val;
    }
    static void ImportYaml(string text,Profile profile){
        try {
            var yaml=new YamlStream();yaml.Load(new StringReader(text));
            int space=300000;
            var map=(Map)ConvertYaml(yaml.Documents.Single().RootNode,0,ref space);
            if(map.ContainsKey("proxies"))profile.Proxies=((List<object>)map["proxies"]).Cast<Map>().ToList();
            if(map.ContainsKey("proxy-groups"))profile.Groups=((List<object>)map["proxy-groups"]).Cast<Map>().Where(g=>Name(g)!="GLOBAL").ToList();
            if(map.ContainsKey("rules"))profile.Rules=((List<object>)map["rules"]).Cast<string>().ToList();
            if(map.ContainsKey("rule-providers"))profile.RuleProviders=(Map)map["rule-providers"];
        }catch(Exception ex){if(ex is YamlException y)throw new Exception("YAML 解析失败，检查第 "+y.Start.Line+" 行。");throw new Exception("请使用含内联 proxies 的单文档 YAML。");}
        if(profile.Groups.Any(g=>g.ContainsKey("use")))throw new Exception("暂不支持依赖外部 proxy-providers 的组。请导入含完整节点的订阅。");
    }
    static string LiteralRE(string v)=>Regex.Replace(v,@"[\\.+*?()\[\]{}^$|]",m=>"\\"+m.Value);
    static Map Group(string name,params string[] members)=>new Map{{"name",name},{"type","select"},{"proxies",members}};
    public static Map Generate(Settings s,Runtime rt,bool writeFiles=true) {
        var f=Data(s); var groups=f.Groups;
        var cfg=new Map{
          {"mixed-port",s.Port},{"allow-lan",false},{"bind-address","127.0.0.1"},{"mode",s.Mode},{"ipv6",true},
          {"log-level","warning"},{"external-controller","127.0.0.1:"+rt.Api},{"secret",rt.Key},
          {"profile",new Map{{"store-selected",false}}},{"proxies",f.Proxies},{"proxy-groups",groups},
          {"tun",new Map{{"enable",s.Tun},{"stack",s.Stack},{"device",rt.Device},{"auto-route",true},{"auto-detect-interface",true},{"dns-hijack",new[]{"any:53","tcp://any:53"}}}},
          {"dns",new Map{{"enable",s.Tun},{"enhanced-mode","fake-ip"},{"fake-ip-range","198.18.0.1/16"},{"ipv6",true},{"nameserver",new[]{"https://223.5.5.5/dns-query","https://1.12.12.12/dns-query"}},{"fake-ip-filter",new[]{"*.lan","*.local","localhost"}}}}
        };
        if(f.Links!=""){
            string file="links-"+Hash(f.Links)+".txt";
            if(writeFiles&&!File.Exists(PathOf(file)))Write(file,f.Links);
            var pool=new Map{{"type","file"},{"path","./"+file}};
            if(f.Hidden.Count>0)pool["exclude-filter"]="^("+String.Join("|",f.Hidden.Select(LiteralRE))+")$";
            cfg["proxy-providers"]=new Map{{"MHL_LINKS",pool}};
        }
        var aliases=new Dictionary<string,string>();
        string Node(string name) {
            if(!s.Has(name))throw new Exception("节点不存在 "+name);
            if(f.Links==""||f.Local.Contains(name)||Chain(s,name)!=null)return name;
            if(!aliases.ContainsKey(name)){
                string id="线路 · "+name;aliases[name]=id;
                string raw=f.Aliases.TryGetValue(name,out string original)?original:name;
                groups.Add(new Map{{"name",id},{"type","select"},{"use",new[]{"MHL_LINKS"}},{"filter","^"+LiteralRE(raw)+"$"},{"empty-fallback","REJECT"}});
            }
            return aliases[name];
        }
        string Proxy()=>s.Selected==""?"REJECT":Node(s.Selected);
        string Resolve(string value){
            switch(Target(s,value)){case "direct":return "DIRECT";case "proxy":return Proxy();case "reject":return "REJECT";default:return Node(value.Substring(5));}
        }
        foreach(var g in groups){
            if(s.Selections.TryGetValue(Name(g),out var chosen)&&g.ContainsKey("proxies")){
                var options=((IEnumerable)g["proxies"]).Cast<string>().ToList();
                if(options.Remove(chosen)){options.Insert(0,chosen);g["proxies"]=options;}
            }
        }
        GenerateChains(s,f,cfg,Node);
        groups.Add(Group("GLOBAL",Proxy()));
        var rules=ActiveKeys(s).Select(k=>Rule(k,Resolve(s.Routes[k]))).ToList();
        if(EffectivePreset(s)=="china"){
            rules.AddRange(new[]{"DOMAIN-SUFFIX,local,DIRECT","DOMAIN-SUFFIX,lan,DIRECT","IP-CIDR,127.0.0.0/8,DIRECT,no-resolve","IP-CIDR,10.0.0.0/8,DIRECT,no-resolve","IP-CIDR,172.16.0.0/12,DIRECT,no-resolve","IP-CIDR,192.168.0.0/16,DIRECT,no-resolve","IP-CIDR6,fc00::/7,DIRECT,no-resolve","IP-CIDR6,::1/128,DIRECT,no-resolve","GEOSITE,cn,DIRECT","GEOIP,CN,DIRECT"});
        }
        if(EffectivePreset(s)=="source"){
            if(f.Rules.Count==0)throw new Exception("当前来源没有内置规则。");
            var providers=new Map();
            foreach(var item in f.RuleProviders){
                var rule=(Map)item.Value;
                if(Convert.ToString(rule["type"])=="http"&&rule.TryGetValue("url",out var url)&&Uri.TryCreate(Convert.ToString(url),UriKind.Absolute,out Uri u)&&u.Scheme=="https"){
                    rule["path"]="./rules/"+Hash(u.AbsoluteUri);
                }else if(Convert.ToString(rule["type"])!="inline")throw new Exception("来源仅支持 HTTPS 或内联规则集。");
                providers[item.Key]=rule;
            }
            cfg["rule-providers"]=providers;
            foreach(var rule in f.Rules.Where(r=>!Terminal(r)))
                rules.Add(s.SourceTargets.TryGetValue(rule,out string dest)?WithOutlet(rule,Resolve(dest)):rule);
        }
        rules.Add("MATCH,"+Resolve(EffectiveFallback(s)));cfg["rules"]=rules;
        return cfg;
    }
    static string Hash(string s){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Utf.GetBytes(s)),0,12).Replace("-","");}
}
}
