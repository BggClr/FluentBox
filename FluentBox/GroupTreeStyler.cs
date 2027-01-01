using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace FluentBox
{
	/// <summary>
	/// Sidebar with groups, styled like WinUI's NavigationView:
	/// tall rows, rounded hover / selection fills, accent pill, chevrons.
	/// </summary>
	internal sealed class GroupTreeStyler : IDisposable
	{
		private readonly TreeView m_tv;
		private float m_s = 1.0f;
		private Font m_fIcons = null;
		private Font m_fText = null;
		private Font m_fTextBold = null;

		public GroupTreeStyler(TreeView tv)
		{
			m_tv = tv;
			m_s = Theme.Dpi(tv);

			m_tv.DrawNode += OnDrawNode;
			m_tv.MouseDown += OnMouseDown;
			m_tv.HandleCreated += OnHandleCreated;

			CreateFonts();
			Apply();
		}

		public void Dispose()
		{
			m_tv.DrawNode -= OnDrawNode;
			m_tv.MouseDown -= OnMouseDown;
			m_tv.HandleCreated -= OnHandleCreated;

			m_tv.DrawMode = TreeViewDrawMode.Normal;
			m_tv.ShowPlusMinus = true;
			m_tv.ShowRootLines = true;
			m_tv.FullRowSelect = false;
			m_tv.HotTracking = false;
			m_tv.ItemHeight = -1;
			m_tv.BackColor = SystemColors.Window;
			m_tv.ForeColor = SystemColors.WindowText;
			m_tv.BorderStyle = BorderStyle.Fixed3D;
			Native.SetControlTheme(m_tv, false, "Explorer", "Explorer");

			DisposeFonts();
		}

		private void CreateFonts()
		{
			DisposeFonts();
			m_fIcons = Theme.IconFont(7.0f);
			m_fText = Theme.UiFont(9.5f, FontStyle.Regular);
			m_fTextBold = Theme.UiFont(9.5f, FontStyle.Bold);
		}

		private void DisposeFonts()
		{
			if (m_fIcons != null) { m_fIcons.Dispose(); m_fIcons = null; }
			if (m_fText != null) { m_fText.Dispose(); m_fText = null; }
			if (m_fTextBold != null) { m_fTextBold.Dispose(); m_fTextBold = null; }
		}

		private void OnHandleCreated(object sender, EventArgs e)
		{
			Native.SetControlTheme(m_tv, Theme.IsDark, "DarkMode_Explorer", "Explorer");
		}

		/// <summary>Sets properties again; KeePass may reset some of them.</summary>
		public void Apply()
		{
			Palette p = Theme.P;
			if (m_tv.DrawMode != TreeViewDrawMode.OwnerDrawAll) m_tv.DrawMode = TreeViewDrawMode.OwnerDrawAll;
			if (m_tv.ShowLines) m_tv.ShowLines = false;
			if (m_tv.ShowPlusMinus) m_tv.ShowPlusMinus = false;
			if (m_tv.ShowRootLines) m_tv.ShowRootLines = false;
			if (!m_tv.FullRowSelect) m_tv.FullRowSelect = true;
			if (!m_tv.HotTracking) m_tv.HotTracking = true;
			if (m_tv.BorderStyle != BorderStyle.None) m_tv.BorderStyle = BorderStyle.None;

			int nH = (int)Math.Round(34 * m_s);
			if (m_tv.ItemHeight != nH) m_tv.ItemHeight = nH;
			int nIndent = (int)Math.Round(14 * m_s);
			if (m_tv.Indent != nIndent) m_tv.Indent = nIndent;

			if (m_tv.BackColor != p.WindowBase) m_tv.BackColor = p.WindowBase;
			if (m_tv.ForeColor != p.Text) m_tv.ForeColor = p.Text;
		}

		public void OnThemeChanged()
		{
			Apply();
			Native.SetControlTheme(m_tv, Theme.IsDark, "DarkMode_Explorer", "Explorer");
			m_tv.Invalidate();
		}

		private Rectangle GetChevronRect(TreeNode tn, Rectangle rRow)
		{
			int x = (int)(8 * m_s) + tn.Level * m_tv.Indent;
			int w = (int)(18 * m_s);
			return new Rectangle(x, rRow.Y, w, rRow.Height);
		}

		private void OnMouseDown(object sender, MouseEventArgs e)
		{
			if (e.Button != MouseButtons.Left) return;
			TreeViewHitTestInfo hti = m_tv.HitTest(e.Location);
			TreeNode tn = hti.Node;
			if ((tn == null) || (tn.Nodes.Count == 0)) return;

			Rectangle rRow = new Rectangle(0, tn.Bounds.Y, m_tv.ClientSize.Width, tn.Bounds.Height);
			Rectangle rChev = GetChevronRect(tn, rRow);
			rChev.Inflate((int)(4 * m_s), 0);
			if (rChev.Contains(e.Location))
			{
				if (tn.IsExpanded) tn.Collapse();
				else tn.Expand();
			}
		}

		private void OnDrawNode(object sender, DrawTreeNodeEventArgs e)
		{
			TreeNode tn = e.Node;
			if ((tn == null) || (e.Bounds.Height <= 0) || (e.Bounds.Width <= 0)) return;

			Graphics g = e.Graphics;
			Palette p = Theme.P;
			float s = m_s;

			Rectangle rRow = new Rectangle(0, e.Bounds.Y, m_tv.ClientSize.Width, e.Bounds.Height);
			using (SolidBrush brBg = new SolidBrush(p.WindowBase)) { g.FillRectangle(brBg, rRow); }

			bool bSel = ((e.State & TreeNodeStates.Selected) != 0) || (tn == m_tv.SelectedNode);
			bool bHot = ((e.State & TreeNodeStates.Hot) != 0);

			Rectangle rPill = new Rectangle(rRow.X + (int)(4 * s), rRow.Y + (int)(2 * s),
				rRow.Width - (int)(8 * s), rRow.Height - (int)(4 * s));

			if (bSel)
			{
				Theme.FillRound(g, (bHot ? p.SelectedHover : p.Selected), rPill, 4 * s);
				Theme.DrawSelectionPill(g, rPill, s);
			}
			else if (bHot)
				Theme.FillRound(g, p.SubtleHover, rPill, 4 * s);

			// Chevron
			Rectangle rChev = GetChevronRect(tn, rRow);
			if (tn.Nodes.Count > 0)
			{
				if (Theme.HasIconFont)
					Theme.DrawIconGlyph(g, (tn.IsExpanded ? Glyph.ChevronDown : Glyph.ChevronRight),
						m_fIcons, p.TextSecondary, rChev);
				else
					DrawChevronFallback(g, rChev, tn.IsExpanded, p.TextSecondary);
			}

			// Icon
			int xIcon = rChev.Right + (int)(2 * s);
			int dIcon = (int)(16 * s);
			ImageList il = m_tv.ImageList;
			int iImg = tn.ImageIndex;
			if (bSel && (tn.SelectedImageIndex >= 0)) iImg = tn.SelectedImageIndex;
			if ((il != null) && (iImg >= 0) && (iImg < il.Images.Count))
			{
				Rectangle rIcon = new Rectangle(xIcon, rRow.Y + (rRow.Height - dIcon) / 2, dIcon, dIcon);
				InterpolationMode im = g.InterpolationMode;
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				Image imgF = FluentIcons.GetStandard(iImg, dIcon, p.Text); // null: custom icon or Fluent icons off
				g.DrawImage((imgF ?? il.Images[iImg]), rIcon);
				g.InterpolationMode = im;
			}

			// Text
			int xText = xIcon + dIcon + (int)(10 * s);
			Rectangle rText = new Rectangle(xText, rRow.Y, Math.Max(0, rPill.Right - xText - (int)(6 * s)), rRow.Height);

			Font f = (tn.NodeFont ?? (tn.Level == 0 ? m_fTextBold : m_fText));
			Color clrText = p.Text;
			if (!tn.ForeColor.IsEmpty && (tn.ForeColor != SystemColors.WindowText) &&
				(tn.ForeColor != SystemColors.ControlText) && (tn.ForeColor != m_tv.ForeColor))
				clrText = tn.ForeColor;
			if ((tn.NodeFont != null) && tn.NodeFont.Strikeout) clrText = p.TextTertiary;

			TextRenderer.DrawText(g, tn.Text, f, rText, clrText,
				TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
				TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
		}

		private static void DrawChevronFallback(Graphics g, Rectangle r, bool bExpanded, Color clr)
		{
			float cx = r.X + r.Width / 2.0f, cy = r.Y + r.Height / 2.0f, d = 3.0f;
			SmoothingMode sm = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using (Pen pen = new Pen(clr, 1.2f))
			{
				if (bExpanded)
					g.DrawLines(pen, new PointF[] { new PointF(cx - d, cy - d / 2), new PointF(cx, cy + d / 2), new PointF(cx + d, cy - d / 2) });
				else
					g.DrawLines(pen, new PointF[] { new PointF(cx - d / 2, cy - d), new PointF(cx + d / 2, cy), new PointF(cx - d / 2, cy + d) });
			}
			g.SmoothingMode = sm;
		}
	}
}
