using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using KeePass;
using KeePass.App.Configuration;
using KeePass.UI;
using KeePassLib;

namespace FluentBox
{
	/// <summary>
	/// Entry list in the WinUI ListView style. With two-line rows the first column
	/// shows title and user name, like the entry list in Strongbox.
	/// </summary>
	internal sealed class EntryListStyler : IDisposable
	{
		private readonly ListView m_lv;
		private float m_s = 1.0f;

		private ImageList m_ilSpacer = null;
		private ImageList m_ilIcons = null; // list assigned by KeePass
		private bool m_bTwoLine = true;
		private bool m_bTwoLineEff = true; // two-line only if there is something to show below the title
		private AceColumnType? m_otSubtitle = AceColumnType.UserName;

		private Font m_fTitle = null;
		private Font m_fTitleStrike = null;
		private Font m_fSub = null;
		private Font m_fCell = null;
		private Font m_fHeader = null;

		private int m_iHot = -1;
		private EmptyAreaPainter m_painter = null;

		public EntryListStyler(ListView lv, bool bTwoLine)
		{
			m_lv = lv;
			m_s = Theme.Dpi(lv);
			m_bTwoLine = bTwoLine;

			CreateFonts();

			m_lv.DrawColumnHeader += OnDrawColumnHeader;
			m_lv.DrawItem += OnDrawItem;
			m_lv.DrawSubItem += OnDrawSubItem;
			m_lv.MouseMove += OnMouseMove;
			m_lv.MouseLeave += OnMouseLeave;
			m_lv.ItemSelectionChanged += OnItemSelectionChanged;
			m_lv.HandleCreated += OnHandleCreated;
			m_painter = new EmptyAreaPainter(this);

			Apply();
			ApplyNativeTheme();
		}

		public void Dispose()
		{
			m_lv.DrawColumnHeader -= OnDrawColumnHeader;
			m_lv.DrawItem -= OnDrawItem;
			m_lv.DrawSubItem -= OnDrawSubItem;
			m_lv.MouseMove -= OnMouseMove;
			m_lv.MouseLeave -= OnMouseLeave;
			m_lv.ItemSelectionChanged -= OnItemSelectionChanged;
			m_lv.HandleCreated -= OnHandleCreated;
			if (m_painter != null) { m_painter.Detach(); m_painter = null; }

			m_lv.OwnerDraw = false;
			if ((m_ilIcons != null) && (m_lv.SmallImageList == m_ilSpacer))
				m_lv.SmallImageList = m_ilIcons;
			m_lv.BackColor = SystemColors.Window;
			m_lv.ForeColor = SystemColors.WindowText;
			m_lv.BorderStyle = BorderStyle.Fixed3D;
			Native.SetControlTheme(m_lv, false, "Explorer", "Explorer");
			Native.SetHwndTheme(Native.GetListViewHeader(m_lv), false, "Explorer", "Explorer");

			if (m_ilSpacer != null) { m_ilSpacer.Dispose(); m_ilSpacer = null; }
			DisposeFonts();
		}

		/// <summary>The entry icons KeePass assigned to the list.</summary>
		public ImageList Icons
		{
			get { return m_ilIcons; }
		}

		public bool TwoLine
		{
			get { return m_bTwoLine; }
			set
			{
				if (m_bTwoLine == value) return;
				m_bTwoLine = value;
				if (m_ilSpacer != null) { m_ilSpacer.Dispose(); m_ilSpacer = null; }
				Apply();
				m_lv.Invalidate();
			}
		}

		private void CreateFonts()
		{
			DisposeFonts();
			m_fTitle = Theme.UiFont(9.5f, FontStyle.Regular);
			m_fTitleStrike = Theme.UiFont(9.5f, FontStyle.Strikeout);
			m_fSub = Theme.UiFont(8.5f, FontStyle.Regular);
			m_fCell = Theme.UiFont(9.0f, FontStyle.Regular);
			m_fHeader = Theme.UiFont(8.5f, FontStyle.Regular);
		}

		private void DisposeFonts()
		{
			if (m_fTitle != null) { m_fTitle.Dispose(); m_fTitle = null; }
			if (m_fTitleStrike != null) { m_fTitleStrike.Dispose(); m_fTitleStrike = null; }
			if (m_fSub != null) { m_fSub.Dispose(); m_fSub = null; }
			if (m_fCell != null) { m_fCell.Dispose(); m_fCell = null; }
			if (m_fHeader != null) { m_fHeader.Dispose(); m_fHeader = null; }
		}

		private int RowHeight
		{
			get { return (int)Math.Round((m_bTwoLineEff ? 48 : 34) * m_s); }
		}

		private void OnHandleCreated(object sender, EventArgs e)
		{
			ApplyNativeTheme();
		}

		private void ApplyNativeTheme()
		{
			bool bDark = Theme.IsDark;
			Native.SetControlTheme(m_lv, bDark, "DarkMode_Explorer", "Explorer");
			Native.SetHwndTheme(Native.GetListViewHeader(m_lv), bDark, "DarkMode_ItemsView", "ItemsView");
		}

		/// <summary>Called on idle; KeePass re-assigns image lists and colours on some updates.</summary>
		public void Apply()
		{
			Palette p = Theme.P;

			if (!m_lv.OwnerDraw) m_lv.OwnerDraw = true;
			if (m_lv.GridLines) m_lv.GridLines = false;
			if (!m_lv.FullRowSelect) m_lv.FullRowSelect = true;
			if (m_lv.BorderStyle != BorderStyle.None) m_lv.BorderStyle = BorderStyle.None;
			if (m_lv.BackColor != p.Layer) m_lv.BackColor = p.Layer;
			if (m_lv.ForeColor != p.Text) m_lv.ForeColor = p.Text;

			// No second line if user name and URL already have their own columns
			m_otSubtitle = GetSubtitleColumn();
			bool bEff = (m_bTwoLine && m_otSubtitle.HasValue);
			if (bEff != m_bTwoLineEff) { m_bTwoLineEff = bEff; m_lv.Invalidate(); }

			// Row height is controlled by the height of the small image list.
			// The icons KeePass assigns are kept and drawn by us.
			ImageList ilCur = m_lv.SmallImageList;
			if ((ilCur != null) && (ilCur != m_ilSpacer)) m_ilIcons = ilCur;

			// ListViewItem.ImageIndex is clamped to the image count of the assigned list,
			// so the spacer list must have as many (empty) images as the icon list.
			int nIcons = ((m_ilIcons != null) ? m_ilIcons.Images.Count : 0);
			int nSpacer = Math.Max(1, nIcons);
			bool bNew = (m_ilSpacer == null) || (m_ilSpacer.Images.Count != nSpacer) ||
				(m_ilSpacer.ImageSize.Height != Math.Min(256, RowHeight));
			if (bNew)
			{
				ImageList ilOld = m_ilSpacer;
				ImageList il = new ImageList();
				il.ColorDepth = ColorDepth.Depth32Bit;
				il.ImageSize = new Size(1, Math.Min(256, RowHeight));
				// ImageList reads the images lazily, so the bitmap must stay alive
				Bitmap bmp = new Bitmap(1, il.ImageSize.Height);
				Image[] v = new Image[nSpacer];
				for (int i = 0; i < nSpacer; ++i) v[i] = bmp;
				il.Images.AddRange(v);
				IntPtr hForce = il.Handle; // create the native list now
				bmp.Dispose();
				m_ilSpacer = il;
				m_lv.SmallImageList = il;
				if (ilOld != null) ilOld.Dispose();
			}
			else if (ilCur != m_ilSpacer) m_lv.SmallImageList = m_ilSpacer;
		}

		public void OnThemeChanged()
		{
			Apply();
			ApplyNativeTheme();
			m_lv.Invalidate();
		}

		private void OnMouseMove(object sender, MouseEventArgs e)
		{
			ListViewItem lvi = m_lv.GetItemAt(5, e.Y);
			int i = ((lvi != null) ? lvi.Index : -1);
			if (i == m_iHot) return;

			InvalidateItem(m_iHot);
			m_iHot = i;
			InvalidateItem(m_iHot);
		}

		private void OnMouseLeave(object sender, EventArgs e)
		{
			InvalidateItem(m_iHot);
			m_iHot = -1;
		}

		private void InvalidateItem(int i)
		{
			if ((i < 0) || (i >= m_lv.Items.Count)) return;
			try { InvalidateRow(m_lv.Items[i]); }
			catch (Exception) { }
		}

		/// <summary>The pill spans the whole width, the list view only repaints up to
		/// its last column: invalidate the complete row.</summary>
		private void InvalidateRow(ListViewItem lvi)
		{
			if ((lvi == null) || (lvi.ListView != m_lv)) return;
			Rectangle r = lvi.Bounds;
			m_lv.Invalidate(new Rectangle(0, r.Y, Math.Max(m_lv.ClientSize.Width, r.Right), r.Height));
		}

		private void OnItemSelectionChanged(object sender, ListViewItemSelectionChangedEventArgs e)
		{
			try { InvalidateRow(e.Item); }
			catch (Exception) { }
		}

		private void OnDrawColumnHeader(object sender, DrawListViewColumnHeaderEventArgs e)
		{
			Palette p = Theme.P;
			Graphics g = e.Graphics;
			Rectangle r = e.Bounds;

			using (SolidBrush br = new SolidBrush(p.Layer)) { g.FillRectangle(br, r); }
			using (Pen pen = new Pen(p.StrokeSubtle))
			{
				g.DrawLine(pen, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);
				if (e.ColumnIndex > 0)
					g.DrawLine(pen, r.Left, r.Top + (int)(6 * m_s), r.Left, r.Bottom - (int)(6 * m_s));
			}

			int pad = (int)(12 * m_s);
			if (e.ColumnIndex == 0) pad = (int)((14 + (m_bTwoLineEff ? 30 : 24) + 10) * m_s);
			Rectangle rText = new Rectangle(r.X + pad, r.Y, Math.Max(0, r.Width - pad - (int)(6 * m_s)), r.Height);
			TextFormatFlags tf = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
				TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
			if (e.Header.TextAlign == HorizontalAlignment.Right) tf |= TextFormatFlags.Right;
			else if (e.Header.TextAlign == HorizontalAlignment.Center) tf |= TextFormatFlags.HorizontalCenter;

			TextRenderer.DrawText(g, e.Header.Text, m_fHeader, rText, p.TextSecondary, tf);
		}

		private static PwEntry GetEntry(ListViewItem lvi)
		{
			PwListItem pli = (lvi.Tag as PwListItem);
			return ((pli != null) ? pli.Entry : null);
		}

		private void OnDrawItem(object sender, DrawListViewItemEventArgs e)
		{
			if (m_lv.View != View.Details) { e.DrawDefault = true; return; }
			// The themed list view paints its own selection after this event,
			// so the row background is painted per sub-item (see PaintRowBackground).
		}

		private void PaintRowBackground(Graphics g, ListViewItem lvi, Rectangle rClip)
		{
			Palette p = Theme.P;
			Rectangle r = lvi.Bounds;
			r = new Rectangle(0, r.Y, Math.Max(m_lv.ClientSize.Width, r.Right), r.Height);

			GraphicsState gs = g.Save();
			g.SetClip(rClip);

			using (SolidBrush brBg = new SolidBrush(p.Layer)) { g.FillRectangle(brBg, r); }

			PwEntry pe = GetEntry(lvi);
			bool bSel = lvi.Selected;
			bool bHot = (lvi.Index == m_iHot);

			Rectangle rPill = new Rectangle(r.X + (int)(4 * m_s), r.Y + (int)(2 * m_s),
				Math.Min(r.Width, m_lv.ClientSize.Width) - (int)(8 * m_s), r.Height - (int)(4 * m_s));

			// User-defined entry background colour: tint
			if ((pe != null) && !pe.BackgroundColor.IsEmpty)
			{
				Color clrTint = Palette.Blend(p.Layer, pe.BackgroundColor, p.IsDark ? 0.28 : 0.45);
				Theme.FillRound(g, clrTint, rPill, 4 * m_s);
			}

			if (bSel)
			{
				Theme.FillRound(g, (bHot ? p.SelectedHover : p.Selected), rPill, 4 * m_s);
				Theme.DrawSelectionPill(g, rPill, m_s);
			}
			else if (bHot)
				Theme.FillRound(g, p.SubtleHover, rPill, 4 * m_s);

			g.Restore(gs);
		}

		private void OnDrawSubItem(object sender, DrawListViewSubItemEventArgs e)
		{
			if (m_lv.View != View.Details) { e.DrawDefault = true; return; }
			if ((e.Header == null) || (e.Item == null)) return;

			Palette p = Theme.P;
			Graphics g = e.Graphics;
			PwEntry pe = GetEntry(e.Item);

			// e.Bounds of sub-item 0 may span the whole row
			Rectangle r = e.Bounds;
			if (e.ColumnIndex == 0) r = new Rectangle(r.X, r.Y, e.Header.Width, r.Height);

			Rectangle rClip = r;
			if (r.Right >= e.Item.Bounds.Right - 1) // last column: also the empty area on the right
				rClip = new Rectangle(r.X, r.Y, Math.Max(r.Width, m_lv.ClientSize.Width - r.X), r.Height);
			PaintRowBackground(g, e.Item, rClip);

			bool bStrike = ((e.Item.Font != null) && e.Item.Font.Strikeout);
			Color clrMain = p.Text;
			if ((pe != null) && !pe.ForegroundColor.IsEmpty)
				clrMain = Palette.Blend(pe.ForegroundColor, p.Text, p.IsDark ? 0.25 : 0.0);
			if (bStrike) clrMain = p.TextTertiary;

			TextFormatFlags tfBase = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
				TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
			if (e.Header.TextAlign == HorizontalAlignment.Right) tfBase |= TextFormatFlags.Right;

			string strText = ((e.SubItem != null) ? e.SubItem.Text : string.Empty);

			if (e.ColumnIndex != 0)
			{
				if ((strText.Length > 0) && (strText.Trim('*').Length == 0)) strText = new string('\u2022', Math.Min(strText.Length, 10));
				int pad = (int)(12 * m_s);
				Rectangle rText = new Rectangle(r.X + pad, r.Y, Math.Max(0, r.Width - pad - (int)(4 * m_s)), r.Height);
				TextRenderer.DrawText(g, strText, m_fCell, rText, (bStrike ? p.TextTertiary : p.TextSecondary), tfBase);
				return;
			}

			// ---- First column: icon + title (+ subtitle) ----
			int x = r.X + (int)(14 * m_s);
			int dIcon = (int)(16 * m_s);
			if (m_ilIcons != null) dIcon = Math.Min(m_ilIcons.ImageSize.Height, (int)(32 * m_s));

			int dTile = (int)((m_bTwoLineEff ? 30 : 24) * m_s);
			Rectangle rTile = new Rectangle(x, r.Y + (r.Height - dTile) / 2, dTile, dTile);
			if (m_bTwoLineEff)
				Theme.FillRound(g, (p.IsDark ? Color.FromArgb(55, 55, 55) : Color.FromArgb(236, 236, 236)), rTile, 6 * m_s);

			int iImg = e.Item.ImageIndex;
			if ((m_ilIcons != null) && (iImg >= 0) && (iImg < m_ilIcons.Images.Count))
			{
				Rectangle rIcon = new Rectangle(rTile.X + (dTile - dIcon) / 2, rTile.Y + (dTile - dIcon) / 2, dIcon, dIcon);
				Image imgF = FluentIcons.GetStandard(iImg, dIcon, p.Text); // null: custom icon or Fluent icons off
				g.DrawImage((imgF ?? m_ilIcons.Images[iImg]), rIcon);
			}

			int xText = rTile.Right + (int)(10 * m_s);
			int wText = Math.Max(0, r.Right - xText - (int)(8 * m_s));
			Font fTitle = (bStrike ? m_fTitleStrike : m_fTitle);

			if (!m_bTwoLineEff)
			{
				TextRenderer.DrawText(g, strText, fTitle, new Rectangle(xText, r.Y, wText, r.Height), clrMain, tfBase);
				return;
			}

			string strSub = GetSubtitle(pe, m_otSubtitle);
			int hTitle = TextRenderer.MeasureText(g, "Ag", fTitle, new Size(1000, 1000), TextFormatFlags.NoPadding).Height;
			int hSub = TextRenderer.MeasureText(g, "Ag", m_fSub, new Size(1000, 1000), TextFormatFlags.NoPadding).Height;
			int gap = (int)(1 * m_s);
			int hTotal = hTitle + (string.IsNullOrEmpty(strSub) ? 0 : (gap + hSub));
			int y = r.Y + (r.Height - hTotal) / 2;

			TextFormatFlags tf = (tfBase & ~TextFormatFlags.VerticalCenter) | TextFormatFlags.Top | TextFormatFlags.NoPadding;
			TextRenderer.DrawText(g, strText, fTitle, new Rectangle(xText, y, wText, hTitle), clrMain, tf);
			if (!string.IsNullOrEmpty(strSub))
				TextRenderer.DrawText(g, strSub, m_fSub, new Rectangle(xText, y + hTitle + gap, wText, hSub),
					p.TextTertiary, tf);
		}

		/// <summary>
		/// Paints the area below the last row after the list view has painted itself:
		/// the dark Explorer theme draws column divider lines there.
		/// </summary>
		private sealed class EmptyAreaPainter : NativeWindow
		{
			private readonly EntryListStyler m_o;

			public EmptyAreaPainter(EntryListStyler o)
			{
				m_o = o;
				if (o.m_lv.IsHandleCreated) AssignHandle(o.m_lv.Handle);
				o.m_lv.HandleCreated += OnHandleCreated;
				o.m_lv.HandleDestroyed += OnHandleDestroyed;
			}

			public void Detach()
			{
				m_o.m_lv.HandleCreated -= OnHandleCreated;
				m_o.m_lv.HandleDestroyed -= OnHandleDestroyed;
				ReleaseHandle();
			}

			private void OnHandleCreated(object sender, EventArgs e) { AssignHandle(m_o.m_lv.Handle); }
			private void OnHandleDestroyed(object sender, EventArgs e) { ReleaseHandle(); }

			protected override void WndProc(ref Message m)
			{
				base.WndProc(ref m);
				if (m.Msg == Native.WM_PAINT)
				{
					try { m_o.PaintEmptyArea(); }
					catch (Exception) { }
				}
			}
		}

		private void PaintEmptyArea()
		{
			if ((m_lv.View != View.Details) || !m_lv.IsHandleCreated) return;
			if (m_lv.ShowGroups && (m_lv.Groups.Count > 0)) return;

			int n = m_lv.Items.Count;
			int yTop;
			if (n > 0) yTop = m_lv.Items[n - 1].Bounds.Bottom;
			else
			{
				Native.RECT rH;
				IntPtr hHeader = Native.GetListViewHeader(m_lv);
				yTop = (((hHeader != IntPtr.Zero) && Native.GetWindowRect(hHeader, out rH)) ? (rH.Bottom - rH.Top) : 0);
			}

			Size sz = m_lv.ClientSize;
			if (yTop >= sz.Height) return;
			yTop = Math.Max(0, yTop);

			Palette p = Theme.P;
			using (Graphics g = Graphics.FromHwnd(m_lv.Handle))
			{
				Rectangle r = new Rectangle(0, yTop, sz.Width, sz.Height - yTop);
				using (SolidBrush br = new SolidBrush(p.Layer)) { g.FillRectangle(br, r); }

				if (n == 0)
					TextRenderer.DrawText(g, L.NoEntries, m_fTitle, new Rectangle(0, yTop + (int)(40 * m_s), sz.Width, (int)(30 * m_s)),
						p.TextTertiary, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
			}
		}

		/// <summary>
		/// What to show below the title: only data that has no column of its own
		/// (user name, otherwise URL). Null if both are already shown in columns.
		/// </summary>
		private static AceColumnType? GetSubtitleColumn()
		{
			if (!HasColumn(AceColumnType.UserName)) return AceColumnType.UserName;
			if (!HasColumn(AceColumnType.Url)) return AceColumnType.Url;
			return null;
		}

		private static string GetSubtitle(PwEntry pe, AceColumnType? ot)
		{
			if ((pe == null) || !ot.HasValue) return string.Empty;
			string strField = ((ot.Value == AceColumnType.Url) ? PwDefs.UrlField : PwDefs.UserNameField);
			return pe.Strings.ReadSafe(strField);
		}

		private static bool HasColumn(AceColumnType t)
		{
			try
			{
				foreach (AceColumn c in Program.Config.MainWindow.EntryListColumns)
				{
					if (c.Type == t) return true;
				}
			}
			catch (Exception) { }
			return false;
		}
	}
}
