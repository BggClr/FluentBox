using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FluentBox
{
	internal static class Native
	{
		public const int WM_PAINT = 0x000F;
		public const int WM_ERASEBKGND = 0x0014;
		public const int WM_NCPAINT = 0x0085;
		public const int WM_THEMECHANGED = 0x031A;
		public const int WM_SETTINGCHANGE = 0x001A;
		public const int LVM_GETHEADER = 0x101F;

		private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
		private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
		private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
		private const int DWMWA_BORDER_COLOR = 34;
		private const int DWMWA_CAPTION_COLOR = 35;
		private const int DWMWA_TEXT_COLOR = 36;

		[DllImport("dwmapi.dll")]
		private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

		[DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
		private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

		[DllImport("uxtheme.dll", EntryPoint = "#135")]
		private static extern int SetPreferredAppMode(int mode);

		[DllImport("uxtheme.dll", EntryPoint = "#133")]
		private static extern bool AllowDarkModeForWindow(IntPtr hWnd, bool allow);

		[DllImport("uxtheme.dll", EntryPoint = "#136")]
		private static extern void FlushMenuThemes();

		[DllImport("user32.dll")]
		public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

		[DllImport("user32.dll")]
		public static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprc, IntPtr hrgn, uint flags);

		[DllImport("user32.dll")]
		public static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT ps);

		[DllImport("user32.dll")]
		public static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT ps);

		[StructLayout(LayoutKind.Sequential)]
		public struct RECT
		{
			public int Left, Top, Right, Bottom;
		}

		[DllImport("user32.dll")]
		public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);

		[StructLayout(LayoutKind.Sequential)]
		public struct PAINTSTRUCT
		{
			public IntPtr hdc;
			public int fErase;
			public int left, top, right, bottom;
			public int fRestore;
			public int fIncUpdate;
			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
			public byte[] rgbReserved;
		}

		private static readonly bool g_bWin10 = IsWin10OrLater();
		private static readonly bool g_bWin11 = IsWin11OrLater();

		public static bool IsWindows11 { get { return g_bWin11; } }

		private static bool IsWin10OrLater()
		{
			try { return Environment.OSVersion.Version.Major >= 10 || GetBuild() >= 10240; }
			catch (Exception) { return false; }
		}

		private static bool IsWin11OrLater()
		{
			try { return GetBuild() >= 22000; }
			catch (Exception) { return false; }
		}

		private static int GetBuild()
		{
			using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
				"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion"))
			{
				if (k == null) return 0;
				object o = k.GetValue("CurrentBuildNumber");
				int n;
				if ((o != null) && int.TryParse(o.ToString(), out n)) return n;
			}
			return 0;
		}

		private static int ToColorRef(Color c)
		{
			return c.R | (c.G << 8) | (c.B << 16);
		}

		/// <summary>Dark/light title bar, caption colour and rounded corners (Windows 11).</summary>
		public static void StyleTitleBar(IntPtr hWnd, bool bDark, Color clrCaption, Color clrText, Color clrBorder)
		{
			if (hWnd == IntPtr.Zero || !g_bWin10) return;
			try
			{
				int v = (bDark ? 1 : 0);
				if (DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref v, 4) != 0)
					DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref v, 4);

				if (g_bWin11)
				{
					int c = ToColorRef(clrCaption);
					DwmSetWindowAttribute(hWnd, DWMWA_CAPTION_COLOR, ref c, 4);
					int t = ToColorRef(clrText);
					DwmSetWindowAttribute(hWnd, DWMWA_TEXT_COLOR, ref t, 4);
					int b = ToColorRef(clrBorder);
					DwmSetWindowAttribute(hWnd, DWMWA_BORDER_COLOR, ref b, 4);
					int r = 2; // DWMWCP_ROUND
					DwmSetWindowAttribute(hWnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref r, 4);
				}
			}
			catch (Exception) { }
		}

		public static void SetRoundedCorners(IntPtr hWnd, bool bSmall)
		{
			if (hWnd == IntPtr.Zero || !g_bWin11) return;
			try
			{
				int r = (bSmall ? 3 : 2);
				DwmSetWindowAttribute(hWnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref r, 4);
			}
			catch (Exception) { }
		}

		/// <summary>Switches process-wide dark mode for context menus and scroll bars.</summary>
		public static void SetAppDarkMode(bool bDark)
		{
			if (!g_bWin10) return;
			try
			{
				SetPreferredAppMode(bDark ? 2 : 3); // ForceDark : ForceLight
				FlushMenuThemes();
			}
			catch (Exception) { }
		}

		public static void SetControlTheme(Control c, bool bDark, string strDark, string strLight)
		{
			if (c == null || !c.IsHandleCreated || !g_bWin10) return;
			try
			{
				AllowDarkModeForWindow(c.Handle, bDark);
				SetWindowTheme(c.Handle, bDark ? strDark : strLight, null);
			}
			catch (Exception) { }
		}

		public static void SetHwndTheme(IntPtr h, bool bDark, string strDark, string strLight)
		{
			if (h == IntPtr.Zero || !g_bWin10) return;
			try
			{
				AllowDarkModeForWindow(h, bDark);
				SetWindowTheme(h, bDark ? strDark : strLight, null);
			}
			catch (Exception) { }
		}

		/// <summary>Windows 11 rounded corners for popup windows.</summary>
		public static void SetRoundCorners(IntPtr hWnd)
		{
			if ((hWnd == IntPtr.Zero) || !g_bWin10) return;
			try { int v = 2; DwmSetWindowAttribute(hWnd, 33, ref v, 4); } // DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND
			catch (Exception) { }
		}

		public static IntPtr GetListViewHeader(ListView lv)
		{
			if (lv == null || !lv.IsHandleCreated) return IntPtr.Zero;
			return SendMessage(lv.Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
		}

		public static void RedrawAll(Control c)
		{
			if (c == null || !c.IsHandleCreated) return;
			// RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN | RDW_UPDATENOW
			RedrawWindow(c.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0400 | 0x0080 | 0x0100);
		}
	}
}
