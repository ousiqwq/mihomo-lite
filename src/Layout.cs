// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using static MihomoLite.Engine;
using static MihomoLite.Skin;
namespace MihomoLite {
class WindowStateFile {
    public int Width=910,Height=622,Page;
    public bool Maximized;
    readonly object gate=new object();
    Task writer;
    string pending;
    public void Save(){
        string value=Json(this);
        lock(gate){
            pending=value;
            if(writer==null)writer=Task.Run(Drain);
        }
    }
    void Drain(){
        while(true){
            string value;
            lock(gate){
                if(pending==null){writer=null;return;}
                value=pending;pending=null;
            }
            try{Write("window.json",value);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    public void Flush(){Task task;lock(gate)task=writer;task?.Wait();}
}
partial class MainWindow {
    readonly Timer layoutTimer=new Timer{Interval=95};
    float dpi;
    WindowStateFile window;
    int W=676;
    int Wide=>W-676;
    int Tall=>VH-622;
    int Mid=>Wide/2;
    int RightExtra=>Wide-Mid;
    Size measured;
    bool ready;
    void SetupWindow(){
        dpi=scale;FormBorderStyle=FormBorderStyle.Sizable;MaximizeBox=true;
        var work=Screen.FromPoint(Cursor.Position).WorkingArea;
        window=ctl.Layout;
        current=Math.Max(0,Math.Min(3,window.Page));
        var edge=SizeFromClientSize(Size.Empty);
        int mx=Math.Max(300,work.Width-edge.Width-14),my=Math.Max(230,work.Height-edge.Height-14);
        float minimum=Math.Min(Math.Min(mx/910f,my/622f),Math.Max(.82f,dpi*.74f));
        MinimumSize=SizeFromClientSize(new Size((int)(910*minimum),(int)(622*minimum)));
        ClientSize=new Size(Math.Min(mx,D(Math.Max(680,Math.Min(window.Width,4200)))),Math.Min(my,D(Math.Max(460,Math.Min(window.Height,3000)))));
        StartPosition=FormStartPosition.Manual;
        Location=new Point(work.Left+(work.Width-Width)/2,work.Top+(work.Height-Height)/2);
        ready=true;FitWindow(false);
        if(window.Maximized)WindowState=FormWindowState.Maximized;
        layoutTimer.Tick+=(o,e)=>{layoutTimer.Stop();FitWindow(true);Persist();};
        ResizeEnd+=(o,e)=>{layoutTimer.Stop();FitWindow(true);Persist();};
        Shown+=(o,e)=>FitWindow(true);
        Resize+=(o,e)=>{
            if(!ready||IsDisposed)return;
            if(WindowState==FormWindowState.Minimized){BeginInvoke((Action)(()=>{if(!IsDisposed&&WindowState==FormWindowState.Minimized)ctl.Collapse();}));return;}
            layoutTimer.Stop();layoutTimer.Start();
        };
        FormClosing+=(o,e)=>{
            if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;BeginInvoke((Action)(()=>{if(!IsDisposed)ctl.Collapse();}));}
            else Persist();
        };
        Disposed+=(o,e)=>{ready=false;layoutTimer.Dispose();};
    }
    void FitWindow(bool render){
        if(!ready||IsDisposed||WindowState==FormWindowState.Minimized||measured==ClientSize)return;
        measured=ClientSize;
        scale=Math.Min(ClientSize.Width/910f,ClientSize.Height/622f);
        if(scale<=0)return;
        VW=Math.Max(910,(int)Math.Floor(ClientSize.Width/scale));
        VH=Math.Max(622,(int)Math.Floor(ClientSize.Height/scale));
        W=Math.Min(1220,VW-234);
        SuspendLayout();
        rail.SetBounds(0,0,D(182),ClientSize.Height);
        body.SetBounds(D(208+(VW-W-234)/2),0,D(W),ClientSize.Height);
        rail.ScaleBy=body.ScaleBy=scale;
        if(render)RepaintAll();
        ResumeLayout(false);
    }
    public void Persist(){
        if(!ready||IsDisposed)return;
        if(WindowState!=FormWindowState.Minimized){
            window.Maximized=WindowState==FormWindowState.Maximized;
            if(!window.Maximized){
                window.Width=(int)Math.Round(ClientSize.Width/dpi);window.Height=(int)Math.Round(ClientSize.Height/dpi);
            }
        }
        window.Page=current;
        window.Save();
    }
    void StartOption(int x,int width,bool isTun){
        bool value=isTun?ctl.Next.Tun:ctl.Next.Proxy,active=ctl.Running&&(isTun?ctl.Tun.Active:ctl.SystemOn);
        string title=isTun?"TUN 虚拟网卡":"系统代理";
        var col=isTun?Jade:Blue;
        int h=154,top=420+Tall/2;
        var area=Area(body,x,top,width,h,Base,g=>{
            Rect(g,Box,0,0,width,h,13,value?Color.FromArgb(160,col):Line);
            Stroke(g,Line,17,92,width-17,92);
            if(!isTun){
                Ico(g,Globe,28,123,Blue,16);
                Txt(g,ctl.Running?(active?"当前已接管 Windows 代理":"当前未接管 Windows 代理"):"仅影响遵循系统代理的应用",46,103,width-56,39,Sub,13);
            }
        });
        var b=PaintButton(area,title,12,10,width-24,77,()=>ctl.Stage(isTun?"tun":"system",value?"off":"on"),(g,t)=>{
            if(t.Hot)Rect(g,Hover,0,0,t.W,77,8);
            Rect(g,value?col:Well,7,12,20,20,5,value?col:Dim);
            if(value)Ico(g,Ok,17,22,Palette(0x091C2A,0xffffff),14);
            Txt(g,title,37,6,t.W-49,31,Ink,16,true);
            string note=ctl.Running?(value==active?(active?"正在使用":"当前未启用"):(value?"重启内核后开启":"重启内核后关闭")):(value?"启动内核时开启":"启动内核时保持关闭");
            bool issue=isTun&&ctl.Tun.Problem!="";
            if(issue)note="状态异常 · 悬停查看处理方法";
            else if(isTun&&value&&active&&ctl.Next.Stack!=ctl.Tun.Stack)note="重启内核后切换协议栈";
            else if(isTun&&value&&!Admin&&!active)note+=" · 需管理员授权";
            Txt(g,note,6,41,t.W-12,26,issue||ctl.Running&&value!=active?Amber:Sub,13);
        },Box);
        b.AccessibleRole=AccessibleRole.CheckButton;b.Selected=value;
        tip.SetToolTip(b,isTun&&ctl.Tun.Problem!=""?ctl.Tun.Problem:
            (isTun&&active?"已连接 "+ctl.Tun.Device+" · "+ctl.Tun.Stack+"\r\n":"")+"先勾选，启动内核时应用。运行中修改可点「重启并应用」。");
        if(isTun)StackMenu(area,width);
    }
}
}
