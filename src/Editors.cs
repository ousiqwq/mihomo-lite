// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows.Forms;
using System.Drawing;
using System.Threading.Tasks;
using static MihomoLite.Engine;
using static MihomoLite.Skin;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace MihomoLite {
class Sheet:View {
    protected readonly Tray ctl;
    protected readonly Canvas panel;
    protected readonly Settings snapshot;
    protected bool saving;
    protected Tile submit;
    public Action<Settings> Save;
    public Func<bool> BeforeSave;
    public Func<Action<Settings>> AsyncSave;
    public TextBox SecretAddress()=>Input(panel,22,50,VW-44,36,"",false,true,"订阅地址");
    public Tile MemberMenu(string[] options,string choice,Action<int> update){
        var b=Choice(panel,22,129,436,"组内节点",options,Array.IndexOf(options,choice),update);
        if(options.Length==0){b.Text="内核自动管理";b.Enabled=false;}submit.Enabled=options.Length>0;return b;
    }
    public Sheet(Tray owner,string title,int w,int h,string button="保存"):base(w,h,title){
        ctl=owner;snapshot=owner.State;
        panel=Area(this,0,0,w,h-68,Base);
        Area(this,0,h-68,w,1,Line);
        CancelButton=Btn(this,"取消",w-233,h-52,92,36,Close);
        submit=Btn(this,button,w-130,h-52,107,36,Run,"primary");
        AcceptButton=submit;FormClosing+=(o,e)=>{if(saving)e.Cancel=true;};
    }
    async void Run(){
        if(saving)return;
        try{if(BeforeSave!=null&&!BeforeSave())return;}catch(Exception e){Dialog.Alert("请检查输入",e.Message);return;}
        int revision=snapshot.Revision;
        saving=true;ctl.Busy=true;submit.Text="处理中…";Enabled=false;UseWaitCursor=true;
        try{
            var save=Save;var state=Codec().Deserialize<Settings>(Json(snapshot));
            var work=AsyncSave?.Invoke();if(save!=null)save(state);
            await Task.Run(()=>Locked(()=>{if(Engine.Load().Revision!=revision)throw new Exception("设置已在其他位置修改。请重新打开编辑窗口。");work?.Invoke(state);return Commit(state);}));
            saving=false;ctl.Busy=false;ctl.Saved(state);DialogResult=DialogResult.OK;
        }catch(Exception e){saving=false;ctl.Busy=false;Enabled=true;UseWaitCursor=false;submit.Text="重试";Dialog.Alert("暂未保存",e.Message);}
    }
    public void LabelAt(string text,int x,int y,int w=215,int h=24,bool title=false){
        Area(panel,x,y,w,h,Base,g=>Txt(g,text,0,0,w,h,title?Ink:Sub,title?16:13,title));
    }
    public TextBox FieldBox(string name,string val,int x,int y,int w,bool secret=false){
        LabelAt(name,x,y,w);return Input(panel,x,y+28,w,36,val,false,secret,name);
    }
    public Tile Select(string label,int x,int y,int w,string[] labels,int index,Action<int> set){
        LabelAt(label,x,y,w);return Choice(panel,x,y+28,w,label,labels,index,set);
    }
    public TextBox Big(int y,int height,string text)=>Input(panel,22,y,VW-44,height,text,true,false,"内容");
    public Tile Check(string label,int x,int y,bool value,Action<bool> set,int width=148){
        Tile c=null;c=Toggle(panel,x,y,value,label,()=>{c.Selected=!c.Selected;set(c.Selected);c.Invalidate();},Base);
        var b=PaintButton(panel,label,x+48,y,width-48,28,()=>c.PerformClick(),(g,t)=>Txt(g,label,3,0,t.W,28,t.Hot?Jade:Ink,13),Base);return c;
    }
}
class Reader:View{
    public Reader(string title,string text,bool message=false):base(message?532:670,message?300:510,title){
        var t=Input(this,16,16,VW-32,VH-87,text,true);t.WordWrap=message;t.ScrollBars=message?ScrollBars.Vertical:ScrollBars.Both;t.ReadOnly=true;t.SelectionLength=0;
        if(message)Btn(this,"复制详情",16,VH-54,116,36,()=>Clipboard.SetText(text),"normal",Skin.Copy);
        CancelButton=Btn(this,"关闭",VW-122,VH-54,106,36,Close,"primary");
    }
}
partial class MainWindow{
    void Edit(Sheet sheet,Action after=null){
        using(sheet){
            if(sheet.ShowDialog(this)==DialogResult.OK){
                Sync(true);feedback="已保存";after?.Invoke();body.Invalidate();
            }
        }
    }
    void PortDialog(){
        var f=new Sheet(ctl,"混合端口",420,223);
        var t=f.FieldBox("HTTP / SOCKS5 端口",S.Port.ToString(),22,18,376);
        f.LabelAt("允许 1024 到 65535。修改前请关闭系统代理。",22,100,376);
        f.Save=s=>{if(!Int32.TryParse(t.Text.Trim(),out int v)||v<1024||v>65535)throw new Exception("端口范围为 1024 到 65535。");s.Port=v;};
        Edit(f);
    }
    void EditNode(string key,Action next=null){
        var m=key==null?null:profile.Proxies.FirstOrDefault(x=>Field(x,"name")==key);
        Edit(new NodeForm(ctl,m),()=>{if(current==2){page=0;query="";RepaintAll();}next?.Invoke();});
    }
    void NodeDetails(string name,string protocol){
        var refs=References(S,name);
        Dialog.Alert(name,protocol+" · 此节点由来源提供。要更改参数，可更新来源或先新建替代节点，再删除此项并转移引用。"+(refs.Length==0?"":"\n当前用于 "+String.Join("、",refs)));
    }
    void DeleteNode(string name){
        var used=S.Chains.Where(c=>c.Hops.Contains(name)).ToArray();
        string[] refs=References(S,name),rest=S.Nodes.Where(n=>n!=name&&!used.Any(c=>c.Hops.Contains(n))).ToArray();
        if(used.Length>0&&rest.Length==0){Dialog.Alert("节点正在使用","请先编辑或删除代理链「"+used[0].Name+"」，或添加一个未在链内的替代节点。");return;}
        string target=refs.Length==0?"DIRECT":rest.FirstOrDefault()??"DIRECT";
        var f=new Sheet(ctl,"删除节点",507,310,"确认删除");
        f.LabelAt("删除「"+name+"」？",22,17,465,35,true);
        f.LabelAt(refs.Length==0?"没有分流或策略组引用此节点。":"用于 "+String.Join("、",refs),22,59,465,29);
        if(refs.Length>0&&rest.Length>0){
            string[] dst=used.Length>0||Plans(S).Any(p=>p.Selected==name)?rest:rest.Concat(new[]{"DIRECT"}).ToArray();
            f.Select("同时将引用改到",22,101,463,dst.Select(n=>n=="DIRECT"?"直连":n).ToArray(),0,i=>target=dst[i]);
        }else f.LabelAt(refs.Length>0?"这是最后一个节点，相关出口将改为直连。":"原有分流和其他节点保持不变。",22,110,463,42);
        f.LabelAt(profile.Local.Contains(name)?"删除后无法恢复这份手动配置。":"只修改本地副本，下次重新导入或更新来源可能恢复此节点。",22,185,464,34);
        f.Save=s=>RemoveNode(s,name,target);
        Edit(f);
    }
    void Groups(){
        using(var f=new Sheet(ctl,"策略组",480,290)){
            string[] groupList=S.Groups;
            if(groupList.Length==0)return;
            string group=groupList[0],choice="";
            Action update=null;
            f.Select("组名",22,18,436,groupList,0,i=>{group=groupList[i];update();});
            Tile cell=null;
            update=()=>{
                cell?.Dispose();
                var names=Members(profile,group);
                choice=S.Selections.TryGetValue(group,out string v)&&names.Contains(v)?v:names.FirstOrDefault()??"";
                cell=f.MemberMenu(names,choice,i=>choice=names[i]);
            };
            f.LabelAt("组内节点",22,101,410);
            f.LabelAt("仅手动策略组可以切换成员。",22,174,436);
            update();f.Save=s=>Pick(s,group,choice);
            Edit(f);
        }
    }
    void ImportMenu(Control owner){
        string[] items={"粘贴分享链接或 YAML","导入本地文件","添加 HTTPS 订阅","更新订阅","校验当前配置"};
        Popup(owner,items,i=>{
            if(i==4){ctl.Work(s=>Commit(s,true),"配置校验通过");return;}
            if(i==3){
                ctl.Change(s=>{string url=Data(s).Source;if(url=="")throw new Exception("请先添加 HTTPS 订阅。");Import(s,Download(url),url);});return;
            }
            if(S.Kind!=""&&!Dialog.Ask("更换来源","将替换来源中的节点与规则。手动添加的节点和自定义分流会保留。是否继续？"))return;
            if(i==1){
                using(var file=new OpenFileDialog{Filter="节点与配置|*.yaml;*.yml;*.json;*.txt|所有文件|*.*"}){
                    if(file.ShowDialog(this)!=DialogResult.OK)return;
                    string path=file.FileName;ctl.Change(s=>Import(s,File.ReadAllText(path,Utf)));return;
                }
            }
            bool url=i==2;
            var f=new Sheet(ctl,items[i],544,url?220:402,"导入");
            f.LabelAt(url?"HTTPS 订阅地址":"每行一条分享链接，或粘贴完整的 YAML。",22,17,500);
            var input=url?f.SecretAddress():f.Big(51,219,"");
            f.LabelAt("请只导入可信来源。手动添加的节点会继续保留。",22,url?100:283,501);
            f.AsyncSave=()=>{string data=input.Text.Trim();return s=>{if(url)Import(s,Download(data),data);else Import(s,data);};};
            Edit(f);
        });
    }
    void RuleText(bool live){
        string text="";
        if(!live){
            if(S.Mode!="rule"){
                using(var f=new Reader("当前线路",S.Mode=="direct"?"全部请求 → 直连":"全部请求 → "+DefaultText))f.ShowDialog(this);
                return;
            }
            var list=(List<string>)Generate(S,new Runtime{Api=19090,Key=""},false)["rules"];
            using(var f=new Reader("当前规则 · 按执行顺序",String.Join("\r\n",list)))f.ShowDialog(this);return;
        }
        ctl.Work(s=>{
            var arr=((IEnumerable)LiveRules()).Cast<Map>();
            text=String.Join("\r\n",arr.Select(x=>((Map)x["extra"])["hitCount"]+" 次    "+x["type"]+"    "+x["payload"]+"    →    "+x["proxy"]));
        },"已读取规则命中次数",()=>{using(var f=new Reader("实时规则命中",text))f.ShowDialog(this);});
    }
}
}
