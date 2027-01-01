using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using KeePass.UI.ToolStripRendering;
using KeePassLib;

namespace FluentBox
{
	public sealed class FluentTsrFactory : TsrFactory
	{
		public static readonly PwUuid FactoryUuid = new PwUuid(new byte[] {
			0x46, 0x6C, 0x75, 0x65, 0x6E, 0x74, 0x42, 0x6F,
			0x78, 0x57, 0x69, 0x6E, 0x55, 0x49, 0x33, 0x01 });

		public override PwUuid Uuid { get { return FactoryUuid; } }

		public override string Name { get { return "FluentBox (WinUI 3)"; } }

		public override ToolStripRenderer CreateInstance()
		{
			return new FluentTsr();
		}
	}

	/// <summary>ToolStrip renderer for menus, toolbar, context menus and status bar.</summary>
	public sealed class FluentTsr : ToolStripProfessionalRenderer
	{
		private sealed class FluentColorTable : ProfessionalColorTable
		{
			private Palette P { get { return Theme.P; } }

			public override Color ToolStripGradientBegin { get { return P.WindowBase; } }
			public override Color ToolStripGradientMiddle { get { return P.WindowBase; } }
			public override Color ToolStripGradientEnd { get { return P.WindowBase; } }
			public override Color ToolStripBorder { get { return P.WindowBase; } }
			public override Color MenuStripGradientBegin { get { return P.WindowBase; } }
			public override Color MenuStripGradientEnd { get { return P.WindowBase; } }
			public override Color StatusStripGradientBegin { get { return P.WindowBase; } }
			public override Color StatusStripGradientEnd { get { return P.WindowBase; } }
			public override Color ToolStripDropDownBackground { get { return P.Flyout; } }
			public override Color ImageMarginGradientBegin { get { return P.Flyout; } }
			public override Color ImageMarginGradientMiddle { get { return P.Flyout; } }
			public override Color ImageMarginGradientEnd { get { return P.Flyout; } }
			public override Color MenuBorder { get { return P.StrokeSubtle; } }
			public override Color MenuItemBorder { get { return Color.Transparent; } }
			public override Color MenuItemSelected { get { return P.SubtleHover; } }
			public override Color SeparatorDark { get { return P.StrokeSubtle; } }
			public override Color SeparatorLight { get { return P.StrokeSubtle; } }
			public override Color GripDark { get { return P.TextTertiary; } }
			public override Color GripLight { get { return P.WindowBase; } }
			public override Color ToolStripContentPanelGradientBegin { get { return P.WindowBase; } }
			public override Color ToolStripContentPanelGradientEnd { get { return P.WindowBase; } }
			public override Color ToolStripPanelGradientBegin { get { return P.WindowBase; } }
			public override Color ToolStripPanelGradientEnd { get { return P.WindowBase; } }
			public override Color OverflowButtonGradientBegin { get { return P.WindowBase; } }
			public override Color OverflowButtonGradientMiddle { get { return P.WindowBase; } }
			public override Color OverflowButtonGradientEnd { get { return P.WindowBase; } }
		}

		public FluentTsr() : base(new FluentColorTable())
		{
			this.RoundedEdges = false;
		}

		private static float Scale(Graphics g)
		{
			if (g == null) return 1.0f;
			return Math.Max(1.0f, g.DpiX / 96.0f);
		}

		/// <summary>Icons and check marks in flyouts: moved away from the left edge (WinUI spacing).</summary>
		private static Rectangle FlyoutImageRect(ToolStripItem it, Rectangle r, float s)
		{
			if ((it == null) || !it.IsOnDropDown) return r;
			r.X += (int)Math.Round(5 * s);
			return r;
		}

		protected override void InitializeItem(ToolStripItem item)
		{
			base.InitializeItem(item);
			item.ForeColor = Theme.P.Text;
		}

		protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
		{
			Color clr = ((e.ToolStrip is ToolStripDropDown) ? Theme.P.Flyout : Theme.P.WindowBase);
			using (SolidBrush br = new SolidBrush(clr)) { e.Graphics.FillRectangle(br, e.AffectedBounds); }
		}

		protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
		{
			if (e.ToolStrip is ToolStripDropDown)
			{
				Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
				using (Pen pen = new Pen(Theme.P.IsDark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(215, 215, 215)))
				{
					e.Graphics.DrawRectangle(pen, r);
				}
			}
			else if (e.ToolStrip is StatusStrip)
			{
				using (Pen pen = new Pen(Theme.P.Stroke))
				{
					e.Graphics.DrawLine(pen, 0, 0, e.ToolStrip.Width, 0);
				}
			}
			// Toolbars and menu bar have no border in WinUI.
		}

		protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
		{
			// Flyouts have no separate image margin.
		}

		protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
		{
			ToolStripItem it = e.Item;
			float s = Scale(e.Graphics);
			Graphics g = e.Graphics;

			bool bTop = it.IsOnDropDown == false;
			bool bActive = (it.Selected || (bTop && it.Pressed));
			if (!bActive) return;

			Rectangle r;
			if (bTop) r = new Rectangle(1, 2, it.Width - 2, it.Height - 4);
			else r = new Rectangle((int)(4 * s), 1, it.Width - (int)(8 * s), it.Height - 2);

			Color clr;
			if (bTop) clr = (it.Pressed ? Theme.P.SubtlePressed : Theme.P.SubtleHover);
			else clr = (Theme.P.IsDark ? Color.FromArgb(56, 56, 56) : Color.FromArgb(235, 235, 235));
			if (!it.Enabled) clr = Palette.Blend((bTop ? Theme.P.WindowBase : Theme.P.Flyout), clr, 0.5);

			Theme.FillRound(g, clr, r, 4.0f * s);
		}

		protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
		{
			ToolStripButton btn = (e.Item as ToolStripButton);
			ToolStripItem it = e.Item;
			float s = Scale(e.Graphics);

			bool bChecked = ((btn != null) && btn.Checked);
			if (!it.Selected && !it.Pressed && !bChecked) return;

			Color clr = Theme.P.SubtleHover;
			if (it.Pressed) clr = Theme.P.SubtlePressed;
			else if (bChecked) clr = Theme.P.Selected;

			Rectangle r = new Rectangle(1, 1, it.Width - 2, it.Height - 2);
			Theme.FillRound(e.Graphics, clr, r, 4.0f * s);
		}

		protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
		{
			OnRenderButtonBackground(e);
		}

		protected override void OnRenderSplitButtonBackground(ToolStripItemRenderEventArgs e)
		{
			ToolStripSplitButton sb = (e.Item as ToolStripSplitButton);
			if (sb == null) { base.OnRenderSplitButtonBackground(e); return; }

			OnRenderButtonBackground(e);

			Rectangle rArrow = sb.DropDownButtonBounds;
			DrawArrow(new ToolStripArrowRenderEventArgs(e.Graphics, sb, rArrow,
				Theme.P.TextSecondary, ArrowDirection.Down));
		}

		protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
		{
			ToolStripItem it = e.Item;
			if (!it.Enabled) e.TextColor = Theme.P.TextDisabled;
			else if (it is ToolStripStatusLabel) e.TextColor = Theme.P.TextSecondary;
			else e.TextColor = Theme.P.Text;

			base.OnRenderItemText(e);
		}

		protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
		{
			e.ArrowColor = (e.Item.Enabled ? Theme.P.TextSecondary : Theme.P.TextDisabled);
			base.OnRenderArrow(e);
		}

		protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
		{
			Graphics g = e.Graphics;
			ToolStripItem it = e.Item;
			float s = Scale(e.Graphics);

			using (Pen pen = new Pen(Theme.P.StrokeSubtle))
			{
				if (e.Vertical)
				{
					int x = it.Width / 2;
					int m = (int)(6 * s);
					g.DrawLine(pen, x, m, x, it.Height - m);
				}
				else
				{
					int y = it.Height / 2;
					g.DrawLine(pen, (int)(4 * s), y, it.Width - (int)(4 * s), y);
				}
			}
		}

		protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
		{
			Graphics g = e.Graphics;
			float s = Scale(e.Graphics);
			Rectangle r = FlyoutImageRect(e.Item, e.ImageRectangle, s);
			if (r.Width <= 0) return;

			int d = (int)(16 * s);
			Rectangle rBox = new Rectangle(r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d);

			if (DrawMenuMark(g, e.Item, r, s)) return;

			// For items without an image, e.Image is the default check glyph: draw our own instead
			if ((e.Image != null) && (e.Item.Image != null))
			{
				// Checked item with image: subtle frame behind the image
				Theme.FillRound(g, Theme.P.Selected, Rectangle.Inflate(rBox, (int)(2 * s), (int)(2 * s)), 4 * s);
				g.DrawImage((FluentIcons.GetForKeePassImage(e.Item.Image, r.Height, Theme.P.Text) ?? e.Image), r);
				return;
			}

			Theme.FillRound(g, Theme.P.Accent, rBox, 4 * s);

			if (Theme.HasIconFont)
			{
				using (Font f = Theme.IconFont(8.0f))
				{
					Theme.DrawIconGlyph(g, Glyph.Checkmark, f, Theme.P.AccentText, rBox);
				}
			}
			else
			{
				SmoothingMode sm = g.SmoothingMode;
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using (Pen pen = new Pen(Theme.P.AccentText, 1.6f * s))
				{
					g.DrawLines(pen, new PointF[] {
						new PointF(rBox.X + d * 0.25f, rBox.Y + d * 0.52f),
						new PointF(rBox.X + d * 0.43f, rBox.Y + d * 0.70f),
						new PointF(rBox.X + d * 0.76f, rBox.Y + d * 0.32f) });
				}
				g.SmoothingMode = sm;
			}
		}

		protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
		{
			try { PaintItemImage(e); }
			catch (Exception ex) { Log.Error("FluentTsr.OnRenderItemImage", ex); }
		}

		private void PaintItemImage(ToolStripItemImageRenderEventArgs e)
		{
			if (e.Image == null) { base.OnRenderItemImage(e); return; }

			// KeePass built-in images (dialog and dynamic menus): the Fluent version.
			// e.Image of a disabled item is a grey copy made by WinForms, so look at the item's own image.
			Rectangle r = FlyoutImageRect(e.Item, e.ImageRectangle, Scale(e.Graphics));
			if (DrawMenuMark(e.Graphics, e.Item, r, Scale(e.Graphics))) return;
			Image img = (FluentIcons.GetForKeePassImage(e.Item.Image, r.Height, Theme.P.Text) ?? (e.Item.Enabled ? e.Image : (e.Item.Image ?? e.Image)));

			if (e.Item.Enabled) { e.Graphics.DrawImage(img, r); return; }

			// WinUI style for disabled items: the same icon, faded (instead of grey)
			using (System.Drawing.Imaging.ImageAttributes ia = new System.Drawing.Imaging.ImageAttributes())
			{
				System.Drawing.Imaging.ColorMatrix cm = new System.Drawing.Imaging.ColorMatrix();
				cm.Matrix33 = 0.38f;
				ia.SetColorMatrix(cm);
				e.Graphics.DrawImage(img, r, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
			}
		}

		/// <summary>
		/// KeePass shows "checked" / "selected" menu states as item images (MenuCheck, MenuRadio):
		/// WinUI draws a plain check mark or bullet in the text colour instead.
		/// </summary>
		private static bool DrawMenuMark(Graphics g, ToolStripItem it, Rectangle r, float s)
		{
			string strKey = FluentIcons.MatchKeePassImage(it.Image);
			if ((strKey != "res:MenuCheck") && (strKey != "res:MenuRadio")) return false;
			Color clr = (it.Enabled ? Theme.P.Text : Theme.P.TextDisabled);
			if (strKey == "res:MenuRadio")
			{
				float d = 6.0f * s;
				SmoothingMode sm = g.SmoothingMode;
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using (SolidBrush br = new SolidBrush(clr))
					g.FillEllipse(br, r.X + (r.Width - d) / 2.0f, r.Y + (r.Height - d) / 2.0f, d, d);
				g.SmoothingMode = sm;
				return true;
			}
			if (!Theme.HasIconFont) return false;
			using (Font f = Theme.IconFont(9.0f)) { Theme.DrawIconGlyph(g, Glyph.Checkmark, f, clr, r); }
			return true;
		}

		protected override void OnRenderGrip(ToolStripGripRenderEventArgs e)
		{
			// No grips in WinUI
		}

		protected override void OnRenderStatusStripSizingGrip(ToolStripRenderEventArgs e)
		{
			// Intentionally empty
		}

		protected override void OnRenderOverflowButtonBackground(ToolStripItemRenderEventArgs e)
		{
			OnRenderButtonBackground(e);
			Rectangle r = new Rectangle(0, 0, e.Item.Width, e.Item.Height);
			DrawArrow(new ToolStripArrowRenderEventArgs(e.Graphics, e.Item, r,
				Theme.P.TextSecondary, ArrowDirection.Down));
		}
	}
}
