// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using static MihomoLite.Skin;
using static MihomoLite.Engine;
namespace MihomoLite {
partial class MainWindow {
    static readonly string[] stacks={"mixed","system","gvisor","mips"};
    static readonly string[] help={
        "mixed · 混合栈\r\nTCP 使用 Windows 协议栈，UDP 交给 gVisor。\r\n适合希望兼顾 TCP 兼容性和 UDP 处理的场景。",
        "system · 系统栈\r\n使用 Windows 协议栈，通常占用较低。\r\n若连接异常，检查防火墙是否允许内核通信。",
        "gvisor · 用户态协议栈\r\nTCP 和 UDP 都在独立的用户态协议栈中处理。\r\n系统栈遇到兼容问题时可试，资源开销可能更高。",
        "mips · mihomo 自研 IP 栈\r\n当前版本内核的默认推荐选项。\r\n与处理器架构无关，不确定选哪个时可先试它。"
    };
    bool Quick=>S.ForceProxy||S.Mode!="rule";
    string[] SavedNames=>PlanNames(S);
    void StackMenu(Canvas parent,int width){
        int index=Array.IndexOf(stacks,ctl.Next.Stack);
        Tile b=null;
        b=Btn(parent,ctl.Next.Stack,width-145,105,127,36,()=>Popup(b,stacks,i=>{
            if(stacks[i]!=ctl.Next.Stack)ctl.Stage("stack",stacks[i]);
        },index,help),"choice","",help[Math.Max(index,0)],Box);
        b.AccessibleName="TUN 协议栈";tip.AutoPopDelay=11000;
        var details=PaintButton(parent,"比较四种协议栈",13,103,width-165,39,()=>{
            using(var d=new Reader("TUN 协议栈",String.Join("\r\n\r\n",help)))d.ShowDialog(this);
        },(g,c)=>{Ico(g,"\uE946",14,19,c.Hot?Jade:Sub,15);Txt(g,ctl.Tun.Active?"当前 "+ctl.Tun.Stack:"协议栈",29,0,c.W-29,39,c.Hot?Jade:Sub,13);},Box);
        tip.SetToolTip(details,"点击比较四种协议栈。悬停在选项上可查看各自的用途。");
    }
    void PlanButton(Control owner,bool customOnly=false){
        string[] list=SavedNames.Where(x=>!customOnly||x!=DefaultPlan).ToArray();
        Popup(owner,list.Concat(new[]{"＋ 新建空白方案","另存当前方案…","管理方案…"}),i=>{
            if(i<list.Length){ctl.Change(s=>UsePlan(s,list[i]));return;}
            if(i==list.Length)PlanNameDialog("new");
            else if(i==list.Length+1)PlanNameDialog("save");
            else Page(3);
        },Quick?-1:Array.IndexOf(list,S.Plan));
    }
    void PlanNameDialog(string action){
        bool rename=action=="rename",copy=action=="save";
        string from=S.Plan;
        var f=new Sheet(ctl,rename?"重命名方案":copy?"另存当前方案":"新建空白方案",478,234,rename?"重命名":"保存并使用");
        var name=f.FieldBox("方案名称",rename?from:"",22,16,434);
        f.LabelAt(rename?"改名会保留全部规则和当前出口。":copy?"独立复制「"+from+"」的分流、默认节点和基础规则。":"新方案沿用默认节点。初始没有分流，其余流量直连。",22,99,434,47);
        f.Save=s=>{if(rename)RenamePlan(s,from,name.Text);else CreatePlan(s,name.Text,copy);};
        Edit(f,()=>{query="";page=0;RepaintAll();});
    }
    void RemovePlan(){
        string name=S.Plan;
        if(Dialog.Ask("删除方案","确认删除「"+name+"」及其中的 "+S.Routes.Count+" 条自定义规则？将切回「规则分流」，节点和其他方案都会保留。"))
            ctl.Change(s=>DeletePlan(s,name));
    }
    void Rename(string old){
        var f=new Sheet(ctl,"重命名节点",488,236,"保存名称");
        var input=f.FieldBox("节点名称",old,22,16,444);
        f.LabelAt("所有方案中的默认节点、分流、策略组和代理链引用都会同步更名。",22,98,444,42);
        f.Save=s=>RenameNode(s,old,input.Text);
        Edit(f,()=>{if(query==old)query=input.Text.Trim();RepaintAll();});
    }
    void Library(){
        int index=Array.IndexOf(new[]{"plain","china","source"},S.Preset);
        body.Draw=g=>{
            Header(g,Quick?"正在预览「"+S.Plan+"」。修改基础规则或出口会启用这个方案。":"分流和出口自动保存到当前方案。切换方案不会覆盖其他方案。");
            Rect(g,Box,0,86,W,180,12,Line);
            Txt(g,"我的方案",16,99,90,35,Ink,14,true);
            Stroke(g,Line,15,147,W-15,147);
            Txt(g,"基础规则",16,159,90,35,Ink,14,true);
            Txt(g,"其余流量",16,213,90,35,Ink,14,true);
            Txt(g,"来源规则",0,278,142,36,Ink,16,true);
            Txt(g,S.Rules==0?"当前来源未附带规则。仍可在「线路图」添加自己的分流。":S.Preset=="source"?"点右侧出口即可更改。自定义分流会优先匹配。":"选择「使用来源规则」后，下方的来源规则才生效。",1,314,W-5,25,Sub,13);
        };
        Btn(body,"线路图",313+Wide,18,95,36,()=>Page(1),"normal",FlowIcon);
        Btn(body,"规则预览",418+Wide,18,119,36,()=>RuleText(false),"normal",Book);
        Btn(body,"实时命中",547+Wide,18,129,36,()=>RuleText(true),"normal",DataIcon).Enabled=ctl.Running;
        Tile choice=null;choice=Btn(body,S.Plan,106,99,223+Wide,35,()=>PlanButton(choice),"choice","","选择或管理分流方案",Box);
        Btn(body,"新建",337+Wide,99,75,35,()=>PlanNameDialog("new"),"tint",Add,"创建空白方案",Box);
        Btn(body,"另存为",420+Wide,99,83,35,()=>PlanNameDialog("save"),"normal","","复制当前规则方案，独立编辑",Box);
        Btn(body,"改名",511+Wide,99,71,35,()=>PlanNameDialog("rename"),"normal","","重命名自定义方案",Box).Enabled=S.Plan!=DefaultPlan;
        Btn(body,"删除",590+Wide,99,69,35,RemovePlan,"danger","","删除当前自定义方案",Box).Enabled=S.Plan!=DefaultPlan;
        for(int j=0;j<3;j++){int i=j;
            var b=Btn(body,presets[i],106+i*(186+Wide/3),159,179+Wide/3,35,()=>ctl.Change(s=>{s.Preset=new[]{"plain","china","source"}[i];ResumePlan(s);}),"normal","","",Box);
            b.Selected=index==j;if(i==2&&S.Rules==0)b.Enabled=false;
        }
        Tile pick=null;pick=Btn(body,S.Fallback=="proxy"?"默认 · "+DefaultText:Pretty(S.Fallback),106,213,286+Wide,35,()=>RouteExit(pick,S.Fallback,(s,t)=>{ResumePlan(s);s.Fallback=t;}),"choice","","",Box);
        Btn(body,"国内直连，其余走代理",405+Wide,213,254,35,()=>ctl.Change(s=>{ResumePlan(s);s.Preset="china";s.Fallback="proxy";}),"tint",FlowIcon,"",Box);
        if(S.Rules>0)SearchBox(385+Mid,275,288+RightExtra,SourceRows);
        rows=Area(body,0,353,W,228+Tall,Base);SourceRows();RefreshButton();
    }
    void FlowPreset(){
        bool global=S.Mode=="global";
        rows.Draw=g=>{
            Rect(g,Box,0,77,W,186,15,Line);
            Txt(g,global?"全局代理":"全部直连",21,91,236,32,Ink,16,true);
            Txt(g,"已保留「"+S.Plan+"」中的 "+S.Routes.Count+" 条自定义分流。",20,207,W-40,35,Sub,14);
            Stroke(g,Jade,166,165,239+Mid,165,1.7f);Ico(g,Arrow,239+Mid,165,Jade);
            Stroke(g,Jade,381+Mid,165,453+Wide,165,1.7f);Ico(g,Arrow,453+Wide,165,Jade);
            Txt(g,"全部请求",30,144,130,42,Ink,15,true,1);
            Txt(g,"跳过分流",243+Mid,144,133,42,Sub,14,false,1);
            var chain=Chain(S,S.Selected);
            if(global&&chain!=null)Txt(g,"本机 → "+chain.PathText()+" → 目标",258,91,394+Wide,32,Purple,13,true,2);
        };
        Tile target=null;target=Btn(rows,global?DefaultText:"直接连接",470+Wide,144,181,42,()=>{
            if(global)SelectDefault(target);else ctl.Change(ResumePlan);
        },global?"choice":"tint","",global?"选择默认节点":"恢复原方案",Box);
        Btn(rows,"恢复「"+S.Plan+"」",167+Mid,302,337,41,()=>ctl.Change(ResumePlan),"primary");
    }
}
}
