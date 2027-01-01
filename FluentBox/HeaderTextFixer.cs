using System;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FluentBox
{
	/// <summary>
	/// The dark list view header theme keeps black text. The list view receives
	/// the header's NM_CUSTOMDRAW and sets the text colour here.
	/// </summary>
	internal sealed class HeaderTextFixer : NativeWindow
	{
		private const int WM_NOTIFY = 0x004E;
		private const int NM_CUSTOMDRAW = -12;
		private const int CDDS_PREPAINT = 0x00000001;
		private const int CDDS_ITEMPREPAINT = 0x00010001;
		private const int CDRF_NOTIFYITEMDRAW = 0x00000020;
		private const int CDRF_DODEFAULT = 0x00000000;

		[StructLayout(LayoutKind.Sequential)]
		private struct NMHDR { public IntPtr hwndFrom; public IntPtr idFrom; public int code; }

		[StructLayout(LayoutKind.Sequential)]
		private struct NMCUSTOMDRAW
		{
			public NMHDR hdr;
			public int dwDrawStage;
			public IntPtr hdc;
			public int left, top, right, bottom;
			public IntPtr dwItemSpec;
			public int uItemState;
			public IntPtr lItemlParam;
		}

		[DllImport("gdi32.dll")]
		private static extern int SetTextColor(IntPtr hdc, int crColor);

		private static readonly ConditionalWeakTable<ListView, HeaderTextFixer> g_cwt =
			new ConditionalWeakTable<ListView, HeaderTextFixer>();

		private readonly ListView m_lv;

		private HeaderTextFixer(ListView lv)
		{
			m_lv = lv;
			if (lv.IsHandleCreated) AssignHandle(lv.Handle);
			lv.HandleCreated += delegate(object sender, EventArgs e) { ReleaseHandle(); AssignHandle(m_lv.Handle); };
			lv.HandleDestroyed += delegate(object sender, EventArgs e) { ReleaseHandle(); };
		}

		public static void Attach(ListView lv)
		{
			if ((lv == null) || lv.OwnerDraw) return; // owner-drawn lists paint their own header
			HeaderTextFixer f;
			if (!g_cwt.TryGetValue(lv, out f)) g_cwt.Add(lv, new HeaderTextFixer(lv));
		}

		protected override void WndProc(ref Message m)
		{
			if ((m.Msg == WM_NOTIFY) && Theme.IsDark && DialogStyler.Enabled && (m.LParam != IntPtr.Zero))
			{
				NMHDR h = (NMHDR)Marshal.PtrToStructure(m.LParam, typeof(NMHDR));
				if ((h.code == NM_CUSTOMDRAW) && (h.hwndFrom == Native.GetListViewHeader(m_lv)))
				{
					NMCUSTOMDRAW cd = (NMCUSTOMDRAW)Marshal.PtrToStructure(m.LParam, typeof(NMCUSTOMDRAW));
					if (cd.dwDrawStage == CDDS_PREPAINT) { m.Result = new IntPtr(CDRF_NOTIFYITEMDRAW); return; }
					if (cd.dwDrawStage == CDDS_ITEMPREPAINT)
					{
						SetTextColor(cd.hdc, ColorTranslator.ToWin32(Theme.P.TextSecondary));
						m.Result = new IntPtr(CDRF_DODEFAULT);
						return;
					}
				}
			}
			base.WndProc(ref m);
		}
	}
}
