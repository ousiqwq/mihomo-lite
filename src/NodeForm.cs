// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Net;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using static MihomoLite.Engine;
using static MihomoLite.Skin;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace MihomoLite {
class NodeForm:Sheet {
    static readonly string[] types={"vmess","vless","anytls","trojan","ss","hysteria2","tuic","http","socks5"};
    static readonly string[] names={"VMess","VLESS","AnyTLS","Trojan","Shadowsocks","Hysteria 2","TUIC v5","HTTP / HTTPS","SOCKS5"};
    static readonly string[] ss={"aes-128-gcm","aes-256-gcm","chacha20-ietf-poly1305","xchacha20-ietf-poly1305","2022-blake3-aes-128-gcm","2022-blake3-aes-256-gcm","2022-blake3-chacha20-poly1305","aes-128-cfb","aes-256-cfb","aes-128-ctr","aes-256-ctr"};
    static readonly string[] vm={"auto","aes-128-gcm","chacha20-poly1305","none","zero"};
    static readonly string[] transport={"tcp","ws","grpc"};
    readonly Dictionary<string,string> values=new Dictionary<string,string>();
    Map seed;string old,proto;
    bool auth=>proto=="socks5"||proto=="http";
    bool uuid=>proto=="vmess"||proto=="vless"||proto=="tuic";
    bool transportable=>proto=="vmess"||proto=="vless"||proto=="trojan";
    bool optionalTLS=>proto=="vmess"||proto=="vless"||auth;
    bool tls=>optionalTLS?Yes("tls"):proto!="ss";
    string sni=>proto=="vmess"||proto=="vless"?"servername":"sni";
    public static bool Supports(Map m){
        var p=Field(m,"type");
        return types.Contains(p)&&(p!="tuic"||!m.ContainsKey("token"))&&(!(p=="vmess"||p=="vless"||p=="trojan")||transport.Contains(Field(m,"network","tcp")));
    }
    public static string TitleOf(string type){int i=Array.IndexOf(types,type);return i<0?type:names[i];}
    public NodeForm(Tray ctl,Map m):base(ctl,m==null?"添加节点":"编辑节点",596,632,m==null?"添加节点":"保存修改"){
        seed=m;old=Field(m,"name",null);proto=Field(m,"type","vmess");
        Setup(m);
        Save=s=>SaveNode(s,Build(),old);
        DrawFields();
    }
    static Map SubMap(Map map,string id)=>map!=null&&map.TryGetValue(id,out var a)&&a is Map sub?sub:new Map();
    void Setup(Map m){
        values.Clear();
        foreach(string key in new[]{"name","server","uuid","username","password","flow","obfs-password","client-fingerprint","up","down","sni","servername"})values[key]=Field(m,key);
        values["alpn"]=String.Join(", ",Items(m,"alpn"));
        values["port"]=Field(m,"port",proto=="socks5"?"1080":proto=="http"?"8080":"443");
        values["cipher"]=Field(m,"cipher",proto=="ss"?ss[0]:"auto");
        values["alterId"]=Field(m,"alterId","0");
        values["network"]=Field(m,"network","tcp");
        values["tls"]=Field(m,"tls",m==null&&!auth?"true":"false");
        values["skip-cert-verify"]=Field(m,"skip-cert-verify","false");
        values["udp"]=Field(m,"udp",m==null?"true":"false");
        values["ws-path"]=Field(SubMap(m,"ws-opts"),"path","/");
        values["ws-host"]=Field(SubMap(SubMap(m,"ws-opts"),"headers"),"Host");
        values["grpc"]=Field(SubMap(m,"grpc-opts"),"grpc-service-name");
        values["public-key"]=Field(SubMap(m,"reality-opts"),"public-key");
        values["short-id"]=Field(SubMap(m,"reality-opts"),"short-id");
    }
    bool Yes(string k)=>values[k].Equals("true",StringComparison.OrdinalIgnoreCase);
    string V(string k)=>k=="password"?values[k]:values[k].Trim();
    void BoxField(string key,string caption,int col,int y,bool password=false,int width=267){
        int x=col==0?22:307;
        var input=FieldBox(caption,V(key),x,y,width,password);
        input.TextChanged+=(o,e)=>values[key]=input.Text;
        if(password)Btn(panel,"",x+width-32,y,32,25,()=>{input.UseSystemPasswordChar=!input.UseSystemPasswordChar;},"bare","\uE7B3","显示或隐藏");
    }
    void PickField(string key,string caption,int col,int y,string[] opts,bool redraw=false){
        string[] options=opts.Contains(V(key))?opts:opts.Concat(new[]{V(key)}).ToArray();
        Select(caption,col==0?22:307,y,267,options.Select(x=>x==""?"默认（无流控）":x).ToArray(),Array.IndexOf(options,V(key)),i=>{values[key]=options[i];if(redraw)DrawFields();});
    }
    void Flag(string key,string text,int x,int w,bool redraw=false){
        Check(text,x,520,Yes(key),v=>{values[key]=v?"true":"false";if(redraw)DrawFields();},w);
    }
    void DrawFields(){
        int compact=proto=="ss"?226:transportable&&(V("network")!="tcp"||proto=="vless"&&tls)?0:transportable||proto=="hysteria2"?76:151;
        if(!tls&&optionalTLS&&!transportable)compact+=75;
        int previous=VH;VH=632-compact;
        if(previous!=VH){
            ClientSize=new Size(D(VW),D(VH));panel.Height=D(VH-68);
            foreach(Control item in Controls)if(item!=panel)item.Top+=D(VH)-D(previous);
            if(Visible&&Bottom>Screen.FromControl(this).WorkingArea.Bottom)Top=Math.Max(0,Screen.FromControl(this).WorkingArea.Bottom-Height-8);
        }
        panel.SuspendLayout();ResetPanel(panel);
        var p=Select("协议",22,12,267,names,Array.IndexOf(types,proto),i=>{
            if(proto==types[i])return;
            var fields=new[]{"name","server","port"}.ToDictionary(k=>k,k=>V(k));
            proto=types[i];Setup(null);
            foreach(var x in fields)if(x.Key!="port"||!new[]{"443","1080","8080"}.Contains(x.Value))values[x.Key]=x.Value;
            DrawFields();
        });
        p.Enabled=old==null;BoxField("name","节点名称",1,12);
        BoxField("server","服务器地址 · 域名或 IP",0,88,false,406);
        var port=FieldBox("端口",V("port"),444,88,130);port.TextChanged+=(o,e)=>values["port"]=port.Text;
        int y=164;
        if(uuid){
            BoxField("uuid","用户 ID  ·  UUID",0,y,true);
            if(proto=="tuic")BoxField("password","密码",1,y,true);
            if(proto=="vmess")PickField("cipher","加密方式",1,y,vm);
            if(proto=="vless")PickField("flow","流控  ·  可留空",1,y,new[]{"","xtls-rprx-vision"});
        }else if(auth){
            BoxField("username","用户名  ·  可选",0,y);BoxField("password","密码  ·  可选",1,y,true);
        }else{
            BoxField("password","密码",0,y,true);
            if(proto=="ss")PickField("cipher","加密方式",1,y,ss);
            else if(proto=="hysteria2")BoxField("obfs-password","Salamander 混淆密码  ·  可选",1,y,true);
            else BoxField("client-fingerprint","浏览器指纹  ·  如 chrome",1,y);
        }
        if(transportable){
            PickField("network","传输协议",0,240,transport,true);
            if(proto=="vmess")BoxField("alterId","额外 ID  ·  alterId",1,240);
            else if(proto=="vless")BoxField("client-fingerprint","浏览器指纹  ·  如 chrome",1,240);
            else BoxField("alpn","ALPN  ·  逗号分隔",1,240);
        }else if(proto=="hysteria2"){
            BoxField("up","上传带宽  ·  如 20 Mbps，可选",0,240);BoxField("down","下载带宽  ·  如 100 Mbps，可选",1,240);
        }
        int ty=transportable||proto=="hysteria2"?316:240;
        if(tls){
            BoxField(sni,"TLS 服务器名称  ·  SNI",0,ty);
            if(proto=="vmess")BoxField("client-fingerprint","浏览器指纹  ·  如 chrome",1,ty);
            else if(proto!="trojan")BoxField("alpn","ALPN  ·  逗号分隔，可选",1,ty);
        }
        if(transportable){
            if(V("network")=="ws"){BoxField("ws-path","WebSocket 路径",0,392);BoxField("ws-host","WebSocket Host",1,392);}
            else if(V("network")=="grpc")BoxField("grpc","gRPC 服务名称",0,392);
            else if(proto=="vless"&&tls){BoxField("public-key","Reality 公钥  ·  可选",0,392);BoxField("short-id","Reality Short ID",1,392);}
        }
        string hint=proto=="anytls"?"AnyTLS 默认使用 TLS。使用 IP 连接时请填写证书对应的 SNI。":
            proto=="ss"?"Shadowsocks 请使用与服务端一致的加密方式和密码。":
            proto=="vless"?"如需 Reality，请选择 TCP 并开启 TLS。":proto=="vmess"?"现代 VMess 节点的额外 ID 通常为 0。":"参数应与服务端保持一致。修改节点名称会同步更新分流引用。";
        if(old!=null&&!Data(snapshot).Local.Contains(old))hint="只编辑当前本地副本。更新订阅时，来源中的参数可能会覆盖修改。";
        LabelAt(hint,22,468-compact,553,37);
        if(optionalTLS)Flag("tls","TLS",22,118,true);
        if(proto!="http")Flag("udp","UDP",optionalTLS?166:22,135);
        if(tls)Flag("skip-cert-verify","跳过证书验证",331,234);
        foreach(Control item in panel.Controls)if(item.Top==D(520))item.Top=D(520-compact);
        panel.ResumeLayout(true);panel.Invalidate(true);
    }
    Map Build(){
        string name=V("name"),host=V("server");
        if(name=="")throw new Exception("请给节点起一个容易识别的名称。");
        if(Uri.CheckHostName(host)==UriHostNameType.Unknown)throw new Exception("服务器只填写域名或 IP，端口在右侧单独填写。");
        if(!int.TryParse(V("port"),out int port)||port<1||port>65535)throw new Exception("请输入 1 到 65535 之间的端口。");
        if(uuid&&!Guid.TryParse(V("uuid"),out var id))throw new Exception("请填写有效的 UUID。");
        if(!auth&&proto!="vmess"&&proto!="vless"&&V("password")=="")throw new Exception("请填写密码。");
        var n=seed==null?new Map():Codec().Deserialize<Map>(Json(seed));
        n["name"]=name;n["type"]=proto;n["server"]=host;n["port"]=port;
        void Opt(string key){if(V(key)!="")n[key]=V(key);else n.Remove(key);}
        if(uuid)n["uuid"]=V("uuid");
        if(auth)Opt("username");
        if(proto!="vmess"&&proto!="vless")Opt("password");
        if(proto!="http")n["udp"]=Yes("udp");
        if(proto=="vmess"||proto=="ss")n["cipher"]=V("cipher");
        if(proto=="vmess"){
            if(!int.TryParse(V("alterId"),out int alt)||alt<0||alt>65535)throw new Exception("额外 ID 应为 0 到 65535 的整数。");
            n["alterId"]=alt;
        }
        if(proto=="vless")Opt("flow");
        if(proto=="hysteria2"){
            Opt("up");Opt("down");Opt("obfs-password");
            if(V("obfs-password")!="")n["obfs"]="salamander";else n.Remove("obfs");
        }
        if(optionalTLS)n["tls"]=tls;
        if(tls){
            Opt(sni);n["skip-cert-verify"]=Yes("skip-cert-verify");
            if(proto=="vmess"||proto=="vless"||proto=="anytls"||proto=="trojan")Opt("client-fingerprint");
            if(V("alpn")!="")n["alpn"]=V("alpn").Split(',','，').Select(x=>x.Trim()).Where(x=>x!="").ToArray();else n.Remove("alpn");
        }else{n.Remove("skip-cert-verify");n.Remove(sni);n.Remove("alpn");n.Remove("client-fingerprint");}
        if(transportable){
            n["network"]=V("network");
            if(V("network")=="ws"){
                Map ws=SubMap(n,"ws-opts");ws["path"]=V("ws-path")==""?"/":V("ws-path");
                Map headers=SubMap(ws,"headers");if(V("ws-host")!="")headers["Host"]=V("ws-host");else headers.Remove("Host");
                ws["headers"]=headers;n["ws-opts"]=ws;
            }else n.Remove("ws-opts");
            if(V("network")=="grpc"){var opt=SubMap(n,"grpc-opts");opt["grpc-service-name"]=V("grpc");n["grpc-opts"]=opt;}else n.Remove("grpc-opts");
            if(proto=="vless"){
                if(tls&&V("network")=="tcp"&&V("public-key")!=""){
                    var reality=SubMap(n,"reality-opts");reality["public-key"]=V("public-key");reality["short-id"]=V("short-id");n["reality-opts"]=reality;
                    if(V("client-fingerprint")=="")n["client-fingerprint"]="chrome";
                }else n.Remove("reality-opts");
            }
        }
        return n;
    }
}
}
