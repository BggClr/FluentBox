using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FluentBox
{
	/// <summary>
	/// WinUI TextBox frame for dialog text boxes: the native border (non-client area)
	/// is repainted as a rounded frame with a subtle stroke and an accent bottom line
	/// while the box has the keyboard focus.
	/// </summary>
	internal sealed class TextBoxFrame : NativeWindow
	{
		[StructLayout(LayoutKind.Sequential)]
		private struct POINT { public int X; public int Y; }

		[DllImport("user32.dll")]
		private static extern IntPtr GetWindowDC(IntPtr hWnd);
		[DllImport("user32.dll")]
		private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
		[DllImport("user32.dll")]
		private static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);
		[DllImport("user32.dll")]
		private static extern bool GetClientRect(IntPtr hWnd, out Native.RECT r);

		private const uint RDW_INVALIDATE = 0x0001;
		private const uint RDW_FRAME = 0x0400;
		private const uint RDW_UPDATENOW = 0x0100;

		private static readonly ConditionalWeakTable<TextBoxBase, TextBoxFrame> g_cwt =
			new ConditionalWeakTable<TextBoxBase, TextBoxFrame>();

		private readonly TextBoxBase m_tb;
		private bool m_bHot = false;

		private TextBoxFrame(TextBoxBase tb)
		{
			m_tb = tb;
			if (tb.IsHandleCreated) AssignHandle(tb.Handle);
			tb.HandleCreated += delegate(object sender, EventArgs e) { ReleaseHandle(); AssignHandle(m_tb.Handle); };
			tb.HandleDestroyed += delegate(object sender, EventArgs e) { ReleaseHandle(); };
			tb.GotFocus += delegate(object sender, EventArgs e) { Redraw(); };
			tb.LostFocus += delegate(object sender, EventArgs e) { Redraw(); };
			tb.MouseEnter += delegate(object sender, EventArgs e) { m_bHot = true; Redraw(); };
			tb.MouseLeave += delegate(object sender, EventArgs e) { m_bHot = false; Redraw(); };
			tb.EnabledChanged += delegate(object sender, EventArgs e) { Redraw(); };
			tb.BackColorChanged += delegate(object sender, EventArgs e) { Redraw(); };
		}

		public static void Attach(TextBoxBase tb)
		{
			if ((tb == null) || (tb.BorderStyle == BorderStyle.None)) return;
			TextBoxFrame f;
			if (!g_cwt.TryGetValue(tb, out f)) g_cwt.Add(tb, new TextBoxFrame(tb));
			else f.Redraw();
		}

		private void Redraw()
		{
			if (m_tb.IsHandleCreated)
				Native.RedrawWindow(m_tb.Handle, IntPtr.Zero, IntPtr.Zero, RDW_INVALIDATE | RDW_FRAME | RDW_UPDATENOW);
		}

		protected override void WndProc(ref Message m)
		{
			base.WndProc(ref m);
			if ((m.Msg == Native.WM_NCPAINT) || (m.Msg == Native.WM_THEMECHANGED))
			{
				if (DialogStyler.Enabled) { try { PaintFrame(); } catch (Exception) { } }
			}
		}

		private static Color ParentBack(Control c)
		{
			for (Control p = c.Parent; p != null; p = p.Parent)
			{
				if (p is GroupBox) return Theme.P.Card; // group boxes are painted as cards
				if (p.BackColor.A == 255) return p.BackColor;
			}
			return Theme.P.WindowBase;
		}

		private void PaintFrame()
		{
			IntPtr h = m_tb.Handle;
			Native.RECT rw;
			if (!Native.GetWindowRect(h, out rw)) return;
			int w = rw.Right - rw.Left, ht = rw.Bottom - rw.Top;
			if ((w <= 4) || (ht <= 4)) return;

			POINT pt = new POINT();
			ClientToScreen(h, ref pt);
			int b = pt.X - rw.Left; // border width (left); top is the same
			if ((b <= 0) || (b > 4)) return;

			IntPtr hdc = GetWindowDC(h);
			if (hdc == IntPtr.Zero) return;
			try
			{
				using (Graphics g = Graphics.FromHdc(hdc))
				{
					Palette p = Theme.P;
					float s = g.DpiX / 96.0f;
					Rectangle rc = new Rectangle(0, 0, w, ht);

					// Only the border band: not the client area or the scroll bars
					using (Region rg = new Region(rc))
					{
						rg.Exclude(Rectangle.Inflate(rc, -b, -b));
						g.Clip = rg;

						bool bFocused = m_tb.Focused;
						bool bEnabled = m_tb.Enabled;
						Color clrFill = m_tb.BackColor;
						float r = Math.Min(4.0f * s, ht / 2.0f);

						using (SolidBrush br = new SolidBrush(ParentBack(m_tb))) { g.FillRectangle(br, rc); }
						g.SmoothingMode = SmoothingMode.AntiAlias;
						RectangleF rf = new RectangleF(0.5f, 0.5f, w - 1.0f, ht - 1.0f);
						Theme.FillRound(g, clrFill, rf, r);

						Color clrStroke = (!bEnabled ? p.StrokeSubtle : ((m_bHot && !bFocused) ?
							Palette.Blend(p.ControlStroke, p.Text, 0.15) : p.ControlStroke));
						Theme.DrawRound(g, clrStroke, rf, r);

						g.SmoothingMode = SmoothingMode.None;
						if (bFocused && bEnabled)
						{
							using (SolidBrush br = new SolidBrush(p.Accent))
								g.FillRectangle(br, new RectangleF(r / 2.0f, ht - Math.Min(b, 2.0f), w - r, Math.Min(b, 2.0f)));
						}
						else if (bEnabled)
						{
							// WinUI: the bottom edge of an idle text box is a bit stronger
							using (Pen pen = new Pen(Palette.Blend(p.ControlStroke, (p.IsDark ? p.Text : Color.Black), 0.25)))
								g.DrawLine(pen, r, ht - 1, w - 1 - r, ht - 1);
						}
					}
				}
			}
			finally { ReleaseDC(h, hdc); }
		}
	}
}
