// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections;
using static MihomoLite.Skin;
using static MihomoLite.Engine;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace MihomoLite {
partial class MainWindow:View {
    readonly Tray ctl;
    Settings S=>ctl.State;
    Profile decoded;
    Profile profile=>decoded??(decoded=Data(S));
    string decoding;
    bool RowsReady(){
        if(decoded!=null||S.Profile=="")return true;
        rows.Draw=g=>Txt(g,"正在读取节点和规则…",0,35,W,36,Dim,14,false,1);
        rows.Invalidate();
        if(decoding!=S.Profile)DecodeRows(S);
        return false;
    }
    async void DecodeRows(Settings source){
        string key=decoding=source.Profile;
        try{
            var result=await Task.Run(()=>Data(source));
            if(IsDisposed||S.Profile!=key||current!=2&&current!=3)return;
            decoded=result;
            if(current==2)NodeRows();else SourceRows();
        }catch(Exception){
            if(IsDisposed||S.Profile!=key||current!=2&&current!=3)return;
            rows.Draw=g=>Txt(g,"无法读取配置，请用原 Windows 账户打开并刷新。",0,35,W,36,Amber,14,false,1);
            rows.Invalidate();
        }finally{if(decoding==key)decoding=null;}
    }
    Canvas rail,body,rows;
    int current,page;string query="",feedback="";bool loading;
    readonly string[] labels={"概览","线路图","节点管理","分流方案"};
    readonly string[] glyphs={HomeIcon,FlowIcon,Server,Book};
    readonly string[] modeLabels={"规则分流","全局代理","全部直连","代理并保留分流"};
    readonly string[] presets={"仅自定义分流","国内及局域网直连","使用来源规则"};
    string[] Targets=>new[]{"direct","proxy","reject"}.Concat(Outbounds(S).Select(n=>"node:"+n)).ToArray();
    string Pretty(string v)=>v=="proxy"?"默认代理":v=="direct"?"直连":v=="reject"?"拒绝":v.StartsWith("node:")?v.Substring(5):v;
    Color Hue(string v)=>v=="direct"?Jade:v=="reject"?Red:v=="proxy"?Blue:Purple;
    string DefaultText=>S.Selected==""?"未选择节点":S.Selected;
    int ModeIndex=>S.Mode=="global"?1:S.Mode=="direct"?2:S.ForceProxy?3:S.Plan==DefaultPlan?0:4;
    public MainWindow(Tray owner):base(910,622,"Mihomo Lite"+(Admin?"  ·  管理员":"")){
        ctl=owner;Icon=ctl.Icon;MinimizeBox=true;ShowInTaskbar=true;StartPosition=FormStartPosition.CenterScreen;
        rail=Area(this,0,0,182,VH,Rail);
        body=Area(this,208,0,W,VH,Base);
        SetupWindow();
        KeyPreview=true;KeyDown+=(o,e)=>{if(e.KeyCode==Keys.F5)ctl.Refresh(true);if(e.KeyCode==Keys.Escape)ctl.Collapse();};
        Sync(true);
    }
    public void Progress(bool busy,string text){
        loading=busy;body.Enabled=rail.Enabled=!busy;UseWaitCursor=busy;feedback=text;body.Invalidate();rail.Invalidate();
    }
    public void StatusChanged(){if(!IsDisposed)body.Invalidate();}
    public void Sync(bool all){
        if(IsDisposed)return;
        if(all)decoded=null;RepaintAll();
    }
    public void Page(int n){if(n!=2&&n!=3)decoded=null;current=n;page=0;query="";feedback="";RepaintAll();Persist();}
    public void RepaintAll(){
        if(IsDisposed||body==null)return;
        SuspendLayout();BackColor=Base;ForeColor=Ink;Frame(this);
        rail.SuspendLayout();body.SuspendLayout();
        tip.RemoveAll();ResetPanel(rail);ResetPanel(body);rows=null;
        rail.BackColor=Rail;body.BackColor=Base;
        Navigation();
        switch(current){
            case 0:Overview();break;
            case 1:Flow();break;
            case 2:Nodes();break;
            case 3:Library();break;
        }
        rail.ResumeLayout();body.ResumeLayout();ResumeLayout(true);Invalidate(true);
    }
    void Navigation(){
        bool adminBoot=ctl.AdminBoot;
        rail.Draw=g=>{
            Stroke(g,Line,181,0,181,VH);
            Rect(g,Jade,18,23,34,34,10);
            using(var pen=new Pen(JadeText,2.9f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
                g.DrawLines(pen,new Point[]{new Point(26,47),new Point(26,33),new Point(35,42),new Point(44,33),new Point(44,47)});
            Txt(g,"Mihomo Lite",61,19,118,41,Ink,17,true);
            Stroke(g,Line,20,300,159,300);
            g.TranslateTransform(0,Tall);
            Txt(g,"开机自启",21,365,95,31,Ink,14);
            Txt(g,adminBoot?"管理员 · 登录启动内核":"登录后在托盘启动内核",21,395,154,25,Dim,12);
            Txt(g,"外观",20,445,50,24,Sub,13);Txt(g,Modes[Mode],68,445,92,24,Dim,12,false,2);
            Rect(g,Well,17,477,148,41,9,Line);
            Stroke(g,Line,20,537,159,537);
        };
        int[] order={0,2,1,3};
        for(int k=0;k<4;k++){
            int i=order[k];bool active=i==current;
            PaintButton(rail,labels[i],13,86+49*k,155,42,()=>Page(i),(g,b)=>{
                Rect(g,active?JadeSoft:b.Hot?Hover:Rail,0,0,b.W,b.H,9);
                Ico(g,glyphs[i],23,21,active?Jade:Sub,17);Txt(g,labels[i],42,0,94,42,active?Jade:Ink,14,active);
                if(i==1||i==2)Txt(g,(i==1?S.Sets.Count:S.Nodes.Length).ToString(),108,0,34,42,active?Jade:Dim,12,false,2);
            },Rail);
        }
        Btn(rail,Admin?"管理员权限":"以管理员打开",15,315+Tall,150,35,()=>ctl.Elevate(""),"bare",Shield).Enabled=!Admin;
        var boot=Toggle(rail,119,367+Tall,ctl.LoginEnabled,"登录时自动启动内核并收起到托盘",ctl.ToggleStartup,Rail);
        tip.SetToolTip(boot,adminBoot?"当前账户登录后以管理员权限启动托盘和内核，使用已保存的 TUN 设置。关闭此开关可移除登录任务。":"登录时按已保存的选择启动内核。可从托盘菜单设置管理员自启，避免登录时再次请求 TUN 授权。");
        for(int j=0;j<3;j++){
            int i=j;var c=PaintButton(rail,Modes[i],21+i*47,481+Tall,46,33,()=>{Change(i);RepaintAll();},(g,b)=>{
                Rect(g,Mode==i?JadeSoft:b.Hot?Hover:Well,0,0,46,33,7);
                Ico(g,new[]{"\uE7F4","\uE706","\uE708"}[i],23,17,Mode==i?Jade:Dim,17);
            },Well);tip.SetToolTip(c,Modes[i]);
        }
        Btn(rail,"收起到托盘",16,557+Tall,150,38,ctl.Collapse,"bare","\uE921");
    }
    void Header(Graphics g,string hint){
        Txt(g,labels[current],0,13,206,44,Ink,23,true);
        Txt(g,hint,1,55,W-1,22,Sub,13);
        var note=loading?feedback:ctl.Checking?"正在核对状态，暂时显示上次结果":ctl.RefreshError!=""?ctl.RefreshError:feedback;
        Txt(g,note==""?(ctl.Running?"内核运行中":"内核已停止")+"   ·   "+ActiveLabel(S):note,1,587+Tall,W-78,27,note==""?Dim:ctl.RefreshError!=""?Amber:Jade,12);
    }
    void RefreshButton(){Btn(body,"刷新",W-74,585+Tall,74,30,()=>{feedback="";ctl.Refresh(true);},"bare",RefreshIcon,"重新读取设置  F5");}
    void Waves(Graphics g){
        var state=g.Save();g.TranslateTransform(0,85);
        using(var shape=Shape(0,0,W-1,112,14)){
            using(var fill=new LinearGradientBrush(new Rectangle(0,0,W,112),Palette(0x19323A,0xE0F7F1),Palette(0x162638,0xE6EFFC),0f))g.FillPath(fill,shape);
            g.SetClip(shape);
            g.ScaleTransform(W/676f,1);
            for(int i=0;i<18;i++){
                float n=i/17f;
                using(var path=new GraphicsPath()){
                    path.AddBezier(217,88+n*29,268,108-n*88,318,-18+32*n,391,38+n*35);
                    path.AddBezier(391,38+n*35,464,94+38*n,513,-28+45*n,706,12+42*n);
                    using(var brush=new LinearGradientBrush(new Rectangle(217,0,495,109),Color.Transparent,Color.Transparent,0f)){
                        brush.InterpolationColors=new ColorBlend{Positions=new float[]{0,.32f,.56f,.86f,1},Colors=new[]{Color.Transparent,Color.FromArgb(115,Jade),Color.FromArgb(90,Blue),Color.FromArgb(52,Jade),Color.Transparent}};
                        using(var pen=new Pen(brush,.9f))g.DrawPath(pen,path);
                    }
                }
            }
        }
        g.Restore(state);
    }
    void Overview(){
        body.Draw=g=>{
            Header(g,S.Nodes.Length==0?"先添加一个节点，再选择哪些流量通过它。":S.Nodes.Length+" 个节点     ·     "+S.Sets.Count+" 组 / "+S.Routes.Count+" 项     ·     "+ActiveLabel(S));
            Waves(g);Color status=ctl.Running?Jade:Sub;
            Dot(g,Color.FromArgb(35,status),28,122,10);Dot(g,status,28,122,4.5f);
            Txt(g,ctl.Running?"内核运行中":"内核已停止",45,102,207,40,Ink,19,true);
            Txt(g,"127.0.0.1:"+S.Port,20,145,156,30,Sub,15);
            g.TranslateTransform(0,Tall/3);
            Rect(g,Box,0,213,W,191,13,Line);
            Txt(g,"分流方案",20,225,130,30,Ink,15,true);
            string ruleNote="「"+S.Plan+"」  ·  "+presets[Array.IndexOf(new[]{"plain","china","source"},S.Preset)]+"  ·  其余流量："+Pretty(S.Fallback);
            string[] notes={ruleNote,"全部请求走默认代理，原方案已保留。","全部请求直连，原方案已保留。","临时沿用「"+S.Plan+"」的手填分流，其余走代理。原方案不变。",ruleNote};
            Txt(g,notes[ModeIndex],20,308,W-40,24,Sub,13);
            Stroke(g,Line,20,340,W-20,340);Txt(g,"默认代理",20,352,110,39,Ink,14,true);
        };
        Btn(body,"线路图",W-102,18,102,35,()=>Page(1),"normal",FlowIcon);
        var start=Btn(body,ctl.Running?"停止内核":"启动内核",W-151,120,128,42,ctl.Toggle,ctl.Running?"normal":"primary",ctl.Running?"\uE71A":"\uE768");
        if(ctl.Pending)Btn(body,"重启并应用",W-298,120,134,42,()=>ctl.BeginStart(true),"primary",RefreshIcon,"重新启动内核，应用下方勾选项");
        start.Ground=Palette(0x172B39,0xE5F1F8);
        PaintButton(body,"复制代理地址",151,144,30,32,()=>{Clipboard.SetText("127.0.0.1:"+S.Port);feedback="已复制本机代理地址";body.Invalidate();},(g,b)=>Ico(g,Copy,15,16,b.Hot?Jade:Sub,15),Palette(0x18303A,0xE2F6F3));
        var pen=PaintButton(body,"修改端口",185,144,30,32,PortDialog,(g,b)=>Ico(g,Skin.Edit,15,16,b.Hot?Jade:Sub,15),Palette(0x18303A,0xE2F6F3));tip.SetToolTip(pen,"修改 HTTP / SOCKS5 混合端口");
        Btn(body,"管理方案",540+Wide,223+Tall/3,116,31,()=>Page(3),"bare",Book,"新建、复制和编辑方案",Box);
        for(int j=0;j<4;j++){
            int i=j;var b=Btn(body,modeLabels[i],20+i*(113+Wide/5),263+Tall/3,(i==3?143:106)+Wide/5,37,()=>ctl.Change(s=>SetMode(s,new[]{"rule","global","direct","proxy"}[i])),"normal","","",Box);b.Selected=ModeIndex==i;
        }
        Tile custom=null;custom=Btn(body,ModeIndex==4?S.Plan:"自定义",509+Wide/5*4,263+Tall/3,147+Wide-Wide/5*4,37,()=>PlanButton(custom,true),"choice","","选择自定义方案、新建或另存",Box);custom.Selected=ModeIndex==4;
        Tile pick=null;pick=Btn(body,S.Selected==""?"添加第一个节点":DefaultText,130,353+Tall/3,391+Wide,36,()=>SelectDefault(pick),"choice","","",Box);
        Btn(body,S.Nodes.Length==0?"添加节点":"管理节点",531+Wide,353+Tall/3,125,36,()=>{if(S.Nodes.Length==0)EditNode(null);else Page(2);},"tint",S.Nodes.Length==0?Add:Server,"",Box);
        int half=(W-14)/2;
        StartOption(0,half,false);StartOption(half+14,W-half-14,true);
        RefreshButton();
    }
    void SelectDefault(Control c){
        string[] a=Outbounds(S);
        if(a.Length==0){Page(2);return;}
        var names=a.Select(n=>Describe(S,n)).ToList();
        var currentChain=Chain(S,S.Selected);
        int create=names.Count;names.Add("＋ 新建代理链并设为默认…");
        if(currentChain!=null)names.Add("编辑当前代理链…");
        Popup(c,names,i=>{
            if(i<create)ctl.Change(s=>s.Selected=a[i]);
            else if(i==create)EditChain(null,null,(s,v)=>s.Selected=v.Substring(5));
            else EditChain(currentChain);
        },Array.IndexOf(a,S.Selected));
    }
    void SearchBox(int x,int y,int w,Action filter){
        var t=Input(body,x,y,w,35,query,false,false,"筛选");tip.SetToolTip(t,"输入名称或地址筛选");
        t.TextChanged+=(o,e)=>{query=t.Text;page=0;filter();};
    }
    void Pager(int total,int size,int y,Action refresh){
        int pages=Math.Max(1,(total+size-1)/size);page=Math.Max(0,Math.Min(page,pages-1));
        Area(rows,0,y,245,31,Base,g=>Txt(g,"共 "+total+" 项    ·    第 "+(page+1)+" / "+pages+" 页",1,0,243,31,Dim,13));
        Btn(rows,"",599+Wide,y,34,31,()=>{page--;refresh();},"normal",Skin.Left,"上一页").Enabled=page>0;
        Btn(rows,"",641+Wide,y,34,31,()=>{page++;refresh();},"normal",Skin.Right,"下一页").Enabled=page+1<pages;
    }
    void Nodes(){
        body.Draw=g=>{
            Header(g,S.Nodes.Length+" 个节点   ·   "+S.Chains.Count+" 条代理链   ·   默认代理为「"+DefaultText+"」。");
            Ico(g,Search,12,111,Sub,16);Txt(g,"搜索",26,94,51,34,Sub,14);
            Txt(g,S.Kind==""?"本地节点":S.Kind+"   "+S.Stamp,337+Mid,94,337+RightExtra,34,Dim,12,false,2);
        };
        Btn(body,"新建代理链",170+Wide,18,126,36,()=>EditChain(),"tint",ChainIcon,"选择入口、中转及出口节点");
        Btn(body,"策略组",304+Wide,18,102,36,Groups,"normal",FlowIcon).Enabled=S.Groups.Length>0;
        Tile imp=null;imp=Btn(body,"导入与订阅",416+Wide,18,130,36,()=>ImportMenu(imp),"normal",DownloadIcon);
        Btn(body,"添加节点",556+Wide,18,120,36,()=>EditNode(null),"primary",Add);
        SearchBox(71,94,253+Mid,NodeRows);rows=Area(body,0,146,W,438+Tall,Base);
        NodeRows();RefreshButton();
    }
    void NodeRows(){
        ResetPanel(rows);
        if(!RowsReady())return;
        var maps=profile.Proxies.ToDictionary(x=>Field(x,"name"));
        var all=S.Chains.Where(c=>(c.Name+" "+c.PathText()+" 代理链").IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0).Select(c=>c.Name).Concat(
            S.Nodes.Where(x=>(x+" "+(maps.ContainsKey(x)?Field(maps[x],"server")+" "+Field(maps[x],"type"):"")).IndexOf(query.Trim(),StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
        int size=6+Tall/65;Pager(all.Length,size,400+Tall,NodeRows);
        if(all.Length==0){
            rows.Draw=g=>{
                Rect(g,Box,0,0,W,381,14,Line);Dot(g,JadeSoft,W/2,99,29);Ico(g,Server,W/2,99,Jade,26);
                Txt(g,query==""?"添加第一个节点":"没有匹配的节点",0,145,W,32,Ink,18,true,1);
                Txt(g,"手动填写连接信息，也可以导入分享链接、订阅或配置文件。",0,183,W,29,Sub,14,false,1);
            };
            Btn(rows,"手动添加",195+Mid,238,134,40,()=>EditNode(null),"primary",Add,"",Box);
            Tile b=null;b=Btn(rows,"导入与订阅",342+Mid,238,142,40,()=>ImportMenu(b),"normal",DownloadIcon,"",Box);
        }else{
            rows.Draw=g=>{};
            int k=0;
            foreach(string name in all.Skip(page*size).Take(size)){
                bool local=profile.Local.Contains(name),primary=S.Selected==name;
                maps.TryGetValue(name,out var m);
                var chain=Chain(S,name);
                bool edit=chain!=null||NodeForm.Supports(m);

                string proto=m==null?"分享链接":NodeForm.TitleOf(Field(m,"type"));
                string note=(local?"手动添加":"来源导入")+"  ·  "+proto+(m==null?"":"  ·  "+Field(m,"server")+":"+Field(m,"port"));
                if(chain!=null)note=chain.Hops.Length+" 跳代理链    ·    "+chain.PathText();
                Action open=()=>{if(chain!=null)EditChain(chain);else if(edit)EditNode(name);else NodeDetails(name,proto);};
                int refs=S.Routes.Values.Count(x=>x=="node:"+name);
                var line=Area(rows,0,k++*65,W,60,Base,g=>Rect(g,Box,0,0,W,60,10,primary?Jade:Line));
                int avail=W-(refs>0?343:270);
                var item=PaintButton(line,name,10,5,avail,50,open,(g,b)=>{
                    Rect(g,primary?JadeSoft:Well,4,7,36,36,9);Ico(g,chain==null?Server:ChainIcon,22,25,primary?Jade:chain==null?Blue:Purple);
                    Txt(g,name,51,1,avail-55,25,b.Hot?Jade:Ink,14,true);Txt(g,note,51,24,avail-55,24,Sub,12);
                },Box);tip.SetToolTip(item,name+"\n"+note);
                if(chain==null)Btn(line,"",W-266,13,36,34,()=>EditChain(null,name),"bare",ChainIcon,"以此节点为入口创建代理链",Box);
                if(refs>0)Btn(line,refs+" 条分流",W-341,13,74,34,()=>{current=1;page=0;query=name;RepaintAll();},"bare","","",Box);
                var d=Btn(line,primary?"默认":"设为默认",W-225,13,96,34,()=>{if(!primary)ctl.Change(s=>s.Selected=name);},primary?"tint":"normal",primary?Ok:"","",Box);
                if(primary)d.Cursor=Cursors.Default;
                if(chain==null)Btn(line,"",W-122,13,36,34,()=>Rename(name),"bare","\uE8AC","重命名节点",Box);
                Btn(line,"",W-84,13,36,34,open,"bare",edit?Skin.Edit:"\uE946",chain!=null?"编辑代理链":edit?"编辑节点":"查看详情",Box);
                Btn(line,"",W-46,13,36,34,()=>{if(chain!=null)RemoveChain(chain);else DeleteNode(name);},"danger",Trash,chain==null?"删除节点":"删除代理链",Box);
            }
        }
        rows.Invalidate();
    }
    void Flow(){
        body.Draw=g=>{
            Header(g,S.Mode!="rule"?"当前只走一条线路。添加规则组会恢复「"+S.Plan+"」并在其中编辑。":S.ForceProxy?"临时代理中。规则组来自「"+S.Plan+"」，修改条件会同步至该方案。":"点组名编辑条件，点出口选节点或新建代理链。点链名可调整每一跳。");
            if(S.Mode!="rule")return;
            Ico(g,Search,12,110,Sub,16);Txt(g,"筛选",26,93,49,34,Sub);
            Txt(g,"规则组",152,143,115,27,Dim,13);Txt(g,"整组出口",438+Mid,143,169,27,Dim,13);
        };
        Tile active=null;active=Btn(body,ActiveLabel(S),207+Mid,18,218+RightExtra,36,()=>PlanButton(active),"choice");
        Btn(body,"管理方案",433+Wide,18,110,36,()=>Page(3),"normal",Book);
        Btn(body,"添加规则组",551+Wide,18,125,36,()=>EditSet(),"primary",Add);
        if(S.Mode!="rule"){rows=Area(body,0,110,W,450,Base);FlowPreset();RefreshButton();return;}
        SearchBox(71,93,251+Mid,FlowRows);
        Tile sort=null;sort=Btn(body,S.ByGroup?"按组顺序  ▾":"精确优先  ▾",269+Mid,142,120,27,()=>Popup(sort,new[]{"精确优先 · 更具体的域名或网段优先","按组顺序 · 上面的组优先，组内精确优先"},i=>ctl.Change(s=>s.ByGroup=i==1),S.ByGroup?1:0),"bare","","调整匹配优先级。按组顺序时，可通过右侧菜单上移、下移。");
        Tile n=null;n=Btn(body,"默认代理  ·  "+DefaultText,340+Mid,93,289+RightExtra,35,()=>SelectDefault(n),"choice");
        Btn(body,"",636+Wide,93,40,35,()=>{var c=Chain(S,S.Selected);if(c!=null)EditChain(c);else Rename(S.Selected);},"normal",Skin.Edit,"编辑默认代理链或节点名称").Enabled=S.Nodes.Contains(S.Selected)||Chain(S,S.Selected)!=null;
        rows=Area(body,0,173,W,411+Tall,Base);FlowRows();RefreshButton();
    }
    void RouteExit(Control c,string value,Action<Settings,string> save){
        string[] values=Targets;
        var names=values.Select(x=>x=="proxy"?"默认代理 · "+DefaultText:x.StartsWith("node:")?Describe(S,Pretty(x)):Pretty(x)).ToList();
        string dest=value=="proxy"?S.Selected:value.StartsWith("node:")?value.Substring(5):"";
        var chain=Chain(S,dest);
        names.Insert(3,"＋ 新建代理链并使用…");
        if(chain!=null)names.Insert(4,"编辑「"+dest+"」…");
        else if(S.Nodes.Contains(dest))names.Add("重命名「"+dest+"」…");
        int extra=chain==null?1:2,index=Array.IndexOf(values,value);
        Popup(c,names,i=>{
            if(i==3){EditChain(null,null,save);return;}
            if(i==4&&chain!=null){EditChain(chain);return;}
            if(i>=3)i-=extra;
            if(i==values.Length)Rename(dest);else ctl.Change(s=>save(s,values[i]));
        },index<3?index:index+extra);
    }
    void FlowRows(){
        ResetPanel(rows);
        var all=S.Sets.Where(x=>{
            string d=SetTarget(S,x);string q=query.Trim();
            return (x.Name+" "+Pretty(d)+" "+(d=="proxy"?DefaultText:"")+" "+ForTarget(d)?.PathText()).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0||x.Keys.Any(k=>k.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        }).ToArray();
        int size=5+Tall/54;Pager(all.Length,size,375+Tall,FlowRows);
        var shown=all.Skip(page*size).Take(size).ToList();
        var list=shown.Select(x=>new KeyValuePair<string,string>(x.Name,SetTarget(S,x))).ToList();
        if(list.Count==0)list.Add(new KeyValuePair<string,string>("","new"));
        if(EffectivePreset(S)!="plain")list.Add(new KeyValuePair<string,string>("",EffectivePreset(S)));
        list.Add(new KeyValuePair<string,string>("",EffectiveFallback(S)));
        int count=list.Count,space=362+Tall,dy=Math.Min(85,space/count),offset=(space-(count-1)*dy)/2;
        int center=space/2;
        rows.Draw=g=>{
            for(int i=0;i<count;i++){
                int y=offset+dy*i;
                string v=list[i].Value;
                bool off=i<shown.Count&&!shown[i].Enabled;
                Color col=off||v=="new"?Dim:v=="china"?Jade:v=="source"?Amber:Hue(v);
                using(var pen=new Pen(Color.FromArgb(S.Mode=="rule"?165:70,col),1.5f)){
                    if(off||v=="new"||i==count-1)pen.DashStyle=DashStyle.Dash;
                    g.DrawBezier(pen,96,center,121,center,112,y,144,y);
                    g.DrawLine(pen,390+Mid,y,432+Mid,y);
                }
                Dot(g,col,145,y,3);Dot(g,col,391+Mid,y,3);Stroke(g,col,426+Mid,y-4,432+Mid,y,1.5f);Stroke(g,col,426+Mid,y+4,432+Mid,y,1.5f);
            }
            Rect(g,Box,0,center-43,97,86,12,Line);Ico(g,Globe,48,center-17,Jade,22);
            Txt(g,"请求入口",1,center+1,95,30,Ink,14,true,1);Dot(g,Jade,96,center,4);
        };
        for(int j=0;j<count;j++){
            string key=list[j].Key,v=list[j].Value;
            bool add=v=="new",last=j==count-1,builtin=v=="china"||v=="source";
            int y=offset+j*dy-22;
            if(j<shown.Count){GroupRow(shown[j],y-1,v);continue;}
            string label=last?"其余流量":add?(query==""?"添加第一个规则组":"没有匹配项"):v=="china"?"国内及局域网":v=="source"?"来源规则":key;
            Color col=add?Dim:builtin?(v=="china"?Jade:Amber):Hue(v);
            var left=PaintButton(rows,label,149,y,240+Mid,44,()=>{
                if(v=="china")EditSet(null,true);else if(last||builtin)Page(3);else EditSet();
            },(g,b)=>{
                Rect(g,b.Hot?Hover:Box,0,0,240+Mid,44,8,b.Hot?Jade:Line);
                Ico(g,last?Arrow:add?Add:builtin?Book:Weight(key)<100?DataIcon:Weight(key)<1000?Server:Globe,20,22,col,15);
                Txt(g,label,37,0,191+Mid,44,add?Sub:Ink,14,last);
            },Base);tip.SetToolTip(left,v=="china"?"查看全部内置条件，保存为可编辑组":last||builtin?"打开分流方案":"批量添加一组条件");
            var chain=ForTarget(v);
            if(last&&chain!=null){ChainOutput(chain,y-1,v,col,S.ForceProxy?null:(Action<Settings,string>)((s,val)=>s.Fallback=val));continue;}
            Tile right=null;string target=add?"选择出口":v=="china"?"直连":v=="source"?"查看各条出口":v=="proxy"?"默认 · "+DefaultText:Pretty(v);
            right=PaintButton(rows,target,437+Mid,y,200+RightExtra,44,()=>{
                if(add)EditSet();else if(v=="china")EditSet(null,true);else if(builtin)Page(3);else if(last&&S.ForceProxy)Popup(right,new[]{"恢复「"+S.Plan+"」的规则和出口","管理方案…","重命名默认节点…"},i=>{if(i==0)ctl.Change(ResumePlan);else if(i==2&&S.Nodes.Contains(S.Selected))Rename(S.Selected);else Page(3);});else RouteExit(right,v,(s,val)=>s.Fallback=val);
            },(g,b)=>{
                Rect(g,Color.FromArgb(b.Hot?44:22,col),0,0,200+RightExtra,44,8,Color.FromArgb(b.Hot?200:80,col));
                Dot(g,col,16,22,3.5f);Txt(g,target,28,0,144+RightExtra,44,col,14,true);Ico(g,builtin?Skin.Right:Skin.Down,182+RightExtra,22,col,12);
            },Base);tip.SetToolTip(right,last&&S.ForceProxy?"临时代理中。点击可恢复原方案或管理出口。":target);
            if(builtin)Btn(rows,"",642+Wide,y+5,33,34,()=>{if(Dialog.Ask("停用基础规则","当前方案将只使用自定义规则组和其余流量出口。"))ctl.Change(s=>s.Preset="plain");},"danger",Trash,"停用基础规则");
        }
        rows.Invalidate();
    }
    void SourceRows(){
        ResetPanel(rows);
        if(!RowsReady())return;
        var found=profile.Rules.Where(x=>x.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
        int size=4+Tall/48;Pager(found.Length,size,196+Tall,SourceRows);
        int j=0;
        if(found.Length==0){
            rows.Draw=g=>{Rect(g,Box,0,0,W,168,12,Line);Ico(g,Book,W/2,43,Dim,23);Txt(g,query!=""?"找不到匹配的规则":"需要更多分流规则？可在节点管理中导入带规则的来源。",10,64,W-20,34,Sub,14,false,1);};
            Btn(rows,"节点管理",W/2-62,110,124,35,()=>Page(2),"normal",Server,"",Box);
        }else rows.Draw=g=>{};
        foreach(string rule in found.Skip(page*size).Take(size)){
            bool terminal=Terminal(rule),has=S.SourceTargets.TryGetValue(rule,out string picked);
                string label=terminal?"其余流量":Readable(rule);
            string value=terminal?S.Fallback:has?picked:Outlet(rule);
            int y=j++*48;
            Area(rows,0,y,454+Wide,41,Base,g=>{
                Rect(g,Box,0,0,414+Wide,41,7,Line);Txt(g,label,10,0,394+Wide,41,Ink,13);Ico(g,Arrow,434+Wide,20,Sub,15);
            });
            Tile right=null;right=Btn(rows,Pretty(value),456+Wide,y,219,41,()=>{
                if(terminal){RouteExit(right,S.Fallback,(s,v)=>{ResumePlan(s);s.Fallback=v;});return;}
                string[] values=Targets;
                Popup(right,new[]{"来源设置 · "+Outlet(rule)}.Concat(values.Select(x=>x.StartsWith("node:")?Describe(S,Pretty(x)):Pretty(x))),idx=>ctl.Change(s=>{
                    if(idx==0)s.SourceTargets.Remove(rule);else s.SourceTargets[rule]=values[idx-1];
                    ResumePlan(s);s.Preset="source";
                }),has?Array.IndexOf(values,picked)+1:0);
            },"choice","","原始规则  "+rule);
        }
        rows.Invalidate();
    }
    static string Readable(string rule){
        var p=Condition(rule).Split(new[]{','},2);
        if(p.Length!=2)return p[0];
        string caption;
        switch(p[0].ToUpperInvariant()){
            case "DOMAIN-SUFFIX":caption="域名及子域";break;
            case "DOMAIN":caption="完整域名";break;
            case "DOMAIN-KEYWORD":caption="域名含有";break;
            case "IP-CIDR":case "IP-CIDR6":caption="IP 网段";break;
            case "GEOSITE":caption="网站分类";break;
            case "GEOIP":caption="IP 地区";break;
            case "RULE-SET":caption="规则集";break;
            case "PROCESS-NAME":caption="应用";break;
            default:caption=p[0];break;
        }
        return caption+"   ·   "+p[1];
    }
}
}
