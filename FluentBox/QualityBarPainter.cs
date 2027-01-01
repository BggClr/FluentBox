using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace FluentBox
{
	/// <summary>
	/// Replaces the painting of KeePass' password quality bar (KeePass.UI.QualityProgressBar):
	/// rounded track, Fluent status colours, ClearType text drawn directly on the screen.
	/// </summary>
	internal sealed class QualityBarPainter : NativeWindow
	{
		private static readonly ConditionalWeakTable<Control, QualityBarPainter> g_cwt =
			new ConditionalWeakTable<Control, QualityBarPainter>();

		private readonly Control m_c;
		private readonly PropertyInfo m_piMin, m_piMax, m_piValue, m_piText;

		private QualityBarPainter(Control c)
		{
			m_c = c;
			Type t = c.GetType();
			m_piMin = t.GetProperty("Minimum");
			m_piMax = t.GetProperty("Maximum");
			m_piValue = t.GetProperty("Value");
			m_piText = t.GetProperty("ProgressText");
			if (c.IsHandleCreated) AssignHandle(c.Handle);
			c.HandleCreated += delegate(object sender, EventArgs e) { ReleaseHandle(); AssignHandle(m_c.Handle); };
			c.HandleDestroyed += delegate(object sender, EventArgs e) { ReleaseHandle(); };
		}

		public static void Attach(Control c)
		{
			if (c == null) return;
			QualityBarPainter qp;
			if (!g_cwt.TryGetValue(c, out qp)) g_cwt.Add(c, new QualityBarPainter(c));
			c.Invalidate();
		}

		protected override void WndProc(ref Message m)
		{
			if ((m.Msg == Native.WM_ERASEBKGND) && DialogStyler.Enabled) { m.Result = new IntPtr(1); return; }
			if ((m.Msg == Native.WM_PAINT) && DialogStyler.Enabled && (m_piValue != null))
			{
				Native.PAINTSTRUCT ps;
				IntPtr hdc = Native.BeginPaint(m.HWnd, out ps);
				try
				{
					// Double buffered to avoid flicker while typing
					Rectangle rc = m_c.ClientRectangle;
					if ((rc.Width > 0) && (rc.Height > 0))
					{
						using (Graphics gScreen = Graphics.FromHdc(hdc))
						{
							using (BufferedGraphics bg = BufferedGraphicsManager.Current.Allocate(gScreen, rc))
							{
								Paint(bg.Graphics, rc);
								bg.Render(gScreen);
							}
						}
					}
				}
				catch (Exception) { }
				finally { Native.EndPaint(m.HWnd, ref ps); }
				m.Result = IntPtr.Zero;
				return;
			}
			base.WndProc(ref m);
		}

		private static Color ParentBack(Control c)
		{
			for (Control p = c.Parent; p != null; p = p.Parent)
			{
				if (p.BackColor.A == 255) return p.BackColor;
			}
			return Theme.P.WindowBase;
		}

		private static Color Lerp(Color a, Color b, double t)
		{
			t = Math.Max(0.0, Math.Min(1.0, t));
			return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
		}

		/// <summary>Fluent status colours: critical red → caution orange/yellow → success green.</summary>
		internal static Color QualityColor(double t, bool bDark)
		{
			Color c0 = (bDark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28));
			Color c1 = (bDark ? Color.FromArgb(252, 225, 0) : Color.FromArgb(157, 93, 0));
			Color c2 = (bDark ? Color.FromArgb(108, 203, 95) : Color.FromArgb(15, 123, 15));
			return ((t < 0.5) ? Lerp(c0, c1, t * 2.0) : Lerp(c1, c2, (t - 0.5) * 2.0));
		}

		private void Paint(Graphics g, Rectangle rc)
		{
			Palette p = Theme.P;
			float s = g.DpiX / 96.0f;
			int nMin = (int)m_piMin.GetValue(m_c, null);
			int nMax = (int)m_piMax.GetValue(m_c, null);
			int nVal = (int)m_piValue.GetValue(m_c, null);
			string strText = ((m_piText != null) ? (m_piText.GetValue(m_c, null) as string) : null);
			double t = ((nMax > nMin) ? (double)(nVal - nMin) / (nMax - nMin) : 0.0);
			t = Math.Max(0.0, Math.Min(1.0, t));
			bool bEnabled = m_c.Enabled;

			g.Clear(ParentBack(m_c));
			g.SmoothingMode = SmoothingMode.AntiAlias;

			RectangleF rTrack = new RectangleF(rc.X + 0.5f, rc.Y + 0.5f, rc.Width - 1.0f, rc.Height - 1.0f);
			float r = 4.0f * s;
			Theme.FillRound(g, p.ControlFill, rTrack, r);
			Theme.DrawRound(g, p.ControlStroke, rTrack, r);

			Color clrBar = QualityColor(t, p.IsDark);
			if (!bEnabled) clrBar = p.TextDisabled;

			// Thin WinUI progress line at the bottom, the text sits above it
			float hLine = Math.Max(3.0f, 3.0f * s);
			float wBar = (float)((rc.Width - 2.0f * r) * t);
			if (wBar > 0.5f)
			{
				RectangleF rBar = new RectangleF(rc.X + r, rc.Bottom - hLine - 2.0f * s, wBar, hLine);
				Theme.FillRound(g, clrBar, rBar, hLine / 2.0f);
			}

			if (!string.IsNullOrEmpty(strText))
			{
				Rectangle rText = new Rectangle(rc.X, rc.Y, rc.Width, rc.Height - (int)(hLine + 2.0f * s));
				TextRenderer.DrawText(g, strText, m_c.Font, rText, (bEnabled ? p.Text : p.TextDisabled),
					TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
					TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
			}
		}
	}
}
