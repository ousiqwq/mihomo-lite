// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using static MihomoLite.Engine;
namespace MihomoLite {
class Cli{
    const string Help=
        "mhctl  ·  Mihomo Lite\r\n"+
        "  status | check | start | stop | restart | ui\r\n"+
        "  mode rule|global|direct|proxy   tun on|off      stack mixed|system|gvisor|mips\r\n"+
        "  system on|off                 port 17890\r\n"+
        "  startup system|tun on|off     startup stack mixed|system|gvisor|mips\r\n"+
        "  import <文件路径>             import -       subscribe -      refresh\r\n"+
        "  nodes                         select <节点或组名>\r\n"+
        "  group <手动组名> [成员名]     rules          source-rules\r\n"+
        "  preset plain|china|source     fallback direct|proxy|reject|node:名称\r\n"+
        "  route list                    route add <出口> <域名或IP> ...\r\n"+
        "  route remove <域名或IP> ...   route clear --yes\r\n"+
        "  plan list | new <名称> | save <名称> | use <名称>\r\n"+
        "  plan rename <旧名> <新名> | delete <名称> --yes\r\n"+
        "  node rename <旧名> <新名>     autostart on|admin|off\r\n"+
        "  ruleset list | show <组名> | icons | order specific|group\r\n"+
        "  ruleset put <组名> <图标> <出口> <条件> ...    ruleset target <组名> <出口>\r\n"+
        "  ruleset rename <组名> <新名> | enable <组名> on|off | move <组名> <序号>\r\n"+
        "  ruleset delete <组名> --yes\r\n"+
        "  chain list | show <链名> | put <链名> <入口> [中转 ...] <出口>\r\n"+
        "  chain rename <旧名> <新名> | delete <链名> [替代出口名] --yes\r\n"+
        "用 select <链名> 设为默认，或将规则组出口设为 node:链名。\r\n"+
        "出口可用 direct、proxy、reject 或 node:名称。添加相同目标会改写出口。\r\n"+
        "普通域名匹配子域，前置 = 精确匹配。支持 CIDR、geosite:cn、geoip:cn。\r\n"+
        "import - 从标准输入读取 YAML 或分享链接。subscribe - 从标准输入读取 HTTPS 地址。\r\n"+
        "mode proxy 临时沿用当前方案的自定义分流，其余走代理。mode rule 恢复默认规则分流。\r\n"+
        "plan save 复制当前规则方案，plan new 新建空方案。startup 设置下次启动选项。未启动时 tun 和 system 也会保存选择。\r\n"+
        "以管理员身份执行 autostart admin 可注册当前用户的管理员登录任务。autostart off 关闭自启。";
    static int Main(string[] args){
        if(args.Length==1&&args[0]=="--register-login"){
            try{RegisterLoginOnly();return 0;}
            catch(Exception e){Console.OutputEncoding=Utf;Console.Error.WriteLine("注册任务失败（0x"+e.HResult.ToString("X8")+"）。"+e.Message);return 1;}
        }
        Console.OutputEncoding=Utf;if(Console.IsInputRedirected)Console.InputEncoding=Utf;
        if(args.Length==0||new[]{"help","--help","-h"}.Contains(args[0])){Console.WriteLine(Help);return 0;}
        try{
            if(args[0]=="ui"){Detached(Gui,"",Home).Dispose();return 0;}
            string input=null;
            if(args.Length==2&&args[1]=="-"&&(args[0]=="subscribe"||args[0]=="import"))input=Console.In.ReadToEnd().Trim();
            object result=Locked(()=>Execute(args,input));
            Console.WriteLine(Json(result));return 0;
        }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
    }
    static object Execute(string[] a,string input){
        string op=a[0];var s=Load();
        string Arg(int i)=>a.Length>i?a[i]:throw new Exception("参数不足。请运行 mhctl help。");
        void Count(int n){if(a.Length!=n)throw new Exception("参数数量错误，含空格的名称请加引号。");}
        switch(op){
            case "status":Count(1);return Status();
            case "check":Count(1);Commit(s,true);return new{valid=true};
            case "start":case "restart":
                Count(1);if(op=="restart")Restart(s);else Start(s);
                Detached(Gui,"--tray",Home).Dispose();
                return Status();
            case "stop":Count(1);Stop();return Status();
            case "startup":Count(3);Configure(a[1],a[2]);return Status();
            case "autostart":
                Count(2);string boot=One(a[1],"on","admin","off");
                AutoStart(boot!="off",boot=="admin");
                return new{autoStart=AutoStart(),adminAutoStart=AdminLogin()};
            case "node":Count(4);One(Arg(1),"rename");RenameNode(s,a[2],a[3]);break;
            case "plan":
                switch(Arg(1)){
                    case "list":Count(2);return new{current=s.Plan,active=ActiveLabel(s),plans=PlanNames(s)};
                    case "new":case "save":Count(3);CreatePlan(s,a[2],a[1]=="save");break;
                    case "use":Count(3);UsePlan(s,a[2]);break;
                    case "rename":Count(4);RenamePlan(s,a[2],a[3]);break;
                    case "delete":Count(4);One(a[3],"--yes");DeletePlan(s,a[2]);break;
                    default:throw new Exception("可用 plan list / new / save / use / rename / delete。");
                }break;
            case "nodes":Count(1);return new{nodes=s.Nodes,groups=s.Groups,chains=s.Chains.Select(x=>x.Name),selected=s.Selected};
            case "chain":
                switch(Arg(1)){
                    case "list":Count(2);return s.Chains;
                    case "show":Count(3);var c=FindChain(s,a[2]);return new{c.Name,c.Hops,uses=References(s,c.Name)};
                    case "put":Arg(4);SaveChain(s,Chain(s,a[2])?.Name,a[2],a.Skip(3).ToArray());break;
                    case "rename":Count(4);SaveChain(s,a[2],a[3],FindChain(s,a[2]).Hops);break;
                    case "delete":
                        if(a.Length!=5)Count(4);
                        One(a.Last(),"--yes");DeleteChain(s,a[2],a.Length==5?a[3]:null);break;
                    default:throw new Exception("可用 chain list / show / put / rename / delete。");
                }break;
            case "rules":Count(1);return LiveRules();
            case "source-rules":Count(1);return Data(s).Rules;
            case "group":
                if(a.Length==2)return new{members=Members(Data(s),Arg(1)),choice=s.Selections.ContainsKey(Arg(1))?s.Selections[Arg(1)]:""};
                Count(3);Pick(s,Arg(1),Arg(2));break;
            case "ruleset":
                switch(Arg(1)){
                    case "list":Count(2);return new{order=s.ByGroup?"group":"specific",sets=s.Sets.Select(x=>new{x.Name,x.Icon,x.Enabled,count=x.Keys.Count,target=SetTarget(s,x)})};
                    case "icons":Count(2);return Icons;
                    case "order":Count(3);s.ByGroup=One(a[2],"specific","group")=="group";break;
                    case "put":
                        Arg(5);
                        var old=s.Sets.FirstOrDefault(x=>x.Name==a[2]);
                        PutSet(s,old?.Name,a[2],a[3],a[4],Entries(string.Join("\n",a.Skip(5))),old?.Enabled??true);break;
                    default:
                        var bucket=FindSet(s,Arg(2));
                        if(a[1]=="show"){Count(3);return new{bucket.Name,bucket.Icon,bucket.Enabled,target=SetTarget(s,bucket),entries=bucket.Keys};}
                        Count(4);
                        switch(a[1]){
                            case "target":SetOutlet(s,bucket,a[3]);break;
                            case "rename":PutSet(s,bucket.Name,a[3],bucket.Icon,SetTarget(s,bucket),bucket.Keys,bucket.Enabled);break;
                            case "enable":bucket.Enabled=One(a[3],"on","off")=="on";break;
                            case "move":MoveSet(s,bucket,Int32.Parse(a[3])-1);break;
                            case "delete":One(a[3],"--yes");DropSet(s,bucket);break;
                            default:throw new Exception("未知规则组操作。请运行 mhctl help。");
                        }break;
                }break;
            case "route":
                switch(Arg(1)){
                    case "list":Count(2);return s.Routes;
                    case "add":case "remove":
                        bool add=a[1]=="add";int start=add?3:2;Arg(start);
                        var entries=Entries(String.Join("\n",a.Skip(start))).ToArray();
                        if(entries.Length==0)throw new Exception("请输入至少一个地址。");
                        UpdateFlat(s,entries,add?Target(s,a[2]):null);break;
                    case "clear":Count(3);One(Arg(2),"--yes");s.Routes.Clear();s.Sets.Clear();break;
                    default:throw new Exception("可用 route list / add / remove / clear。");
                }break;
            case "refresh":
                Count(1);string url=Data(s).Source;if(url=="")throw new Exception("尚未设置 HTTPS 订阅。");Import(s,Download(url),url);break;
            default:
                Count(2);string v=a[1];
                if((op=="tun"||op=="stack"||op=="system")&&!Alive(RunInfo())){Configure(op,v);return Status();}
                switch(op){
                    case "mode":SetMode(s,v);break;
                    case "tun":
                        if(One(v,"on","off")=="on"){EnableTun(s);return Status();}
                        s.Tun=false;break;
                    case "stack":s.Stack=One(v,"mixed","system","gvisor","mips");break;
                    case "system":if(One(v,"on","off")=="on")ProxyOn();else ProxyOff();Configure(op,v);return Status();
                    case "port":s.Port=Int32.Parse(v);break;
                    case "select":if(!s.Has(v))throw new Exception("未找到该节点或组。");s.Selected=v;break;
                    case "fallback":ResumePlan(s);s.Fallback=Target(s,v);break;
                    case "preset":ResumePlan(s);s.Preset=One(v,"plain","china","source");break;
                    case "import":Import(s,v=="-"?input:File.ReadAllText(Path.GetFullPath(v),Utf));break;
                    case "subscribe":if(v!="-")throw new Exception("请通过标准输入向 mhctl subscribe - 提供 HTTPS 地址。");Import(s,Download(input),input);break;
                    default:throw new Exception("未知命令。请运行 mhctl help。");
                }break;
        }
        Commit(s);if(op=="tun"||op=="stack")Configure(op,a[1]);return Status();
    }
}
}
