using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Threading.Tasks;

[assembly: AssemblyTitle("MO27Q28GR KVM")]
[assembly: AssemblyDescription("Горячая клавиша Ctrl + Alt + K для MO27Q28GR")]
[assembly: AssemblyProduct("MO27Q28GR KVM")]
[assembly: AssemblyVersion("1.0.0.0")]

internal static class Startup
{
    const string Name = "MO27Q28GR-KVM";
    internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Name);
    internal static readonly string ProgramFile = Path.Combine(Folder,Name+".exe");
    static readonly string Shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),Name+".lnk");
    internal static bool Enabled { get { return File.Exists(Shortcut); } }

    // Only on explicit opt-in. The shortcut references a local copy, even if launched from a flash drive.
    internal static void Change(bool enable) {
        if(!enable && !Enabled) return;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
        dynamic shortcut=null;
        try {
            shortcut=shell.CreateShortcut(Shortcut);
            if(Enabled && !string.Equals((string)shortcut.TargetPath, ProgramFile, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Существует одноимённый ярлык другой программы. Он оставлен без изменений.");
            if(!enable) { File.Delete(Shortcut); return; }
            Directory.CreateDirectory(Folder);
            if(!string.Equals(Application.ExecutablePath, ProgramFile, StringComparison.OrdinalIgnoreCase)) {
                if(!File.Exists(ProgramFile)) File.Copy(Application.ExecutablePath,ProgramFile,false);
                else if(!System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(Application.ExecutablePath),File.ReadAllBytes(ProgramFile)))
                    throw new IOException("В папке "+Folder+" уже есть другая версия. Она оставлена без изменений.");
            }
            shortcut.TargetPath=ProgramFile;
            shortcut.Arguments="--tray";
            shortcut.WorkingDirectory=Folder;
            shortcut.IconLocation=ProgramFile+",0";
            shortcut.Description="Ctrl + Alt + K  •  HDMI 1 ↔ USB-C";
            shortcut.Save();
        } finally {
            if(shortcut!=null) Marshal.FinalReleaseComObject(shortcut);
            Marshal.FinalReleaseComObject(shell);
        }
    }
}

internal sealed class Binding : NativeWindow, IDisposable
{
    const int Id=0x2701, WmHotkey=0x0312;
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    readonly Action action;
    bool bound;
    internal Binding(Action fn) {
        action=fn;
        CreateHandle(new CreateParams { Caption="MO27Q28GR KVM Shortcut", Parent=new IntPtr(-3) });
        // MOD_NOREPEAT | MOD_CONTROL | MOD_ALT, VK_K
        bound=RegisterHotKey(Handle,Id,0x4003,0x4B);
        if(!bound) {
            int error=Marshal.GetLastWin32Error();
            DestroyHandle();
            throw new InvalidOperationException("Windows не зарегистрировала Ctrl + Alt + K (код "+error+"). Проверь, свободно ли сочетание, и запусти утилиту снова.");
        }
    }
    protected override void WndProc(ref Message m) {
        if(bound && m.Msg==WmHotkey && m.WParam.ToInt32()==Id) { action(); return; }
        base.WndProc(ref m);
    }
    // Query only the three shortcut keys, only after WM_HOTKEY. Avoid detaching a keyboard with modifiers held.
    internal static bool Released() {
        for(int i=0;i<120;i++) {
            if(GetAsyncKeyState(0x11)>=0 && GetAsyncKeyState(0x12)>=0 && GetAsyncKeyState(0x4B)>=0)return true;
            Thread.Sleep(25);
        }
        return false;
    }
    public void Dispose() {
        if(bound) { UnregisterHotKey(Handle,Id);bound=false; }
        if(Handle!=IntPtr.Zero)DestroyHandle();
    }
}

internal sealed class Tray : ApplicationContext
{
    const string Title="MO27Q28GR KVM";
    const string Id=@"Local\MO27Q28GR-KVM.1";
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly NotifyIcon icon=new NotifyIcon();
    readonly Icon image;
    readonly Binding binding;
    readonly ToolStripMenuItem start=new ToolStripMenuItem("Запускать вместе с Windows");

    readonly Stopwatch clock=Stopwatch.StartNew();
    long nextTime;
    bool busy,closed;
    Tray(bool silent) {
        menu.Items.Add("Переключить KVM     Ctrl + Alt + K",null,delegate { Switch(false); });
        menu.Items.Add("Проверить подключение",null,delegate { Switch(true); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(start);
        start.Checked=Startup.Enabled;
        start.Click+=delegate { ChangeStartup(!Startup.Enabled); };
        menu.Items.Add("Выход",null,delegate { ExitThread(); });
        image=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        icon.Icon=image;
        icon.ContextMenuStrip=menu;
        icon.Text=Title+"  •  Ctrl + Alt + K";
        icon.DoubleClick+=delegate { Switch(true); };
        binding=new Binding(delegate {Switch(false);});
        icon.Visible=true;

        boundSignal=new EventWaitHandle(false,EventResetMode.ManualReset,Id+".HotkeyReady");
        boundSignal.Set();
        if(!silent) {
            if(!Startup.Enabled) {
                if(MessageBox.Show("Ctrl + Alt + K переключает экран, клавиатуру и мышь между HDMI 1 и USB-C.\n\nЗапускать утилиту при входе в Windows? Копия сохранится в папке пользователя. Если выбрать «Нет», утилита будет работать до выхода.",Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)
                    ChangeStartup(true);
            }
            icon.ShowBalloonTip(3500,Title,"Ctrl + Alt + K готово. Нажми и отпусти все три клавиши.",ToolTipIcon.Info);
        }
    }
    readonly EventWaitHandle boundSignal;
    void ChangeStartup(bool enable) {
        try {Startup.Change(enable);}
        catch(Exception ex){MessageBox.Show("Не удалось изменить автозапуск. "+ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        start.Checked=Startup.Enabled;
    }
    static string Execute(bool check) {
        if(!check && !Binding.Released()) throw new InvalidOperationException("Отпусти все три клавиши, затем коротко нажми Ctrl + Alt + K.");
        using(MonitorLink link=MonitorLink.Open()) {
            uint current=link.Read();
            uint target=MonitorLink.Other(current);
            if(check) return "MO27Q28GR отвечает по DDC/CI.\nСейчас активен "+(current==MonitorLink.Pc?"HDMI 1 (ПК)":"Type-C (ноутбук)")+".\nCtrl + Alt + K переключит на "+(target==MonitorLink.Pc?"HDMI 1.":"Type-C.");
            link.Select(target);
            return null;
        }
    }
    async void Switch(bool check) {
        if(closed || busy || (!check && clock.ElapsedMilliseconds<nextTime))return;
        busy=true;
        try {
            string status=await Task.Run(delegate {return Execute(check);});
            if(!closed && check)MessageBox.Show(status,Title,MessageBoxButtons.OK,MessageBoxIcon.Information);
        } catch(Exception ex) {
            if(closed)return;
            if(check)MessageBox.Show(ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            else icon.ShowBalloonTip(4500,Title,ex.Message,ToolTipIcon.Warning);
        } finally {
            if(!check)nextTime=clock.ElapsedMilliseconds+3500;
            busy=false;
        }
    }
    protected override void Dispose(bool disposing) {
        if(disposing && !closed) {
            closed=true;boundSignal.Reset();boundSignal.Dispose();binding.Dispose();
            icon.Visible=false;icon.Dispose();menu.Dispose();image.Dispose();
        }
        base.Dispose(disposing);
    }

    [STAThread]
    static int Main(string[] args) {
        bool silent=args.Length==1 && args[0]=="--tray";
        if(args.Length>0 && !silent)return 2;
        bool first;
        using(var mutex=new Mutex(true,Id,out first)) {
            if(!first) {
                if(!silent)MessageBox.Show("Утилита уже запущена. Нажми Ctrl + Alt + K для переключения.\nНастройки доступны через значок KVM рядом с часами.",Title);
                return 0;
            }
            try {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using(var tray=new Tray(silent))Application.Run(tray);
                return 0;
            } catch(Exception ex) {
                MessageBox.Show(ex.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            } finally {mutex.ReleaseMutex();}
        }
    }
}
