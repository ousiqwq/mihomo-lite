// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;
using Microsoft.Win32;
using static MihomoLite.Engine;
using Timer=System.Windows.Forms.Timer;
using Map=System.Collections.Generic.Dictionary<string,object>;
[assembly:System.Reflection.AssemblyTitle("Mihomo Lite")]
[assembly:System.Reflection.AssemblyVersion("3.2.3.1")]
namespace MihomoLite {
class Tray : ApplicationContext {
    public Settings State=>current.State;
    public bool Running=>current.Running;
    public bool SystemOn=>current.SystemOn;
    public bool AdminBoot{get;private set;}
    public bool LoginEnabled{get;private set;}
    public bool Checking{get;private set;}
    public string RefreshError{get;private set;}="";
    bool busy;
    int generation;
    public bool Busy{
        get=>busy;
        set{busy=value;if(value)generation++;}
    }
    public Icon Icon=>Skin.AppIcon;
    public StartupOptions Next=>current.Next;
    public TunStatus Tun=new TunStatus();
    public bool Pending=>Running&&(Next.Proxy!=SystemOn||Tun.Pending(State,Next));
    NotifyIcon tray; ContextMenuStrip menu=new ContextMenuStrip();
    Timer tick=new Timer{Interval=1200}; EventWaitHandle signal;
    MainWindow win;
    Snapshot current;
    Runtime cachedRun=>current.Run;
    public readonly WindowStateFile Layout=new WindowStateFile();
    bool closing;
    void SessionEnding(object sender,SessionEndingEventArgs e){
        if(!e.Cancel&&Running)try{Locked(()=>{Stop(true);return true;});}catch{}
    }
    public void Collapse(){
        if(win==null||win.IsDisposed)return;
        var old=win;win=null;
        old.Persist();old.Hide();old.Dispose();
        tick.Interval=550;
        // Release the page tree and the decrypted view after its event handlers have returned.
        var idle=new Timer{Interval=650};
        idle.Tick+=(o,e)=>{idle.Stop();idle.Dispose();if(win==null&&!Busy)GC.Collect(2,GCCollectionMode.Optimized,false);};
        idle.Start();
    }
    public static string ModeName(string m)=>m=="rule"?"规则":m=="global"?"全局":"直连";
    public static string Pretty(string target)=>target=="direct"?"直连":target=="proxy"?"默认代理":target=="reject"?"拒绝":target.StartsWith("node:")?target.Substring(5):target;
    static void Error(Exception e)=>Dialog.Alert(e.Message.Contains("TUN")?"TUN 需要处理":"操作未完成",e.Message);
    [STAThread] static void Main(string[] a){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException+=(o,e)=>Error(e.Exception);
        if(a.Length==2&&a[0]=="--login-settings"&&(a[1]=="admin"||a[1]=="off")){
            try{
                if(!Admin)throw new Exception("Windows 未授予管理员权限，请允许授权后重试。");
                Locked(()=>{AutoStart(a[1]=="admin",a[1]=="admin");return true;});
            }catch(Exception e){
                Environment.ExitCode=1;Skin.Init();
                Dialog.Alert("管理员自启设置失败",e.Message+"\nWindows 错误码 0x"+e.GetBaseException().HResult.ToString("X8"));
            }
            return;
        }
        try{
            bool take=a.Contains("--takeover");
            string id=@"Local\MihomoLite.Desktop";
            using(var mutex=new Mutex(false,id+".Single")){
                bool owned=true;
                try{owned=mutex.WaitOne(take?10000:0);}catch(AbandonedMutexException){}
                if(!owned){
                    if(!a.Contains("--tray"))using(var ev=EventWaitHandle.OpenExisting(id+".Show"))ev.Set();
                    return;
                }
                try{
                    using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset,id+".Show"))
                    using(var shell=new Tray(ev,a)){Application.Run(shell);shell.Layout.Flush();}
                }finally{mutex.ReleaseMutex();}
            }
        }catch(Exception e){Error(e);}
    }
    Tray(EventWaitHandle ev,string[] args){
        signal=ev;
        current=Locked(()=>{Recover();return Snapshot.Read();});
        try{Layout=Read<WindowStateFile>("window.json")??new WindowStateFile();}catch{}
        AdminBoot=AdminLogin();LoginEnabled=AdminBoot||AutoStart();
        Skin.Init();
        SystemEvents.SessionEnding+=SessionEnding;
        tray=new NotifyIcon{Icon=Icon,Text="Mihomo Lite",ContextMenuStrip=menu,Visible=true};
        tray.MouseClick+=(o,e)=>{if(e.Button==MouseButtons.Left)Show();};
        menu.Opening+=(o,e)=>{e.Cancel=false;BuildMenu();};
        menu.Items.Add("打开");
        UpdateLabel();
        if(!args.Contains("--tray"))Show();else tick.Interval=550;
        int idleTicks=0;
        tick.Tick+=(o,e)=>{
            if(signal.WaitOne(0))Show();
            if(win==null&&++idleTicks%6!=0)return;
            if(Busy)return;
            Refresh(false);
        };
        if(win==null)Refresh(true);
        tick.Start();
        bool login=args.Contains("--tray")&&!args.Contains("--takeover")&&(args.Contains("--logon")||LoginEnabled);
        bool resume=!args.Contains("--takeover")&&!Running&&(login||Next.Resume);
        if(resume||args.Contains("--takeover")){
            var once=new Timer{Interval=90};
            once.Tick+=(o,e)=>{
                once.Stop();once.Dispose();
                if(args.Contains("--exit")&&Admin){Quit(true);return;}
                if(args.Contains("--stop")&&Admin){Work(s=>Stop(),"内核已停止");return;}
                if(args.Contains("--restart")){BeginStart(true);return;}
                if((resume||args.Contains("--start"))&&!Running)BeginStart(false,resume||args.Contains("--restore"));
            };
            once.Start();
        }
    }
    void BuildMenu(){
        foreach(var item in menu.Items.Cast<ToolStripItem>().ToArray())item.Dispose();
        void Item(string title,Action action,bool check=false,bool enabled=true){
            var m=new ToolStripMenuItem(title.Replace("&","&&")){Checked=check,Enabled=enabled&&!Busy};
            m.Click+=(o,e)=>action();menu.Items.Add(m);
        }
        Item("打开 Mihomo Lite",Show);
        menu.Items[0].Enabled=true;
        Item(Running?"停止内核":"启动内核",Toggle);
        Item("启动时使用系统代理",()=>Stage("system",Next.Proxy?"off":"on"),Next.Proxy);
        Item("启动时启用 TUN",()=>Stage("tun",Next.Tun?"off":"on"),Next.Tun);
        menu.Items.Add(new ToolStripSeparator());
        foreach(var m in new[]{"rule","global","direct"})Item(m=="rule"?DefaultPlan:ModeName(m)+"模式",()=>Change(s=>SetMode(s,m)),State.Mode==m&&(m!="rule"||!State.ForceProxy&&State.Plan==DefaultPlan));
        Item("代理并保留分流",()=>Change(s=>SetMode(s,"proxy")),State.ForceProxy);
        var saved=new ToolStripMenuItem("分流方案 · "+ActiveLabel(State).Replace("&","&&")){Enabled=!Busy};
        foreach(string name in PlanNames(State)){
            var it=new ToolStripMenuItem(name.Replace("&","&&")){Checked=State.Mode=="rule"&&!State.ForceProxy&&State.Plan==name};
            it.Click+=(o,e)=>Change(s=>UsePlan(s,name));saved.DropDownItems.Add(it);
        }
        saved.DropDownItems.Add("管理方案…",null,(o,e)=>{Show();win.Page(3);});menu.Items.Add(saved);
        var sub=new ToolStripMenuItem("默认代理 · "+(State.Selected==""?"未选择":State.Selected.Replace("&","&&"))){Enabled=!Busy};
        foreach(var n in Outbounds(State).Take(28)){
            var c=new ToolStripMenuItem(Describe(State,n).Replace("&","&&")){Checked=State.Selected==n};
            c.Click+=(o,e)=>Change(s=>s.Selected=n);sub.DropDownItems.Add(c);
        }
        sub.DropDownItems.Add("全部节点…",null,(o,e)=>{Show();win.Page(2);});menu.Items.Add(sub);
        Item("编辑分流…",()=>{Show();win.Page(1);});
        Item(AdminBoot?"管理员登录自启":"登录时启动内核并收起到托盘",ToggleStartup,LoginEnabled);
        if(!AdminBoot)Item("设置管理员自启…",EnableAdminLogin);
        var themes=new ToolStripMenuItem("外观");
        for(int i=0;i<3;i++){
            int j=i;var it=new ToolStripMenuItem(Skin.Modes[i]){Checked=Skin.Mode==i};
            it.Click+=(o,e)=>{Skin.Change(j);win?.RepaintAll();};themes.DropDownItems.Add(it);
        }
        menu.Items.Add(themes);
        menu.Items.Add(new ToolStripSeparator());
        if(Pending)Item("重启并应用勾选项",()=>BeginStart(true));
        Item("退出并记住运行状态",()=>Quit(true));
        Skin.Menu(menu);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr hwnd,int command);
    public void Show(){
        if(closing)return;
        tick.Interval=1400;
        if(win==null||win.IsDisposed){
            win=new MainWindow(this);
            if(Busy)win.Progress(true,"正在处理…");
        }
        if(win.WindowState==FormWindowState.Minimized)win.WindowState=Layout.Maximized?FormWindowState.Maximized:FormWindowState.Normal;
        win.Show();
        if(!IsWindowVisible(win.Handle))ShowWindow(win.Handle,win.WindowState==FormWindowState.Maximized?3:1);
        win.Activate();
        Refresh(true);
    }
    void UpdateLabel(){
        tray.Text="Mihomo Lite · "+(Running?ActiveLabel(State)+" · "+State.Port:"已停止");
    }
    // A tray click must not depend on disk I/O, Task Scheduler RPC or the core API.
    sealed class Snapshot {
        public Settings State;
        public StartupOptions Next;
        public Runtime Run;
        public bool Running,SystemOn;
        public DateTime SettingsStamp{get;private set;}
        DateTime options,runtime;
        static DateTime Stamp(string file)=>File.GetLastWriteTimeUtc(PathOf(file));
        public bool Changed()=>SettingsStamp!=Stamp("settings.json")||options!=Stamp("startup.json")||
            runtime!=Stamp("runtime.json")||SystemOn!=OwnProxy();
        public static Snapshot Read(){
            var x=new Snapshot{SettingsStamp=Stamp("settings.json"),options=Stamp("startup.json"),runtime=Stamp("runtime.json")};
            x.State=Load();x.Next=Options();x.Run=RunInfo();
            x.Running=Alive(x.Run);x.SystemOn=OwnProxy();
            return x;
        }
    }
    bool polling,queued;
    public async void Refresh(bool full){
        if(closing||Busy)return;
        if(polling){queued|=full;return;}
        polling=true;
        int token=generation;
        var last=current;
        bool admin=AdminBoot,login=LoginEnabled,follow=win!=null&&Skin.Mode==0,dark=false;
        var tun=Tun;
        if(full){Checking=true;win?.StatusChanged();}
        try{
            var next=await Task.Run(()=>{
                if(follow)dark=Skin.SystemDark();
                if(last.Running&&!Alive(last.Run))Locked(()=>{Recover();return true;});
                else if(!full&&!last.Changed())return null;
                var state=Snapshot.Read();
                tun=state.Running?InspectTun(state.Run,state.State):new TunStatus();
                admin=AdminLogin();login=admin||AutoStart();
                return state;
            });
            if(closing||token!=generation)return;
            bool repaint=follow&&Skin.Mode==0&&Skin.Follow(dark);
            if(next==null){if(repaint)win?.RepaintAll();return;}
            RefreshError="";
            bool changed=next.State.Revision!=State.Revision||next.SettingsStamp!=last.SettingsStamp;
            bool redraw=changed||Running!=next.Running||SystemOn!=next.SystemOn||
                Next.Proxy!=next.Next.Proxy||Next.Tun!=next.Next.Tun||Next.Stack!=next.Next.Stack||
                Tun.Enabled!=tun.Enabled||Tun.Up!=tun.Up||Tun.Problem!=tun.Problem||Tun.Stack!=tun.Stack||
                Tun.Device!=tun.Device||AdminBoot!=admin||LoginEnabled!=login;
            if(!changed)next.State=State;
            current=next;Tun=tun;AdminBoot=admin;LoginEnabled=login;
            if(redraw)UpdateLabel();
            if(redraw||repaint)win?.Sync(changed);
        }catch(Exception e){
            if(!closing&&generation==token)RefreshError="状态未更新，请稍后刷新 · "+e.Message;
        }finally{
            polling=false;
            if(Checking){Checking=false;if(!closing)win?.StatusChanged();}
            if(queued){queued=false;Refresh(true);}
        }
    }
    public void Saved(Settings state){
        current.State=state;
        UpdateLabel();
        Refresh(true);
    }
    public void Change(Action<Settings> action,Action onSuccess=null){
        int ver=State.Revision;
        Work(s=>{if(ver!=s.Revision)throw new Exception("CLI 已更新设置。请核对后重试。");action(s);Commit(s);},"已保存",onSuccess);
    }
    public async void Work(Action<Settings> action,string msg,Action onSuccess=null,bool external=false){
        if(Busy)return;
        Busy=true;win?.Progress(true,"正在处理…");
        try{
            await Task.Run(()=>{
                if(external)action(null);
                else Locked(()=>{action(Load());return true;});
            });
            current=await Task.Run(Snapshot.Read);
            if(!Running)Tun=new TunStatus();
            UpdateLabel();win?.Sync(true);
            win?.Progress(false,msg+"  ·  "+DateTime.Now.ToString("HH:mm:ss"));onSuccess?.Invoke();
        }catch(OperationCanceledException) when(external){win?.Progress(false,"自启设置未更改");}
        catch(Exception e){win?.Progress(false,"操作未完成");Error(e);}
        finally{Busy=false;Refresh(true);}
    }
    public void ToggleStartup(){
        bool enabled=!LoginEnabled;
        if(enabled&&Next.Tun){EnableAdminLogin();return;}
        SetLogin(enabled,false);
    }
    void EnableAdminLogin(){
        if(Dialog.Ask("管理员登录自启","将程序安装到受保护的程序目录，并为当前账户创建登录任务。授权一次后，登录时会以管理员身份启动托盘和内核。是否继续？"))SetLogin(true,true);
    }
    void SetLogin(bool enabled,bool elevated){
        bool needAdmin=elevated||AdminBoot;
        Work(s=>{
            if(needAdmin&&!Admin){
                var info=new ProcessStartInfo(Gui,"--login-settings "+(enabled?"admin":"off")){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=Home};
                try{using(var p=Process.Start(info)){
                    p.WaitForExit();
                    if(p.ExitCode!=0)throw new OperationCanceledException();
                }}catch(System.ComponentModel.Win32Exception e) when(e.NativeErrorCode==1223){
                    throw new Exception("Windows 授权已取消或超时，自启设置未更改。请在弹窗中选择“是”。");
                }
            }else AutoStart(enabled,elevated);
        },enabled?(elevated?"已启用管理员登录自启":"登录时按勾选项启动内核并收起到托盘"):"已关闭开机自启",external:needAdmin&&!Admin);
    }
    public void Stage(string key,string value){
        Work(s=>Configure(key,value),Running?"已保存，重启内核后应用":"已保存启动选项");
    }
    public void Elevate(string flag){
        if(Busy||closing)return;
        try{
            var args="--takeover "+flag+(win==null?" --tray":"");
            Process.Start(new ProcessStartInfo(Gui,args){UseShellExecute=true,Verb="runas"});
            Quit(false);
        }catch(System.ComponentModel.Win32Exception e){
            if(e.NativeErrorCode==1223){
                if(flag.Contains("--restore")&&Next.Proxy&&Next.Tun&&!Running){
                    Work(s=>Start(s,true),"系统代理已启动");return;
                }
                string note="Windows 管理员授权已取消或超时。勾选项已保留。";
                if(Next.Tun&&!Tun.Active)note+="\nTUN 未开启。请点击「以管理员打开」并允许授权，再启动或重启内核。";
                Error(new Exception(note));
            }
            else Error(e);
        }catch(Exception e){Error(e);}
    }
    public void BeginStart(bool restart,bool automatic=false){
        if(!Admin&&(Next.Tun||restart&&cachedRun.Elevated)){Elevate(restart?"--restart":automatic?"--start --restore":"--start");return;}
        Work(s=>{if(restart)Restart(s);else Start(s,automatic);},restart?"已重启并应用启动选项":"已按勾选项启动内核");
    }
    public void Toggle(){
        if(!Running){BeginStart(false);return;}
        if(!Admin&&cachedRun.Elevated)Elevate("--stop");
        else Work(s=>Stop(),"内核已停止，保留勾选项");
    }
    public void Quit(bool stop){
        if(Busy)return;
        if(stop&&Running&&!Admin&&RunInfo().Elevated){Elevate("--exit");return;}
        if(stop)try{Locked(()=>{Stop(true);return true;});}catch(Exception e){Error(e);return;}
        closing=true;SystemEvents.SessionEnding-=SessionEnding;
        tick.Stop();tick.Dispose();tray.Visible=false;tray.Dispose();menu.Dispose();
        win?.Persist();win?.Dispose();ExitThread();
    }
}
}
