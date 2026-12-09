using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;

namespace DreamIsland
{
    /// <summary>Один монитор: положение и размер в пикселях (в тех координатах, в которых окна видит это приложение).</summary>
    public sealed class DisplayInfo
    {
        public IntPtr Handle;
        public string Name = "";     // системное имя, например \\.\DISPLAY2: по нему монитор запоминается в настройках
        public int Left, Top, Width, Height;
        public bool Primary;
        public int Number;           // номер слева направо, с 1

        public string Title
        {
            get { return "Монитор " + Number + (Primary ? " (основной)" : "") + ", " + Width + "×" + Height; }
        }

        public bool SameAs(DisplayInfo o)
        {
            return o != null && Name == o.Name && Left == o.Left && Top == o.Top && Width == o.Width && Height == o.Height;
        }
    }

    /// <summary>Список мониторов и «какой сейчас активный / под курсором».</summary>
    public static class Displays
    {
        /// <summary>Монитор, на котором сейчас остров (ставит главное окно; по нему открываются настройки и диалоги).</summary>
        public static DisplayInfo Current;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int left, top, right, bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        private delegate bool MonitorEnumProc(IntPtr hMon, IntPtr hdc, ref RECT rc, IntPtr data);

        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr hMon, ref MONITORINFOEX mi);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        /// <summary>Во сколько раз пиксели больше единиц WPF (масштаб Windows, например 1.25 → 0.8).</summary>
        public static double PxToDip
        {
            get
            {
                int px = GetSystemMetrics(0);
                return px > 0 ? SystemParameters.PrimaryScreenWidth / px : 1.0;
            }
        }

        public static List<DisplayInfo> All()
        {
            var list = new List<DisplayInfo>();
            try
            {
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr dc, ref RECT rc, IntPtr d) =>
                {
                    var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                    if (GetMonitorInfo(h, ref mi))
                    {
                        list.Add(new DisplayInfo
                        {
                            Handle = h,
                            Name = mi.szDevice ?? "",
                            Left = mi.rcMonitor.left,
                            Top = mi.rcMonitor.top,
                            Width = mi.rcMonitor.right - mi.rcMonitor.left,
                            Height = mi.rcMonitor.bottom - mi.rcMonitor.top,
                            Primary = (mi.dwFlags & 1) != 0
                        });
                    }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }

            list.Sort((a, b) => a.Left != b.Left ? a.Left.CompareTo(b.Left) : a.Top.CompareTo(b.Top));
            for (int i = 0; i < list.Count; i++) list[i].Number = i + 1;
            return list;
        }

        public static DisplayInfo Primary()
        {
            var all = All();
            foreach (var d in all) if (d.Primary) return d;
            if (all.Count > 0) return all[0];

            // перечислить не удалось — считаем, что экран один
            return new DisplayInfo
            {
                Name = "",
                Width = Math.Max(1, GetSystemMetrics(0)),
                Height = Math.Max(1, GetSystemMetrics(1)),
                Primary = true,
                Number = 1
            };
        }

        public static DisplayInfo ByName(string name)
        {
            foreach (var d in All()) if (d.Name == name) return d;
            return null;
        }

        /// <summary>Монитор, на котором находится активное окно (null, если активного окна нет).</summary>
        public static DisplayInfo Foreground()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return null;
                return ByHandle(MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST));
            }
            catch { return null; }
        }

        /// <summary>Монитор под курсором мыши.</summary>
        public static DisplayInfo Cursor()
        {
            try
            {
                POINT p;
                if (!GetCursorPos(out p)) return null;
                return ByHandle(MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST));
            }
            catch { return null; }
        }

        private static DisplayInfo ByHandle(IntPtr h)
        {
            if (h == IntPtr.Zero) return null;
            foreach (var d in All()) if (d.Handle == h) return d;
            return null;
        }
    }
}
