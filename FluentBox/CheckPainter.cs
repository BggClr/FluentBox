using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using CheckBoxState = System.Windows.Forms.VisualStyles.CheckBoxState;
using RadioButtonState = System.Windows.Forms.VisualStyles.RadioButtonState;

namespace FluentBox
{
	/// <summary>
	/// WinUI check boxes and radio buttons: the native glyph is painted over
	/// (same place and size, so text and layout stay as they are).
	/// </summary>
	internal sealed class CheckPainter
	{
		private static readonly ConditionalWeakTable<ButtonBase, CheckPainter> g_cwt =
			new ConditionalWeakTable<ButtonBase, CheckPainter>();

		private readonly ButtonBase m_c;
		private bool m_bHot = false, m_bPressed = false;

		public static void Attach(ButtonBase c)
		{
			if (c == null) return;
			CheckPainter cp;
			if (g_cwt.TryGetValue(c, out cp)) { c.Invalidate(); return; }
			g_cwt.Add(c, new CheckPainter(c));
			c.Invalidate();
		}

		private CheckPainter(ButtonBase c)
		{
			m_c = c;
			c.Paint += OnPaint;
			c.MouseEnter += delegate(object sender, EventArgs e) { m_bHot = true; m_c.Invalidate(); };
			c.MouseLeave += delegate(object sender, EventArgs e) { m_bHot = false; m_bPressed = false; m_c.Invalidate(); };
			c.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { m_bPressed = true; m_c.Invalidate(); } };
			c.MouseUp += delegate(object sender, MouseEventArgs e) { m_bPressed = false; m_c.Invalidate(); };
			c.EnabledChanged += delegate(object sender, EventArgs e) { m_c.Invalidate(); };
			CheckBox cb = (c as CheckBox);
			if (cb != null) cb.CheckStateChanged += delegate(object sender, EventArgs e) { m_c.Invalidate(); };
			RadioButton rb = (c as RadioButton);
			if (rb != null) rb.CheckedChanged += delegate(object sender, EventArgs e) { m_c.Invalidate(); };
		}

		private static Color BackOf(Control c)
		{
			for (Control p = c; p != null; p = p.Parent)
			{
				if ((p != c) && (p is GroupBox)) return Theme.P.Card; // group boxes are painted as cards
				if (p.BackColor.A == 255) return p.BackColor;
			}
			return Theme.P.WindowBase;
		}

		private ContentAlignment CheckAlign
		{
			get
			{
				CheckBox cb = (m_c as CheckBox);
				if (cb != null) return cb.CheckAlign;
				RadioButton rb = (m_c as RadioButton);
				return ((rb != null) ? rb.CheckAlign : ContentAlignment.MiddleLeft);
			}
		}

		private void OnPaint(object sender, PaintEventArgs e)
		{
			if (!DialogStyler.Enabled) return;
			try { PaintGlyph(e.Graphics); }
			catch (Exception ex) { Log.Error("CheckPainter " + m_c.Name, ex); }
		}

		private void PaintGlyph(Graphics g)
		{
			ContentAlignment ca = CheckAlign;
			bool bLeft = ((ca == ContentAlignment.MiddleLeft) || (ca == ContentAlignment.TopLeft) || (ca == ContentAlignment.BottomLeft));
			if (!bLeft || (m_c.RightToLeft == RightToLeft.Yes)) return; // unusual layouts keep the native glyph

			bool bRadio = (m_c is RadioButton);
			Size sz = (bRadio ? RadioButtonRenderer.GetGlyphSize(g, RadioButtonState.UncheckedNormal) :
				CheckBoxRenderer.GetGlyphSize(g, CheckBoxState.UncheckedNormal));
			int y;
			if (ca == ContentAlignment.TopLeft) y = m_c.Padding.Top;
			else if (ca == ContentAlignment.BottomLeft) y = m_c.Height - m_c.Padding.Bottom - sz.Height;
			else y = (m_c.Height - sz.Height) / 2;
			Rectangle rGlyph = new Rectangle(m_c.Padding.Left, y, sz.Width, sz.Height);

			Palette p = Theme.P;
			float s = g.DpiX / 96.0f;
			bool bEnabled = m_c.Enabled;
			CheckState cs = CheckState.Unchecked;
			CheckBox cb = (m_c as CheckBox);
			if (cb != null) cs = cb.CheckState;
			else if (((RadioButton)m_c).Checked) cs = CheckState.Checked;
			bool bOn = (cs != CheckState.Unchecked);

			// Erase the native glyph (1 px margin for its antialiasing)
			using (SolidBrush br = new SolidBrush(BackOf(m_c))) { g.FillRectangle(br, Rectangle.Inflate(rGlyph, 1, 1)); }

			g.SmoothingMode = SmoothingMode.AntiAlias;
			RectangleF rf = new RectangleF(rGlyph.X + 0.5f, rGlyph.Y + 0.5f, rGlyph.Width - 1.0f, rGlyph.Height - 1.0f);

			Color clrAccent = (m_bPressed ? Palette.Blend(p.Accent, p.WindowBase, 0.2) : (m_bHot ? p.AccentHover : p.Accent));
			Color clrOffFill = (m_bPressed ? p.SubtlePressed : (m_bHot ? p.SubtleHover : Palette.Blend(p.ControlFill, BackOf(m_c), 0.5)));
			Color clrOffStroke = (bEnabled ? Palette.Blend(p.TextSecondary, BackOf(m_c), 0.15) : p.TextDisabled);

			if (bRadio)
			{
				if (bOn && bEnabled)
				{
					using (SolidBrush br = new SolidBrush(clrAccent)) { g.FillEllipse(br, rf); }
					float dDot = rf.Width * (m_bPressed ? 0.35f : (m_bHot ? 0.5f : 0.43f));
					using (SolidBrush br = new SolidBrush(p.AccentText))
						g.FillEllipse(br, rf.X + (rf.Width - dDot) / 2.0f, rf.Y + (rf.Height - dDot) / 2.0f, dDot, dDot);
				}
				else
				{
					using (SolidBrush br = new SolidBrush(clrOffFill)) { g.FillEllipse(br, rf); }
					using (Pen pen = new Pen(clrOffStroke, Math.Max(1.0f, s))) { g.DrawEllipse(pen, RectangleF.Inflate(rf, -0.5f * s, -0.5f * s)); }
					if (bOn) // disabled and selected
					{
						float dDot = rf.Width * 0.43f;
						using (SolidBrush br = new SolidBrush(p.TextDisabled))
							g.FillEllipse(br, rf.X + (rf.Width - dDot) / 2.0f, rf.Y + (rf.Height - dDot) / 2.0f, dDot, dDot);
					}
				}
				return;
			}

			float r = 3.0f * s;
			if (bOn)
			{
				Color clrFill = (bEnabled ? clrAccent : p.TextDisabled);
				Theme.FillRound(g, clrFill, rf, r);
				Color clrMark = (bEnabled ? p.AccentText : BackOf(m_c));
				using (Pen pen = new Pen(clrMark, Math.Max(1.5f, 1.5f * s)))
				{
					pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
					float w = rf.Width, h = rf.Height;
					if (cs == CheckState.Indeterminate)
						g.DrawLine(pen, rf.X + w * 0.28f, rf.Y + h * 0.5f, rf.X + w * 0.72f, rf.Y + h * 0.5f);
					else
						g.DrawLines(pen, new PointF[] {
							new PointF(rf.X + w * 0.24f, rf.Y + h * 0.52f),
							new PointF(rf.X + w * 0.42f, rf.Y + h * 0.70f),
							new PointF(rf.X + w * 0.77f, rf.Y + h * 0.32f) });
				}
			}
			else
			{
				Theme.FillRound(g, clrOffFill, rf, r);
				Theme.DrawRound(g, clrOffStroke, rf, r);
			}
		}
	}
}
