// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using static MihomoLite.Skin;
using static MihomoLite.Engine;
namespace MihomoLite {
class SetEditor:Sheet {
    static readonly string[] Symbols={Globe,"\uE821",HomeIcon,Server,"\uE7FC","\uE714","\uE8D6","\uE943","\uE753",Book,"\uE8BD",Mail,"\uE7BF",Lock,"\uE735","\uE711"};
    static readonly string[] Captions={"网站","办公","家庭","服务器","游戏","视频","音乐","开发","云服务","学习","聊天","邮件","购物","隐私","收藏","拦截"};
    public static string Symbol(string id)=>Symbols[Math.Max(0,Array.IndexOf(Engine.Icons,id))];
    readonly TextBox name,content,search;
    readonly string from;
    readonly bool china;
    bool on;int icon;string destination;
    string[] checkedKeys;
    Tile[] choices=new Tile[16];
    Canvas meter,legend;
    string note="";bool bad;
    static string Label(string value,string selected){
        if(value=="proxy")return "默认代理 · "+(selected==""?"未选择":selected);
        if(value=="direct")return "直连";
        if(value=="reject")return "拒绝";
        return "指定 · "+value.Substring(5);
    }
    public SetEditor(Tray owner,RuleSet item,bool preset=false):base(owner,preset?"编辑国内及局域网规则":item==null?"添加规则组":"编辑规则组",672,628,item==null?"添加规则组":"保存整组"){
        china=preset;from=item?.Name;
        icon=Math.Max(0,Array.IndexOf(Engine.Icons,preset?"home":item?.Icon??"globe"));on=item?.Enabled??true;
        destination=item==null?"direct":SetTarget(snapshot,item);
        name=FieldBox("组名",preset?"国内及局域网":from??"",22,12,289);
        var exits=new[]{"direct","proxy","reject"}.Concat(Outbounds(snapshot).Select(n=>"node:"+n)).ToArray();
        Select("整组出口",324,12,326,exits.Select(x=>x.StartsWith("node:")?Describe(snapshot,x.Substring(5)):Label(x,snapshot.Selected)).ToArray(),Array.IndexOf(exits,destination),i=>destination=exits[i]);
        legend=Area(panel,22,85,628,27,Base,g=>Txt(g,"图标   /   "+Captions[icon],0,0,620,27,Sub,13));
        for(int j=0;j<16;j++){
            int i=j;
            choices[i]=PaintButton(panel,Captions[i],22+i*39,116,35,35,()=>{icon=i;legend.Invalidate();foreach(var t in choices)t.Invalidate();},(g,b)=>{
                Rect(g,i==icon?JadeSoft:b.Hot?Hover:Box,0,0,35,35,8,i==icon?Jade:Line);
                Ico(g,Symbols[i],17.5f,17.5f,i==icon?Jade:Sub,17);
            },Base);
            tip.SetToolTip(choices[i],Captions[i]);
        }
        LabelAt("匹配条件",22,169,120,34,true);
        search=Input(panel,235,168,253,33,"",false,false,"查找组内条件");
        LabelAt("查找",186,168,47,33);
        Btn(panel,"",496,168,36,33,()=>FindLine(false),"normal","\uE70E","上一个");
        Btn(panel,"",539,168,36,33,()=>FindLine(true),"normal",Skin.Down,"下一个");
        Btn(panel,"全部",582,168,68,33,()=>{search.Clear();content.Focus();content.SelectAll();},"normal","","选中全部条件");
        string raw=String.Join(Environment.NewLine,preset?(IEnumerable<string>)ChinaKeys:item?.Keys??new List<string>());
        content=Input(panel,22,214,628,202,raw,true,false,"批量编辑分流条件");
        content.WordWrap=false;content.ScrollBars=ScrollBars.Vertical;content.HideSelection=false;
        search.TextChanged+=(o,e)=>{if(search.Text!="")FindLine(true,true);else{content.Select(0,0);Report();}};
        search.KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;FindLine(!e.Shift);}};
        KeyPreview=true;KeyDown+=(o,e)=>{if(e.Control&&e.KeyCode==Keys.F){search.Focus();search.SelectAll();e.SuppressKeyPress=true;}};
        meter=Area(panel,22,425,300,35,Base,g=>Txt(g,note,0,0,297,35,bad?Red:Jade,13));
        content.TextChanged+=(o,e)=>Report();
        Btn(panel,"删除选中行",322,425,115,35,DeleteLines,"danger",Trash);
        Btn(panel,"整理去重",444,425,102,35,NormalizeAll);
        Btn(panel,"复制全部",553,425,97,35,()=>{if(content.Text.Length>0){Clipboard.SetText(content.Text);Message("已复制整组条件");}});
        LabelAt("每行一项。example.com 包含子域，=example.com 仅匹配本身。",22,469,628,26);
        LabelAt(preset?"保存将把内置清单转换为本方案的可编辑组，其他方案保持不变。":"可混填域名、IP、网段和分类，如 192.168.0.0/16、geosite:cn、geoip:cn。",22,497,628,27);
        Check("启用此组",22,526,on,v=>on=v,178);
        Area(this,22,VH-50,389,35,Base,g=>Txt(g,"保存到「"+snapshot.Plan+"」",0,0,389,35,Sub,13));
        Report();BeforeSave=ValidateInput;
        Save=s=>{
            if(china){ResumePlan(s);s.Preset="plain";}
            if(s.Mode!="rule")ResumePlan(s);
            PutSet(s,from,name.Text,Engine.Icons[icon],destination,checkedKeys,on,true);
        };
    }
    void Message(string msg,bool error=false){note=msg;bad=error;meter.Invalidate();}
    void Report(){
        int n=content.Lines.Count(x=>x.Trim().Length>0);Message(n==0?"粘贴或输入一组地址":n+" 行非空条件");
    }
    void FindLine(bool down,bool first=false){
        string q=search.Text.Trim();if(q==""){search.Focus();return;}
        string all=content.Text;
        int start=first?0:down?content.SelectionStart+content.SelectionLength:content.SelectionStart-1;
        int pos=down?all.IndexOf(q,Math.Min(start,all.Length),StringComparison.OrdinalIgnoreCase):start>=0&&all.Length>0?all.LastIndexOf(q,Math.Min(start,all.Length-1),StringComparison.OrdinalIgnoreCase):-1;
        if(pos<0)pos=down?all.IndexOf(q,StringComparison.OrdinalIgnoreCase):all.LastIndexOf(q,StringComparison.OrdinalIgnoreCase);
        if(pos<0){Message("没有匹配的条件",true);return;}
        content.Select(pos,q.Length);content.ScrollToCaret();
        Message("第 "+(content.GetLineFromCharIndex(pos)+1)+" 行  ·  共 "+content.Lines.Count(x=>x.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)+" 行匹配");
    }
    void DeleteLines(){
        if(content.Text=="")return;
        int first=content.GetLineFromCharIndex(content.SelectionStart),last=content.GetLineFromCharIndex(content.SelectionStart+Math.Max(0,content.SelectionLength-1));
        int p=content.GetFirstCharIndexFromLine(first),q=content.GetFirstCharIndexFromLine(last+1);
        if(p<0)return;if(q<0)q=content.TextLength;
        content.Focus();content.Select(p,q-p);content.SelectedText="";
    }
    string[] Parse(){
        var lines=content.Lines;var all=new List<string>();
        for(int i=0;i<lines.Length;i++){
            try{all.AddRange(Entries(lines[i]));}
            catch(Exception ex){
                content.Focus();content.Select(content.GetFirstCharIndexFromLine(i),lines[i].Length);content.ScrollToCaret();
                Message("请检查第 "+(i+1)+" 行",true);throw new Exception("第 "+(i+1)+" 行无法识别。\n"+ex.Message);
            }
        }
        if(all.Count==0)throw new Exception("请填写至少一条匹配条件。");
        return all.Distinct().ToArray();
    }
    void NormalizeAll(){
        try{var keys=Parse();content.Text=string.Join(Environment.NewLine,keys);Message("已整理为 "+keys.Length+" 条独立条件");}
        catch(Exception e){Dialog.Alert("整理条件",e.Message);}
    }
    bool ValidateInput(){
        if(name.Text.Trim()==""){name.Focus();throw new Exception("请先给规则组起一个名字。");}
        checkedKeys=Parse();
        if(destination=="proxy"&&snapshot.Selected=="")throw new Exception("请先在「节点管理」添加默认代理节点。");
        var keys=new HashSet<string>(checkedKeys);
        var conflicts=snapshot.Sets.Where(x=>x.Name!=from&&x.Keys.Any(k=>keys.Contains(k))).ToArray();
        if(conflicts.Length==0)return true;
        int n=conflicts.Sum(x=>x.Keys.Count(k=>keys.Contains(k)));
        return Dialog.Ask("移入重复条件",n+" 个条件已在「"+string.Join("」「",conflicts.Select(x=>x.Name).Take(3))+"」等组中。要将这些条件移到本组吗？原组若变空会一并移除。");
    }
}
partial class MainWindow{
    void EditSet(RuleSet set=null,bool china=false){
        using(var editor=new SetEditor(ctl,set,china)){
            if(editor.ShowDialog(this)!=DialogResult.OK)return;
            query="";page=0;ctl.Update(true);feedback="已保存规则组";body.Invalidate();
        }
    }
    void SetMenu(Tile button,RuleSet set){
        int index=S.Sets.IndexOf(set);
        var choices=new List<string>{"查看与编辑…",set.Enabled?"停用此组":"启用此组","复制所有条件"};
        if(index>0)choices.Add("向上移动");
        if(index<S.Sets.Count-1)choices.Add("向下移动");
        choices.Add("删除整组…");
        Popup(button,choices,i=>{
            string label=choices[i];
            if(i==0){EditSet(set);return;}
            if(i==2){Clipboard.SetText(String.Join(Environment.NewLine,set.Keys));feedback="已复制 "+set.Keys.Count+" 条条件";body.Invalidate();return;}
            if(label=="删除整组…"&&!Dialog.Ask("删除规则组","确认删除「"+set.Name+"」及其 "+set.Keys.Count+" 条条件？其他组和方案保持不变。"))return;
            ctl.Change(s=>{
                var found=FindSet(s,set.Name);
                if(i==1)found.Enabled=!found.Enabled;
                else if(label=="删除整组…")DropSet(s,found);
                else MoveSet(s,found,index+(label=="向上移动"?-1:1));
            });
        });
    }
    void GroupRow(RuleSet set,int y,string value){
        bool enabled=set.Enabled;
        Color col=enabled?Hue(value):Dim;
        string prefix=!enabled?"已停用 · ":"";
        string sample=prefix+set.Keys.Count+" 项   "+(query!=""?set.Keys.FirstOrDefault(x=>x.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)??set.Keys[0]:set.Keys[0]);
        var left=PaintButton(rows,set.Name,149,y,240+Mid,46,()=>EditSet(set),(g,b)=>{
            Rect(g,b.Hot?Hover:Box,0,0,240+Mid,46,8,b.Hot?Jade:Line);
            Rect(g,Color.FromArgb(29,col),8,7,32,32,8);
            Ico(g,SetEditor.Symbol(set.Icon),24,23,col,16);
            Txt(g,set.Name,47,2,168+Mid,23,enabled?Ink:Sub,14,true);
            Txt(g,sample,47,23,179+Mid,20,Dim,12);
            Ico(g,Skin.Edit,223+Mid,15,b.Hot?Jade:Dim,12);
        },Base);
        tip.SetToolTip(left,set.Name+" · "+set.Keys.Count+" 项\n"+String.Join("\n",set.Keys.Take(6))+(set.Keys.Count>6?"\n…":"")+"\n点击查看或批量编辑");
        string text=value=="proxy"?"默认 · "+DefaultText:Pretty(value);
        Tile right=null;
        var chain=ForTarget(value);
        if(chain!=null)ChainOutput(chain,y,value,col,(s,v)=>SetOutlet(s,FindSet(s,set.Name),v));
        else{
        right=PaintButton(rows,text,437+Mid,y,200+RightExtra,46,()=>RouteExit(right,value,(s,v)=>SetOutlet(s,FindSet(s,set.Name),v)),(g,b)=>{
            Rect(g,Color.FromArgb(b.Hot?44:22,col),0,0,200+RightExtra,46,8,Color.FromArgb(b.Hot?200:80,col));
            Dot(g,col,16,23,3.5f);Txt(g,text,28,0,144+RightExtra,46,col,14,true);Ico(g,Skin.Down,182+RightExtra,23,col,12);
        },Base);tip.SetToolTip(right,"修改整组出口 · "+text);
        }
        Tile more=null;more=Btn(rows,"",642+Wide,y+6,33,34,()=>SetMenu(more,set),"bare","\uE712","查看、启停、排序、删除");
    }
}
}
