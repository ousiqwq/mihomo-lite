// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Windows.Forms;
using System.Collections.Generic;
using static MihomoLite.Engine;
using static MihomoLite.Skin;

namespace MihomoLite {
class ChainEditor:Sheet {
    readonly List<string> hops;
    readonly TextBox name;
    readonly Canvas path,editor;
    readonly Tile plus;
    readonly Dictionary<string,string> types;
    int page;
    const int SizePerPage=4;
    public ChainEditor(Tray owner,ProxyChain item,string seed,Action<Settings,string> assign)
        :base(owner,item==null?"新建代理链":"编辑代理链",632,575,assign!=null?"保存并使用":"保存代理链"){
        hops=item==null?new List<string>{seed??"",""}:item.Hops.ToList();
        types=Data(snapshot).Proxies.ToDictionary(p=>Field(p,"name"),p=>NodeForm.TitleOf(Field(p,"type")));
        name=FieldBox("代理链名称",item?.Name??"",22,12,360);
        Btn(panel,"反转顺序",394,40,103,36,()=>{hops.Reverse();page=0;Render();},"normal","\uE8AB","交换入口和出口，并反转全部中转顺序");
        plus=Btn(panel,"加一跳",506,40,104,36,()=>{hops.Insert(hops.Count-1,"");page=(hops.Count-2)/SizePerPage;Render();},"tint",Add,"在出口前插入一跳");
        path=Area(panel,22,94,588,73,Base,g=>{
            Rect(g,Box,0,0,588,73,11,Line);
            Ico(g,"\uE71B",23,21,Jade,16);Txt(g,"连接顺序   /   "+hops.Count+" 跳",42,7,270,26,Ink,14,true);
            Txt(g,"目标网站看到最后一跳的出口",275,8,296,24,Sub,12,false,2);
            Txt(g,PreviewText(),16,34,555,30,Jade,14,true);
        });
        editor=Area(panel,22,178,588,280,Base);
        LabelAt("各方案共用代理链，编辑会同步到所有引用。请确认上游支持下一跳所需的 TCP 或 UDP。",22,461,589,38);
        Area(this,22,VH-51,348,35,Base,g=>Txt(g,assign!=null?"保存后立即用作所选出口":item==null?"保存后可在「线路图」选择此链":"原始节点仍可单独使用",0,0,345,35,Sub,13));
        BeforeSave=()=>{
            if(name.Text.Trim().Length==0){name.Focus();throw new Exception("请填写代理链名称。");}
            if(hops.Contains(""))throw new Exception("第 "+(hops.IndexOf("")+1)+" 跳还没有选择节点。");
            return true;
        };
        Save=s=>{SaveChain(s,item?.Name,name.Text,hops.ToArray());assign?.Invoke(s,"node:"+name.Text.Trim());};
        Render();
    }
    string PreviewText()=>"本机  →  "+String.Join("  →  ",hops.Select(n=>n==""?"待选择":n))+"  →  目标";
    void MoveHop(int index,int delta){
        int to=index+delta;
        string n=hops[index];hops[index]=hops[to];hops[to]=n;page=to/SizePerPage;Render();
    }
    void Render(){
        ResetPanel(editor);path.Invalidate();tip.SetToolTip(path,PreviewText());
        int last=(hops.Count-1)/SizePerPage;
        page=Math.Max(0,Math.Min(page,last));plus.Enabled=hops.Count<snapshot.Nodes.Length;
        int start=page*SizePerPage,count=Math.Min(SizePerPage,hops.Count-start);
        editor.Draw=g=>{
            if(count>1)Stroke(g,Line,20,30,20,(count-1)*60+30,2);
            for(int j=0;j<count;j++){
                int i=start+j,y=j*60;
                Color col=i==0?Jade:i==hops.Count-1?Purple:Blue;
                Rect(g,Box,5,y+15,30,30,15,col);Txt(g,(i+1).ToString(),5,y+15,30,30,col,13,true,1);
                Txt(g,i==0?"入口":i==hops.Count-1?"出口":"中转",46,y+1,65,57,col,14,true);
            }
            if(last>0)Txt(g,"第 "+(page+1)+" / "+(last+1)+" 页",0,246,255,30,Sub,13);
            else Txt(g,"按编号从上往下连接。用上下箭头调整顺序。",1,246,563,30,Sub,13);
        };
        for(int j=0;j<count;j++){
            int i=start+j,y=60*j+11;
            string n=hops[i];
            Tile choose=null;
            choose=Btn(editor,n==""?"选择节点":n+"   ·   "+(types.TryGetValue(n,out string type)?type:"分享链接"),96,y,356,38,()=>{
                var choices=snapshot.Nodes.Where(x=>x==n||!hops.Contains(x)).ToArray();
                Popup(choose,choices,k=>{hops[i]=choices[k];Render();},Array.IndexOf(choices,n));
            },"choice","",n==""?"请选择第 "+(i+1)+" 跳":n);
            Btn(editor,"",460,y,39,38,()=>MoveHop(i,-1),"normal","\uE70E","上移一跳").Enabled=i>0;
            Btn(editor,"",504,y,39,38,()=>MoveHop(i,1),"normal",Skin.Down,"下移一跳").Enabled=i<hops.Count-1;
            Btn(editor,"",548,y,39,38,()=>{hops.RemoveAt(i);Render();},"danger",Trash,"移除此跳，保留原节点").Enabled=hops.Count>2;
        }
        if(last>0){
            Btn(editor,"",502,245,37,33,()=>{page--;Render();},"normal",Skin.Left,"上一页").Enabled=page>0;
            Btn(editor,"",549,245,37,33,()=>{page++;Render();},"normal",Skin.Right,"下一页").Enabled=page<last;
        }
        editor.Invalidate();
    }
}
partial class MainWindow {
    const string ChainIcon="\uE71B";
    void EditChain(ProxyChain item=null,string first=null,Action<Settings,string> assign=null){
        if(S.Nodes.Length<2){
            if(Dialog.Ask("需要两个独立节点","代理链至少需要一个入口和一个出口。当前有 "+S.Nodes.Length+" 个节点，现在添加节点并继续吗？")){
                string seed=first??S.Nodes.FirstOrDefault();
                EditNode(null,()=>EditChain(null,seed??S.Nodes.FirstOrDefault(),assign));
            }
            return;
        }
        Edit(new ChainEditor(ctl,item,first,assign),()=>{if(current==2){page=0;query="";RepaintAll();}});
    }
    void RemoveChain(ProxyChain c){
        string[] refs=References(S,c.Name);
        var form=new Sheet(ctl,"删除代理链",510,288,"删除代理链");
        form.LabelAt("删除「"+c.Name+"」？",22,15,466,34,true);
        form.LabelAt("链上的各个原始节点都会保留。",22,52,466,30);
        string target=null;
        if(refs.Length>0){
            var choices=Outbounds(S).Where(n=>n!=c.Name).ToArray();
            form.Select("替代出口（同步到所有方案）",22,94,464,choices.Select(n=>Describe(S,n)).ToArray(),-1,i=>target=choices[i]);
            form.LabelAt("用于 "+String.Join("、",refs),22,167,466,30);
        }else form.LabelAt("各方案都没有引用此链。",22,103,466,34);
        form.Save=s=>DeleteChain(s,c.Name,target);
        Edit(form);
    }
    ProxyChain ForTarget(string value)=>Chain(S,value=="proxy"?S.Selected:value.StartsWith("node:")?value.Substring(5):"");
    void ChainOutput(ProxyChain c,int y,string value,Color col,Action<Settings,string> save){
        string title=(value=="proxy"?"默认 · ":"")+c.Name;
        string hint=title+"  /  "+c.Hops.Length+" 跳\n本机 → "+c.PathText()+" → 目标";
        var view=PaintButton(rows,title,437+Mid,y,165+RightExtra,46,()=>EditChain(c),(g,b)=>{
            Rect(g,Color.FromArgb(b.Hot?44:20,col),0,0,165+RightExtra,46,8,Color.FromArgb(b.Hot?200:85,col));
            Ico(g,ChainIcon,15,14,col,14);Txt(g,title,28,2,131+RightExtra,23,col,13,true);
            Txt(g,c.PathText(),9,23,150+RightExtra,20,Sub,11);
        },Base);
        tip.SetToolTip(view,hint+"\n点击编辑代理链，右侧箭头切换出口");
        Tile choose=null;choose=Btn(rows,"",605+Wide,y,32,46,()=>{
            if(save==null)SelectDefault(choose);else RouteExit(choose,value,save);
        },"normal",Skin.Down,"切换出口");
    }
}
}
