using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Collections.Generic;

// Only the GBT2759 (MO27Q28GR) monitor. Never address a display by its Windows number.
internal sealed class MonitorLink : IDisposable
{
    internal const uint Pc = 0x11, Laptop = 0x10;
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Phys { public IntPtr h; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string name; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Info { public int size; public int l,t,r,b,wl,wt,wr,wb,flags; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string device;}
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Dev { public int size; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string device; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string descr; public int flags; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string id; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string key; }
    delegate bool Callback(IntPtr m,IntPtr dc,IntPtr rect,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr rect,Callback cb, IntPtr data);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr m, ref Info info);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string name,uint i,ref Dev dev, uint flags);
    [DllImport("dxva2.dll", SetLastError=true)] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr m, out uint n);
    [DllImport("dxva2.dll", SetLastError=true)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr m, uint n, [Out]Phys[] a);
    [DllImport("dxva2.dll", SetLastError=true)] static extern bool DestroyPhysicalMonitors(uint n, [In]Phys[] a);
    [DllImport("dxva2.dll", SetLastError=true)] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h,byte vcp, out int type, out uint current,out uint max);
    [DllImport("dxva2.dll", SetLastError=true)]
    static extern bool SetVCPFeature(IntPtr h,byte vcp,uint value);

    private Phys[] monitors;
    private MonitorLink(Phys[] m) { monitors=m; }

    internal static bool Matches(string id) {
        return id != null && id.StartsWith(@"MONITOR\GBT2759\", StringComparison.OrdinalIgnoreCase);
    }

    internal static MonitorLink Open() {
        var found = new List<IntPtr>();
        bool ok = EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr m, IntPtr dc, IntPtr bounds, IntPtr arg) {
            Info i = new Info(); i.size=Marshal.SizeOf(i);
            if(!GetMonitorInfo(m,ref i)) return true;
            Dev d = new Dev(); d.size=Marshal.SizeOf(d);
            if(!EnumDisplayDevices(i.device,0,ref d,0) || !Matches(d.id)) return true;
            found.Add(m);
            return true;
        },IntPtr.Zero);
        if(!ok || found.Count==0) throw new InvalidOperationException("MO27Q28GR не найден. Проверь подключение и режим «Расширить» в Win + P.");
        if(found.Count!=1) throw new InvalidOperationException("Найдено несколько MO27Q28GR. Переключение отменено.");
        uint count;
        if(!GetNumberOfPhysicalMonitorsFromHMONITOR(found[0], out count) || count!=1)
            throw new InvalidOperationException("Нужен один физический монитор MO27Q28GR на этом выходе.");
        Phys[] a=new Phys[1];
        if(!GetPhysicalMonitorsFromHMONITOR(found[0],1,a))
            throw new InvalidOperationException("Не удалось открыть MO27Q28GR в Windows.");
        return new MonitorLink(a);
    }

    internal uint Read() {
        int type,err=0;uint value,max;
        for(int i=0;i<3;i++) {
            if(GetVCPFeatureAndVCPFeatureReply(monitors[0].h,0x60,out type,out value,out max)) return value;
            err=Marshal.GetLastWin32Error();
            if(i<2)Thread.Sleep(160);
        }
        throw new InvalidOperationException("Нет ответа DDC/CI от MO27Q28GR (0x"+err.ToString("X")+"). Проверь кабель и активный вход.");
    }
    internal static uint Other(uint current) {
        if(current==Pc) return Laptop;
        if(current==Laptop) return Pc;
        throw new InvalidOperationException("Вход 0x"+current.ToString("X")+" не входит в пару HDMI 1 и Type-C. Переключение отменено.");
    }
    internal void Select(uint which) {
        if(which!=Pc && which!=Laptop) throw new ArgumentOutOfRangeException("which");
        if(!SetVCPFeature(monitors[0].h,0x60,which)){
            int err=Marshal.GetLastWin32Error();
            throw new InvalidOperationException("Команда DDC/CI не подтверждена (0x"+err.ToString("X")+"). Если экран не переключился, нажми KVM на мониторе.");
        }
    }
    public void Dispose() {
        if(monitors!=null){DestroyPhysicalMonitors(1,monitors);monitors=null;}
    }
}
