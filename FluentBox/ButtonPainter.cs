using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace FluentBox
{
	/// <summary>
	/// Paints dialog buttons like WinUI buttons: rounded, subtle fill and stroke,
	/// accent fill for the default (accept) button and for checked toggle buttons.
	/// Painted in the Paint event on top of the (flat) WinForms button.
	/// </summary>
	internal sealed class ButtonPainter
	{
		private static readonly ConditionalWeakTable<ButtonBase, ButtonPainter> g_cwt =
			new ConditionalWeakTable<ButtonBase, ButtonPainter>();

		private readonly ButtonBase m_btn;
		private Func<Image> m_fnImage = null;
		private string m_strGlyphOn = null, m_strGlyphOff = null;
		private bool m_bHot = false;
		private bool m_bPressed = false;

		private ButtonPainter(ButtonBase btn)
		{
			m_btn = btn;
			btn.Paint += OnPaint;
			btn.MouseEnter += delegate(object sender, EventArgs e) { m_bHot = true; m_btn.Invalidate(); };
			btn.MouseLeave += delegate(object sender, EventArgs e) { m_bHot = false; m_bPressed = false; m_btn.Invalidate(); };
			btn.MouseDown += delegate(object sender, MouseEventArgs e)
			{
				if (e.Button == MouseButtons.Left) { m_bPressed = true; m_btn.Invalidate(); }
			};
			btn.MouseUp += delegate(object sender, MouseEventArgs e) { m_bPressed = false; m_btn.Invalidate(); };
			btn.GotFocus += delegate(object sender, EventArgs e) { m_btn.Invalidate(); };
			btn.LostFocus += delegate(object sender, EventArgs e) { m_btn.Invalidate(); };
			btn.EnabledChanged += delegate(object sender, EventArgs e) { m_btn.Invalidate(); };
		}

		public static void Attach(ButtonBase btn)
		{
			if (btn == null) return;
			ButtonPainter bp;
			if (g_cwt.TryGetValue(btn, out bp)) { btn.Invalidate(); return; }
			if (btn.FlatStyle == FlatStyle.System) btn.FlatStyle = FlatStyle.Flat; // System style has no Paint event
			g_cwt.Add(btn, new ButtonPainter(btn));
			btn.Invalidate();
		}

		/// <summary>Image shown instead of the button's own one (null result: use the own image).</summary>
		public static void SetImageProvider(ButtonBase btn, Func<Image> fn)
		{
			if (btn == null) return;
			Attach(btn);
			ButtonPainter bp;
			if (g_cwt.TryGetValue(btn, out bp)) { bp.m_fnImage = fn; btn.Invalidate(); }
		}

		/// <summary>Toggle button shown as an icon glyph (Segoe Fluent Icons) that depends on the checked state.</summary>
		public static void SetGlyphToggle(CheckBox cb, string strGlyphChecked, string strGlyphUnchecked)
		{
			if ((cb == null) || !Theme.HasIconFont) return;
			Attach(cb);
			ButtonPainter bp;
			if (g_cwt.TryGetValue(cb, out bp)) { bp.m_strGlyphOn = strGlyphChecked; bp.m_strGlyphOff = strGlyphUnchecked; cb.Invalidate(); }
		}

		private bool IsCheckedToggle()
		{
			CheckBox cb = (m_btn as CheckBox);
			return ((cb != null) && cb.Checked && (m_strGlyphOn == null));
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

		private bool IsAccent()
		{
			Button b = (m_btn as Button);
			if (b != null)
			{
				Form f = b.FindForm();
				return ((f != null) && (f.AcceptButton == b));
			}
			return false; // checked toggles get a light accent tint instead (see IsCheckedToggle)
		}

		private void OnPaint(object sender, PaintEventArgs e)
		{
			try { PaintButton(e); }
			catch (Exception ex) { Log.Error("ButtonPainter " + m_btn.Name, ex); }
		}

		private void PaintButton(PaintEventArgs e)
		{
			if (!DialogStyler.Enabled) return;

			Graphics g = e.Graphics;
			Palette p = Theme.P;
			float s = g.DpiX / 96.0f;
			Rectangle rc = m_btn.ClientRectangle;
			bool bEnabled = m_btn.Enabled;
			bool bAccent = IsAccent() && bEnabled;

			g.Clear(ParentBack(m_btn));

			Color clrFill, clrStroke, clrText;
			if (bAccent)
			{
				clrFill = (m_bPressed ? Palette.Blend(p.Accent, p.WindowBase, 0.2) : (m_bHot ? p.AccentHover : p.Accent));
				clrStroke = clrFill;
				clrText = p.AccentText;
			}
			else
			{
				clrFill = (m_bPressed ? p.SubtlePressed : (m_bHot ? p.ControlFillHover : p.ControlFill));
				clrStroke = p.ControlStroke;
				if (IsCheckedToggle() && bEnabled)
				{
					clrFill = Palette.Blend(clrFill, p.Accent, (p.IsDark ? 0.28 : 0.16));
					clrStroke = Palette.Blend(p.ControlStroke, p.Accent, 0.55);
				}
				clrText = (bEnabled ? (m_bPressed ? p.TextSecondary : p.Text) : p.TextDisabled);
			}
			if (!bEnabled) { clrFill = Palette.Blend(p.ControlFill, ParentBack(m_btn), 0.4); clrStroke = p.StrokeSubtle; }

			RectangleF rf = new RectangleF(rc.X + 0.5f, rc.Y + 0.5f, rc.Width - 1.0f, rc.Height - 1.0f);
			float r = 4.0f * s;
			Theme.FillRound(g, clrFill, rf, r);
			Theme.DrawRound(g, clrStroke, rf, r);

			if (!bAccent && bEnabled && !m_bPressed)
			{
				// WinUI "elevation": slightly darker bottom edge
				SmoothingMode sm = g.SmoothingMode;
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using (Pen pen = new Pen(Palette.Blend(clrStroke, (p.IsDark ? Color.Black : Color.FromArgb(120, 120, 120)), 0.25)))
				{
					g.DrawLine(pen, rf.X + r, rf.Bottom, rf.Right - r, rf.Bottom);
				}
				g.SmoothingMode = sm;
			}

			if (m_btn.Focused && bEnabled && !m_bHot)
			{
				// Keyboard focus visual
				RectangleF rFocus = RectangleF.Inflate(rf, -2.0f * s, -2.0f * s);
				Theme.DrawRound(g, (bAccent ? p.AccentText : p.Text), rFocus, Math.Max(1.0f, r - 2.0f * s));
			}

			// Content: image and / or text, centred as a group
			Image img = null;
			if (m_fnImage != null) { try { img = m_fnImage(); } catch (Exception) { } }
			if (img == null) img = m_btn.Image;
			if (img != null) img = (FluentIcons.GetForKeePassImage(img, img.Height, p.Text) ?? img);
			if ((img == null) && (m_btn.ImageList != null))
			{
				int i = m_btn.ImageIndex;
				if ((i < 0) && !string.IsNullOrEmpty(m_btn.ImageKey)) i = m_btn.ImageList.Images.IndexOfKey(m_btn.ImageKey);
				if ((i >= 0) && (i < m_btn.ImageList.Images.Count)) img = m_btn.ImageList.Images[i];
			}

			if (m_strGlyphOn != null)
			{
				CheckBox cbG = (CheckBox)m_btn;
				using (Font fI = Theme.IconFont(10.5f))
				{
					Theme.DrawIconGlyph(g, (cbG.Checked ? m_strGlyphOn : m_strGlyphOff), fI,
						(bEnabled ? p.Text : p.TextDisabled), rc);
				}
				return;
			}

			string strText = (m_btn.Text ?? string.Empty);
			TextFormatFlags tf = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
			if (!ShowKeyboardCues()) tf |= TextFormatFlags.HidePrefix;
			Size szText = ((strText.Length > 0) ? TextRenderer.MeasureText(g, strText, m_btn.Font, rc.Size, tf) : Size.Empty);
			Size szImg = ((img != null) ? img.Size : Size.Empty);
			int gap = (((img != null) && (strText.Length > 0)) ? (int)(6 * s) : 0);
			int wAll = szImg.Width + gap + szText.Width;
			int x = rc.X + Math.Max((int)(4 * s), (rc.Width - wAll) / 2);

			if (img != null)
			{
				Rectangle rImg = new Rectangle(x, rc.Y + (rc.Height - szImg.Height) / 2, szImg.Width, szImg.Height);
				if (bEnabled) g.DrawImage(img, rImg);
				else
				{
					using (ImageAttributes ia = new ImageAttributes())
					{
						ColorMatrix cm = new ColorMatrix();
						cm.Matrix33 = 0.38f;
						ia.SetColorMatrix(cm);
						g.DrawImage(img, rImg, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
					}
				}
				x += szImg.Width + gap;
			}

			if (strText.Length > 0)
			{
				Rectangle rText = new Rectangle(x, rc.Y, Math.Max(0, rc.Right - x - (int)(2 * s)), rc.Height);
				TextRenderer.DrawText(g, strText, m_btn.Font, rText, clrText, tf | TextFormatFlags.EndEllipsis);
			}
		}

		/// <summary>Whether mnemonic underlines should be shown (Alt pressed or system setting).</summary>
		public static bool ShowKeyboardCues()
		{
			return SystemInformation.MenuAccessKeysUnderlined || ((Control.ModifierKeys & Keys.Alt) != 0);
		}
	}
}
