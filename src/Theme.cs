// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using static MihomoLite.Engine;
using static MihomoLite.Skin;
namespace MihomoLite {
static class Skin {
    public static readonly Icon AppIcon=Icon.ExtractAssociatedIcon(Gui);
    public static bool Dark; public static int Mode;
    public static string[] Modes={"跟随系统","浅色","深色"};
    public static Color C(int hex)=>Color.FromArgb(255,Color.FromArgb(hex));
    public static Color Palette(int dark,int light)=>C(Dark?dark:light);
    public static Color Base=>Palette(0x10151D,0xF4F7FA); public static Color Rail=>Palette(0x151C26,0xFFFFFF); public static Color Box=>Palette(0x1B2430,0xFFFFFF); public static Color Hover=>Palette(0x273649,0xECF2F7); public static Color Well=>Palette(0x121B25,0xF5F8FB); public static Color Line=>Palette(0x303D4D,0xDBE4ED); public static Color Ink=>Palette(0xEFF4FB,0x182536); public static Color Sub=>Palette(0xA1B2C5,0x536578); public static Color Dim=>Palette(0x8093AC,0x697C91); public static Color Jade=>Palette(0x52E4C3,0x007C6D); public static Color JadeSoft=>Palette(0x193B3A,0xDCF6EF); public static Color JadeText=>Palette(0x062C2B,0xFFFFFF); public static Color Blue=>Palette(0x88B8FF,0x245FC3); public static Color Red=>Palette(0xFF9298,0xBA3948); public static Color Purple=>Palette(0xBCA4FF,0x7244C4); public static Color Amber=>Palette(0xF5BE72,0x925416);
    public static readonly Font MainFont=new Font("Microsoft YaHei UI",10f);
    static Dictionary<int,Font> fonts=new Dictionary<int,Font>();
    public static Font FontPx(int sz,bool bold=false,bool glyph=false){
        int key=sz+(bold?100:0)+(glyph?200:0);
        if(!fonts.TryGetValue(key,out Font f))fonts[key]=f=new Font(glyph?"Segoe MDL2 Assets":"Microsoft YaHei UI",sz,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        return f;
    }
    public static void Init(){
        try{if(File.Exists(PathOf("appearance.txt")))Mode=Int32.Parse(File.ReadAllText(PathOf("appearance.txt")));}catch{Mode=0;}
        if(Mode<0||Mode>2)Mode=0;Follow();
    }
    public static bool SystemDark()=>Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;
    public static bool Follow(bool? systemDark=null){
        bool dark=Mode==2||Mode==0&&(systemDark??SystemDark());
        bool changed=Dark!=dark;Dark=dark;return changed;
    }
    public static void Change(int i){Write("appearance.txt",i.ToString());Mode=i;Follow();}
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int len);
    [DllImport("uxtheme.dll",CharSet=CharSet.Unicode)]public static extern int SetWindowTheme(IntPtr hwnd,string theme,string classes);
    public static void Frame(Form f){
        int d=Dark?1:0;
        DwmSetWindowAttribute(f.Handle,20,ref d,4);
        int color=ColorTranslator.ToWin32(Base);
        DwmSetWindowAttribute(f.Handle,35,ref color,4);
    }
    public static GraphicsPath Shape(float x,float y,float w,float h,float r){
        var p=new GraphicsPath();float d=r*2;
        if(r<=0){p.AddRectangle(new RectangleF(x,y,w,h));return p;}
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    public static void Rect(Graphics g,Color fill,float x,float y,float w,float h,float r=0,Color edge=default(Color)){
        using(var p=Shape(x+.5f,y+.5f,w-1,h-1,r)){
            using(var b=new SolidBrush(fill))g.FillPath(b,p);
            if(edge.A>0)using(var pen=new Pen(edge,1))g.DrawPath(pen,p);
        }
    }
    public static void Dot(Graphics g,Color c,float x,float y,float r){
        using(var b=new SolidBrush(c))g.FillEllipse(b,x-r,y-r,r*2,r*2);
    }
    public static void Stroke(Graphics g,Color color,float x,float y,float x2,float y2,float width=1){
        using(var p=new Pen(color,width){StartCap=LineCap.Round,EndCap=LineCap.Round})g.DrawLine(p,x,y,x2,y2);
    }
    public static void Txt(Graphics g,string text,float x,float y,float w,float h,Color color,int size=14,bool bold=false,int align=0,bool icon=false,bool wrap=false){
        if(string.IsNullOrEmpty(text)||w<=0)return;
        using(var b=new SolidBrush(color))using(var sf=new StringFormat()){
            sf.Alignment=(StringAlignment)align;sf.LineAlignment=StringAlignment.Center;
            sf.Trimming=StringTrimming.EllipsisCharacter;sf.FormatFlags=wrap?0:StringFormatFlags.NoWrap;
            g.DrawString(text,FontPx(size,bold,icon),b,new RectangleF(x,y,w,h),sf);
        }
    }
    public static void Ico(Graphics g,string symbol,float x,float cy,Color color,int size=17){
        Txt(g,symbol,x-size/2f-3,cy-size/2f-4,size+6,size+8,color,size,false,1,true);
    }
    public const string HomeIcon="\uE80F",FlowIcon="\uE8C4",Server="\uE968",Book="\uE8F1",Down="\uE70D",Right="\uE76C",Left="\uE76B",Add="\uE710",Trash="\uE74D",Edit="\uE70F",Ok="\uE73E",Search="\uE721",RefreshIcon="\uE72C",Arrow="\uE72A",Lock="\uE72E",Globe="\uE774",Shield="\uEA18",Copy="\uE8C8",DownloadIcon="\uE896",Gear="\uE713",DataIcon="\uE9D9",CloseIcon="\uE711",Mail="\uE715";
    public static void Prepare(Graphics g,float scale){
        g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
    }
    public static void Menu(ToolStrip menu){
        menu.ForeColor=Ink;menu.BackColor=Box;menu.Renderer=new MenuPaint();
        foreach(ToolStripItem el in menu.Items){
            el.ForeColor=el.Enabled?Ink:Dim;
            if(el is ToolStripMenuItem t&&t.HasDropDownItems)Menu(t.DropDown);
        }
    }
    class MenuPaint:ToolStripProfessionalRenderer {
        public MenuPaint(){RoundedEdges=false;}
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)=>e.Graphics.Clear(Box);
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){using(var p=new Pen(Line))e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);}
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e){}
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)=>Stroke(e.Graphics,Line,10,3,e.Item.Width-10,3);
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){if(e.Item.Selected&&e.Item.Enabled)Rect(e.Graphics,Hover,4,1,e.Item.Width-8,e.Item.Height-2,5);}
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){var r=e.ImageRectangle;Ico(e.Graphics,Ok,r.X+r.Width/2,r.Y+r.Height/2,Jade,Math.Max(14,r.Height-4));}
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){e.ArrowColor=Sub;base.OnRenderArrow(e);}
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){e.TextColor=e.Item.Enabled?Ink:Dim;base.OnRenderItemText(e);}
    }
}
class Tile:Button {
    public Action<Graphics,Tile> Art;
    public string Glyph="",Kind="normal"; public int W,H;
    public float ScaleBy; public bool Hot,DownNow,Selected;public Color Ground;
    public Tile(){
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;Cursor=Cursors.Hand;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Hot=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Hot=DownNow=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);DownNow=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);DownNow=false;Invalidate();}
    protected override void OnPaintBackground(PaintEventArgs e){}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.Clear(Ground);Prepare(g,ScaleBy);
        if(Art!=null)Art(g,this);
        else{
            bool on=Enabled&&Hot,primary=Kind=="primary",quiet=Kind=="bare"||Kind=="danger",choice=Kind=="choice",tint=Selected||Kind=="tint";
            Color color=!Enabled?Dim:primary?JadeText:tint?Jade:Kind=="danger"?Red:quiet?Sub:Ink;
            Color bg=primary&&Enabled?(on?Palette(0x80ECD4,0x006657):Jade):tint?JadeSoft:on?Hover:quiet?Ground:choice?Well:Box;
            if(DownNow)bg=Hover;
            Rect(g,bg,0,0,W,H,7,primary||quiet||tint?Color.Transparent:on?Jade:Line);
            if(choice){Txt(g,Text,11,0,W-39,H,color);Ico(g,Skin.Down,W-18,H/2,Dim,12);}
            else {
                int width=Glyph==""||Text==""?0:21;
                if(Glyph!=""){
                    int sz=Text==""?16:15;
                    float label=Text==""?0:Math.Min(W-27,g.MeasureString(Text,FontPx(14,primary)).Width);
                    float left=(W-label-width)/2f;
                    Ico(g,Glyph,Text==""?W/2f:left+8,H/2f,color,sz);
                    if(Text!="")Txt(g,Text,left+width-1,0,label+3,H,color,14,primary,1);
                }else Txt(g,Text,1,0,W-2,H,color,14,primary,1);
            }
        }
        if(Focused&&ShowFocusCues)Rect(g,Color.Transparent,2,2,W-4,H-4,5,Blue);
    }
}
class Canvas:Panel {
    public float ScaleBy;public Action<Graphics> Draw;
    public Canvas(){DoubleBuffered=true;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);}
    protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(BackColor);Prepare(g,ScaleBy);Draw?.Invoke(g);}
}
class View:Form {
    protected float scale;
    protected int D(int i)=>(int)Math.Round(i*scale);
    protected ToolTip tip=new ToolTip{InitialDelay=420,ReshowDelay=150,AutoPopDelay=6000};
    protected int VW,VH;
    public View(int w,int h,string title){
        Icon=AppIcon;AutoScaleMode=AutoScaleMode.None;Text=title;Font=MainFont;BackColor=Base;ForeColor=Ink;StartPosition=FormStartPosition.CenterParent;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;
        using(var g=CreateGraphics())scale=g.DpiX/96;
        var available=Screen.FromPoint(Cursor.Position).WorkingArea;
        if(w!=910)scale=Math.Min(scale,Math.Min((available.Width-32f)/w,(available.Height-76f)/h));
        VW=w;VH=h;ClientSize=new Size(D(w),D(h));DoubleBuffered=true;
        Shown+=(o,e)=>Frame(this);
    }
    protected override void Dispose(bool disposing){if(disposing)tip.Dispose();base.Dispose(disposing);}
    protected T Put<T>(Control p,T c,int x,int y,int w,int h) where T:Control{
        c.SetBounds(D(x),D(y),D(w),D(h));p.Controls.Add(c);return c;
    }
    protected Canvas Area(Control p,int x,int y,int w,int h,Color bg,Action<Graphics> art=null)=>Put(p,new Canvas{ScaleBy=scale,BackColor=bg,Draw=art},x,y,w,h);
    protected Tile Btn(Control p,string text,int x,int y,int w,int h,Action action,string kind="normal",string glyph="",string help="",Color ground=default(Color)){
        var b=new Tile{W=w,H=h,Text=text,Kind=kind,Glyph=glyph,Ground=ground.A==0?p.BackColor:ground,ScaleBy=scale,AccessibleName=help==""?text:help};
        b.Click+=(o,e)=>action();if(help!="")tip.SetToolTip(b,help);return Put(p,b,x,y,w,h);
    }
    protected Tile PaintButton(Control p,string name,int x,int y,int w,int h,Action act,Action<Graphics,Tile> art,Color color){
        var b=Btn(p,"",x,y,w,h,act,"bare","","",color);b.Art=art;b.AccessibleName=name;return b;
    }
    protected TextBox Input(Control p,int x,int y,int w,int h,string text="",bool multi=false,bool secret=false,string name=""){
        var a=Area(p,x,y,w,h,p.BackColor);
        var edit=Put(a,new TextBox{Font=FontPx(Math.Max(10,(int)Math.Round(13.5*scale))),BorderStyle=BorderStyle.None,BackColor=Well,ForeColor=Ink,AutoSize=false,Multiline=multi,AcceptsReturn=multi,UseSystemPasswordChar=secret,
            Text=text??"",MaxLength=multi?8388608:32767,AccessibleName=name,ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None},10,multi?8:(h-21)/2,w-20,multi?h-16:22);
        if(multi)edit.HandleCreated+=(o,e)=>SetWindowTheme(edit.Handle,Dark?"DarkMode_Explorer":"Explorer",null);
        a.Draw=g=>Rect(g,Well,0,0,w,h,7,edit.Focused?Jade:Line);
        edit.Enter+=(o,e)=>a.Invalidate();edit.Leave+=(o,e)=>a.Invalidate();a.Click+=(o,e)=>edit.Focus();return edit;
    }
    protected Tile Toggle(Control p,int x,int y,bool enabled,string name,Action change,Color ground){
        var b=PaintButton(p,name,x,y,44,28,change,(g,c)=>{
            Color fill=!c.Enabled?Line:c.Selected?Jade:c.Hot?Dim:Palette(0x485A70,0xA3B3C6);
            Rect(g,fill,1,2,42,24,11);Dot(g,!c.Enabled?Dim:c.Selected?JadeText:Color.White,c.Selected?31:13,14,8);
        },ground);
        b.Selected=enabled;b.AccessibleRole=AccessibleRole.CheckButton;return b;
    }
    protected void Popup(Control owner,IEnumerable<string> labels,Action<int> set,int selected=-1,string[] hints=null){
        var list=labels.ToArray();if(list.Length==0)return;
        if(list.Length>16){
            using(var pick=new Picker(list,selected)){if(pick.ShowDialog(this)==DialogResult.OK)set(pick.Chosen);}return;
        }
        var menu=new ContextMenuStrip{Font=MainFont,ShowItemToolTips=hints!=null};
        for(int j=0;j<list.Length;j++){
            int i=j;var mi=new ToolStripMenuItem(list[i].Replace("&","&&")){Checked=i==selected};
            if(hints!=null&&i<hints.Length)mi.ToolTipText=hints[i];
            mi.Click+=(o,e)=>{if(!IsDisposed)BeginInvoke((Action)(()=>{if(!IsDisposed)set(i);}));};
            menu.Items.Add(mi);
        }
        Skin.Menu(menu);menu.Closed+=(o,e)=>{if(!IsDisposed)BeginInvoke((Action)menu.Dispose);};
        menu.Show(owner,new Point(0,owner.Height+2));
    }
    protected Tile Choice(Control p,int x,int y,int w,string label,string[] items,int index,Action<int> set){
        Tile b=null;
        b=Btn(p,index>=0&&index<items.Length?items[index]:"请选择",x,y,w,35,()=>Popup(b,items,i=>{index=i;b.Text=items[i];set(i);},index),"choice");
        b.AccessibleName=label;return b;
    }
    protected void ResetPanel(Control p){
        void Forget(Control node){if(node is Tile||node is TextBox)tip.SetToolTip(node,null);if(node.HasChildren)foreach(Control child in node.Controls)Forget(child);}
        foreach(Control c in p.Controls.Cast<Control>().ToArray()){Forget(c);c.Dispose();}
    }
}
class Picker:View {
    public int Chosen;
    public Picker(string[] items,int current):base(446,452,"选择项目"){
        TextBox search=Input(this,18,16,410,36,"",false,false,"搜索");tip.SetToolTip(search,"输入名称筛选");
        var list=Put(this,new ListBox{DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=D(34),BorderStyle=BorderStyle.None,BackColor=Box,ForeColor=Ink,IntegralHeight=false},18,65,410,315);
        list.DrawItem+=(o,e)=>{if(e.Index<0)return;bool on=(e.State&DrawItemState.Selected)!=0;
            using(var brush=new SolidBrush(on?JadeSoft:Box))e.Graphics.FillRectangle(brush,e.Bounds);
            var r=e.Bounds;r.X+=D(9);r.Width-=D(16);
            TextRenderer.DrawText(e.Graphics,items[(int)list.Items[e.Index]],MainFont,r,on?Jade:Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        };
        Action rebuild=()=>{list.BeginUpdate();list.Items.Clear();for(int i=0;i<items.Length;i++)if(items[i].IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(i);list.SelectedItem=current;if(list.SelectedIndex<0&&list.Items.Count>0)list.SelectedIndex=0;list.EndUpdate();};
        search.TextChanged+=(o,e)=>rebuild();rebuild();
        Action ok=()=>{if(list.SelectedIndex>=0){Chosen=(int)list.SelectedItem;DialogResult=DialogResult.OK;}};
        list.DoubleClick+=(o,e)=>ok();CancelButton=Btn(this,"取消",228,397,94,36,Close);
        AcceptButton=Btn(this,"选择",334,397,94,36,ok,"primary");
    }
}
class Dialog:View {
    public Dialog(string title,string text,bool ask):base(450,194,title){
        Area(this,20,9,410,116,Base,g=>Txt(g,text,0,0,410,116,Ink,14,false,0,false,true));
        Area(this,0,126,450,1,Line);
        if(ask)CancelButton=Btn(this,"取消",228,141,96,36,Close);
        AcceptButton=Btn(this,ask?"确认":"知道了",334,141,96,36,()=>DialogResult=DialogResult.OK,"primary");
    }
    public static bool Ask(string title,string text){using(var d=new Dialog(title,text,true))return d.ShowDialog(Form.ActiveForm)==DialogResult.OK;}
    public static void Alert(string title,string text){
        if(text.Length>96||text.Contains("\n")){
            using(var d=new Reader(title,text.Replace("\r\n","\n").Replace("\n","\r\n"),true))d.ShowDialog(Form.ActiveForm);
        }else using(var d=new Dialog(title,text,false))d.ShowDialog(Form.ActiveForm);
    }
}
}
