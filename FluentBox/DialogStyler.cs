using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

using KeePass.UI;

namespace FluentBox
{
	/// <summary>
	/// Styles KeePass dialogs: title bar in both themes, controls in the dark theme.
	/// WinForms has no real dark mode, so colours are set control by control.
	/// </summary>
	internal static class DialogStyler
	{
		private sealed class Tag { }
		private static readonly ConditionalWeakTable<Control, Tag> g_cwtDone = new ConditionalWeakTable<Control, Tag>();

		public static bool Enabled = true;

		public static void Attach(Form f)
		{
			if ((f == null) || !Enabled) return;

			f.HandleCreated += OnFormHandleCreated;
			f.Load += OnFormLoad;
			f.Shown += OnFormShown;
			if (f.IsHandleCreated) StyleTitle(f);
		}

		private static void OnFormHandleCreated(object sender, EventArgs e)
		{
			StyleTitle(sender as Form);
		}

		private static void OnFormLoad(object sender, EventArgs e)
		{
			Form f = (sender as Form);
			if (f == null) return;
			ApplyTree(f);
		}

		private static void OnFormShown(object sender, EventArgs e)
		{
			Form f = (sender as Form);
			if (f == null) return;
			ApplyTree(f); // controls created in OnLoad of the form
			ApplyButtonIcons(f);
		}

		/// <summary>Fluent icons on dialog buttons (by field name), and the entry / group icon button.</summary>
		private static void ApplyButtonIcons(Form f)
		{
			if (!FluentIcons.Enabled) return;
			try
			{
				Type t = f.GetType();
				foreach (System.Reflection.FieldInfo fi in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic))
				{
					if (!typeof(ButtonBase).IsAssignableFrom(fi.FieldType)) continue;
					ButtonBase btn = (fi.GetValue(f) as ButtonBase);
					if (btn == null) continue;

					CheckBox cbHide = (btn as CheckBox);
					if ((cbHide != null) && (cbHide.Appearance == Appearance.Button) && fi.Name.StartsWith("m_cbHide"))
					{
						// "***" toggle: eye (checked = hidden, click to reveal) / crossed eye
						ButtonPainter.SetGlyphToggle(cbHide, Glyph.Eye, Glyph.EyeHide);
						continue;
					}
					if (btn.Image == null) continue;

					if (fi.Name == "m_btnIcon")
					{
						int nPxI = btn.Image.Height;
						System.Reflection.FieldInfo fiIcon = (t.GetField("m_pwEntryIcon", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) ??
							t.GetField("m_pwIconIndex", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic));
						System.Reflection.FieldInfo fiCustom = t.GetField("m_pwCustomIconID", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
						if (fiIcon == null) continue;
						Form fOwner = f;
						ButtonPainter.SetImageProvider(btn, delegate()
						{
							KeePassLib.PwUuid u = ((fiCustom != null) ? (fiCustom.GetValue(fOwner) as KeePassLib.PwUuid) : null);
							if ((u != null) && !u.Equals(KeePassLib.PwUuid.Zero)) return null; // custom icon: KeePass image
							return FluentIcons.GetStandard((int)fiIcon.GetValue(fOwner), nPxI, Theme.P.Text);
						});
						continue;
					}

					string strKey = "dlg:" + (fi.Name.StartsWith("m_") ? fi.Name.Substring(2) : fi.Name);
					if (!FluentIcons.Has(strKey)) continue;
					Image img = FluentIcons.Get(strKey, btn.Image.Height, Theme.P.Text);
					if (img != null) btn.Image = img;
				}
			}
			catch (Exception ex) { Log.Error("ApplyButtonIcons", ex); }
		}

		public static void StyleTitle(Form f)
		{
			if ((f == null) || !f.IsHandleCreated) return;
			Palette p = Theme.P;
			Native.StyleTitleBar(f.Handle, p.IsDark, p.WindowBase, p.Text, p.Stroke);
		}

		private static readonly ConditionalWeakTable<GroupBox, Tag> g_cwtGroup = new ConditionalWeakTable<GroupBox, Tag>();

		/// <summary>WinUI has no group frames: caption above a rounded card.</summary>
		private static void OnGroupBoxPaint(object sender, PaintEventArgs e)
		{
			GroupBox gb = (sender as GroupBox);
			if ((gb == null) || !Enabled) return;
			Palette p = Theme.P;
			Graphics g = e.Graphics;
			float s = g.DpiX / 96.0f;

			Color clrBack = p.WindowBase;
			for (Control cp = gb.Parent; cp != null; cp = cp.Parent) { if (cp.BackColor.A == 255) { clrBack = cp.BackColor; break; } }
			g.Clear(clrBack);

			int hText = gb.Font.Height;
			float yCard = hText + 2.0f * s;
			RectangleF rCard = new RectangleF(0.5f, yCard + 0.5f, gb.Width - 1.0f, gb.Height - yCard - 1.0f);
			Theme.FillRound(g, p.Card, rCard, 6.0f * s);
			Theme.DrawRound(g, p.StrokeSubtle, rCard, 6.0f * s);

			if (!string.IsNullOrEmpty(gb.Text))
			{
				TextFormatFlags tf = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
				Size sz = TextRenderer.MeasureText(g, gb.Text, gb.Font, gb.Size, tf);
				int x = (int)(2 * s);
				TextRenderer.DrawText(g, gb.Text, gb.Font, new Rectangle(x, 0, Math.Max(0, gb.Width - x), hText), (gb.Enabled ? p.TextSecondary : p.TextDisabled), tf);
			}
		}

		private static readonly System.Collections.Generic.Dictionary<string, Font> g_dFonts =
			new System.Collections.Generic.Dictionary<string, Font>();

		/// <summary>KeePass dialogs use Microsoft Sans Serif; WinUI uses Segoe UI.</summary>
		private static void ModernizeFont(Control c)
		{
			// Containers would rescale their layout (AutoScaleMode.Font)
			if (c is ContainerControl) return;
			Font f = c.Font;
			if (f == null) return;
			string strFam = f.FontFamily.Name;
			if ((strFam != "Microsoft Sans Serif") && (strFam != "Tahoma") && (strFam != "Arial")) return;

			string strKey = f.SizeInPoints.ToString() + "|" + ((int)f.Style).ToString();
			Font fNew;
			if (!g_dFonts.TryGetValue(strKey, out fNew))
			{
				fNew = Theme.UiFont(f.SizeInPoints, f.Style);
				g_dFonts[strKey] = fNew;
			}
			c.Font = fNew;
		}

		public static void ApplyTree(Control c)
		{
			if (c == null) return;
			ApplyOne(c);
			foreach (Control cc in c.Controls) ApplyTree(cc);

			Tag t;
			if (!g_cwtDone.TryGetValue(c, out t))
			{
				g_cwtDone.Add(c, new Tag());
				c.ControlAdded += OnControlAdded;
			}
		}

		private static void OnControlAdded(object sender, ControlEventArgs e)
		{
			ApplyTree(e.Control);
		}

		private static bool IsDefault(Color c)
		{
			return (c == SystemColors.Control) || (c == SystemColors.Window) || (c == SystemColors.ControlText) ||
				(c == SystemColors.WindowText) || (c == SystemColors.ButtonFace) || (c == Color.Transparent) ||
				(c == SystemColors.InactiveCaption) || (c == Color.White) || (c == Color.Black) ||
				(c == SystemColors.ControlLightLight) || (c == SystemColors.GrayText) || c.IsEmpty;
		}

		private static void ApplyOne(Control c)
		{
			Palette p = Theme.P;

			try
			{
				ModernizeFont(c);

				if (c is Form)
				{
					c.BackColor = p.WindowBase;
					c.ForeColor = p.Text;
					return;
				}

				string strType = c.GetType().Name;
				if (strType == "QualityProgressBar") { QualityBarPainter.Attach(c); return; }
				if (c is DateTimePicker) { FluentDatePicker.Attach((DateTimePicker)c); return; }

				if ((strType == "ColorButtonEx") || (strType == "SplitButtonEx"))
				{
					// Custom painted KeePass buttons (colour swatch, split arrow): keep their painting
					return;
				}

				if (c is Button)
				{
					Button btn = (Button)c;
					Form f = btn.FindForm();
					bool bAccept = ((f != null) && (f.AcceptButton == btn));
					btn.FlatStyle = FlatStyle.Flat;
					btn.UseVisualStyleBackColor = false;
					btn.BackColor = (bAccept ? p.Accent : p.ControlFill);
					btn.ForeColor = (bAccept ? p.AccentText : p.Text);
					btn.FlatAppearance.BorderColor = (bAccept ? p.Accent : p.ControlStroke);
					btn.FlatAppearance.MouseOverBackColor = (bAccept ? p.AccentHover : p.ControlFillHover);
					btn.FlatAppearance.MouseDownBackColor = (bAccept ? p.AccentHover : p.SubtlePressed);
					ButtonPainter.Attach(btn); // rounded WinUI button on top of the flat one
					return;
				}

				if ((c is CheckBox) || (c is RadioButton))
				{
					ButtonBase bb = (ButtonBase)c;
					CheckBox cbx = (c as CheckBox);
					if ((cbx != null) && (cbx.Appearance == Appearance.Button))
					{
						// Toggle buttons (e.g. "hide password")
						cbx.FlatStyle = FlatStyle.Flat;
						cbx.UseVisualStyleBackColor = false;
						cbx.BackColor = p.ControlFill;
						cbx.ForeColor = p.Text;
						cbx.FlatAppearance.BorderColor = p.ControlStroke;
						cbx.FlatAppearance.CheckedBackColor = p.Selected;
						cbx.FlatAppearance.MouseOverBackColor = p.ControlFillHover;
						cbx.FlatAppearance.MouseDownBackColor = p.SubtlePressed;
						ButtonPainter.Attach(cbx);
						return;
					}
					if (bb.FlatStyle == FlatStyle.System) bb.FlatStyle = FlatStyle.Standard;
					if (IsDefault(c.ForeColor)) c.ForeColor = p.Text;
					if (IsDefault(c.BackColor)) c.BackColor = Color.Transparent;
					SetThemePersistent(c, "DarkMode_Explorer");
					CheckPainter.Attach(bb);
					return;
				}

				if (c is GroupBox)
				{
					GroupBox gb = (GroupBox)c;
					if (gb.FlatStyle == FlatStyle.System) gb.FlatStyle = FlatStyle.Standard;
					c.ForeColor = p.Text;
					c.BackColor = Color.Transparent;
					Tag tg;
					if (!g_cwtGroup.TryGetValue(gb, out tg)) { g_cwtGroup.Add(gb, new Tag()); gb.Paint += OnGroupBoxPaint; }
					gb.Invalidate();
					return;
				}

				if (c is LinkLabel)
				{
					LinkLabel ll = (LinkLabel)c;
					ll.LinkColor = p.AccentTextOnLayer;
					ll.ActiveLinkColor = p.AccentHover;
					ll.VisitedLinkColor = p.AccentTextOnLayer;
					if (IsDefault(c.ForeColor)) c.ForeColor = p.Text;
					return;
				}

				if (c is Label)
				{
					Label lbl = (Label)c;
					if ((lbl.BorderStyle != BorderStyle.None) && (lbl.Height <= 4))
					{
						// Separator line made of a label
						lbl.BorderStyle = BorderStyle.None;
						lbl.BackColor = p.StrokeSubtle;
						lbl.Height = 1;
						return;
					}
					if (IsDefault(c.ForeColor)) c.ForeColor = p.Text;
					if (IsDefault(c.BackColor)) c.BackColor = Color.Transparent;
					return;
				}

				if (c is TextBoxBase)
				{
					if (p.IsDark && (c is RichTextBox) && (((RichTextBox)c).BorderStyle == BorderStyle.Fixed3D))
						((RichTextBox)c).BorderStyle = BorderStyle.FixedSingle; // rich edit ignores the dark theme border
					c.BackColor = p.ControlFill;
					c.ForeColor = p.Text;
					c.BackColorChanged -= OnEditBackColorChanged;
					c.BackColorChanged += OnEditBackColorChanged;
					SetThemePersistent(c, "DarkMode_CFD");
					TextBoxFrame.Attach((TextBoxBase)c);
					return;
				}

				if (c is ComboBox)
				{
					c.BackColor = p.ControlFill;
					c.ForeColor = p.Text;
					SetThemePersistent(c, "DarkMode_CFD");
					return;
				}

				if ((c is NumericUpDown) || (c is DomainUpDown))
				{
					c.BackColor = p.ControlFill;
					c.ForeColor = p.Text;
					return;
				}

				if (c is ListView)
				{
					ListView lv = (ListView)c;
					if (IsDefault(lv.BackColor)) lv.BackColor = p.Layer;
					if (IsDefault(lv.ForeColor)) lv.ForeColor = p.Text;
					SetThemePersistent(lv, "DarkMode_Explorer");
					Native.SetHwndTheme(Native.GetListViewHeader(lv), Theme.IsDark, "DarkMode_ItemsView", "ItemsView");
					HeaderTextFixer.Attach(lv);
					return;
				}

				if (c is TreeView)
				{
					if (IsDefault(c.BackColor)) c.BackColor = p.Layer;
					if (IsDefault(c.ForeColor)) c.ForeColor = p.Text;
					SetThemePersistent(c, "DarkMode_Explorer");
					return;
				}

				if (c is ListBox)
				{
					c.BackColor = p.Layer;
					c.ForeColor = p.Text;
					SetThemePersistent(c, "DarkMode_Explorer");
					return;
				}

				if (c is DataGridView)
				{
					DataGridView dgv = (DataGridView)c;
					dgv.BackgroundColor = p.Layer;
					dgv.GridColor = p.StrokeSubtle;
					dgv.DefaultCellStyle.BackColor = p.Layer;
					dgv.DefaultCellStyle.ForeColor = p.Text;
					dgv.ColumnHeadersDefaultCellStyle.BackColor = p.WindowBase;
					dgv.ColumnHeadersDefaultCellStyle.ForeColor = p.Text;
					dgv.EnableHeadersVisualStyles = false;
					return;
				}

				if (c is TabControl)
				{
					TabPainter.Attach((TabControl)c);
					return;
				}

				if (c is TabPage)
				{
					TabPage tp = (TabPage)c;
					tp.UseVisualStyleBackColor = false;
					tp.BackColor = p.Layer; // the TabView page is a card
					tp.ForeColor = p.Text;
					return;
				}

				if (c is ToolStrip)
				{
					return; // renderer
				}

				if (c is PictureBox) return; // banners and images

				if (c is ScrollableControl || (c is SplitContainer))
				{
					if (IsDefault(c.BackColor)) c.BackColor = p.WindowBase;
					if (IsDefault(c.ForeColor)) c.ForeColor = p.Text;
					return;
				}

				if (c is ProgressBar) return;

				if (IsDefault(c.ForeColor)) c.ForeColor = p.Text;
			}
			catch (Exception) { }
		}

		private static readonly ConditionalWeakTable<Control, string> g_cwtTheme = new ConditionalWeakTable<Control, string>();

		/// <summary>Applies a window theme now and again whenever the handle is re-created.</summary>
		private static void SetThemePersistent(Control c, string strTheme)
		{
			string strOld;
			if (!g_cwtTheme.TryGetValue(c, out strOld))
			{
				g_cwtTheme.Add(c, strTheme);
				c.HandleCreated += OnThemedHandleCreated;
			}
			Native.SetControlTheme(c, Theme.IsDark, strTheme, LightTheme(strTheme));
		}

		private static string LightTheme(string strDark)
		{
			return (strDark.StartsWith("DarkMode_") ? strDark.Substring(9) : strDark);
		}

		private static void OnThemedHandleCreated(object sender, EventArgs e)
		{
			Control c = (sender as Control);
			string strTheme;
			if ((c != null) && g_cwtTheme.TryGetValue(c, out strTheme))
				Native.SetControlTheme(c, Theme.IsDark, strTheme, LightTheme(strTheme));
		}

		private static bool g_bInEditColor = false;

		/// <summary>KeePass resets edit colours (e.g. password repeat check); keep them dark.</summary>
		private static void OnEditBackColorChanged(object sender, EventArgs e)
		{
			if (g_bInEditColor || !Theme.IsDark) return;
			Control c = (sender as Control);
			if (c == null) return;

			Color clr = c.BackColor;
			if ((clr == SystemColors.Window) || (clr == SystemColors.Control) || (clr == Color.White))
			{
				g_bInEditColor = true;
				try
				{
					TextBoxBase tb = (c as TextBoxBase);
					c.BackColor = (((tb != null) && tb.ReadOnly) ? Theme.P.WindowBase : Theme.P.ControlFill);
				}
				finally { g_bInEditColor = false; }
			}
			else if (!UIUtil.IsDarkColor(clr))
			{
				// Light warning colour from KeePass (e.g. "passwords don't match"): darken it
				g_bInEditColor = true;
				try
				{
					c.BackColor = Palette.Blend(Theme.P.ControlFill, clr, 0.35);
					c.ForeColor = Theme.P.Text;
				}
				finally { g_bInEditColor = false; }
			}
		}
	}

	/// <summary>Fully custom-painted tab headers (native tabs have no dark mode).</summary>
	internal sealed class TabPainter : NativeWindow
	{
		private static readonly ConditionalWeakTable<TabControl, TabPainter> g_cwt =
			new ConditionalWeakTable<TabControl, TabPainter>();

		private readonly TabControl m_tc;

		private TabPainter(TabControl tc)
		{
			m_tc = tc;
			if (tc.IsHandleCreated) AssignHandle(tc.Handle);
			tc.HandleCreated += delegate(object sender, EventArgs e) { AssignHandle(m_tc.Handle); };
			tc.HandleDestroyed += delegate(object sender, EventArgs e) { ReleaseHandle(); };
			tc.SelectedIndexChanged += delegate(object sender, EventArgs e) { m_tc.Invalidate(); };
			tc.MouseMove += OnTabMouseMove;
			tc.MouseLeave += OnTabMouseLeave;
		}

		public static void Attach(TabControl tc)
		{
			TabPainter tp;
			if (g_cwt.TryGetValue(tc, out tp)) { tc.Invalidate(); return; }
			// Roomier tabs, as in WinUI (pixels, not scaled by WinForms)
			float s = 1.0f;
			try { using (Graphics g = tc.CreateGraphics()) { s = g.DpiX / 96.0f; } }
			catch (Exception) { }
			Point ptPad = new Point((int)Math.Round(12 * s), (int)Math.Round(4 * s));
			if (tc.Padding != ptPad) tc.Padding = ptPad;
			g_cwt.Add(tc, new TabPainter(tc));
			tc.Invalidate();
		}

		public static bool Active
		{
			get { return true; }
		}

		protected override void WndProc(ref Message m)
		{
			if (Active && (m.Msg == Native.WM_PAINT))
			{
				Native.PAINTSTRUCT ps;
				IntPtr hdc = Native.BeginPaint(m.HWnd, out ps);
				try
				{
					using (Graphics gWnd = Graphics.FromHdc(hdc))
					{
						Rectangle rc = m_tc.ClientRectangle;
						using (BufferedGraphics bg = BufferedGraphicsManager.Current.Allocate(gWnd, rc))
						{
							Paint(bg.Graphics, rc);
							bg.Render(gWnd);
						}
					}
				}
				catch (Exception) { }
				finally { Native.EndPaint(m.HWnd, ref ps); }
				m.Result = IntPtr.Zero;
				return;
			}
			if (Active && (m.Msg == Native.WM_ERASEBKGND)) { m.Result = new IntPtr(1); return; }

			base.WndProc(ref m);
		}

		private int m_iHot = -1;

		private void OnTabMouseMove(object sender, MouseEventArgs e)
		{
			int iHot = -1;
			for (int i = 0; i < m_tc.TabCount; ++i)
			{
				if (m_tc.GetTabRect(i).Contains(e.Location)) { iHot = i; break; }
			}
			if (iHot != m_iHot) { m_iHot = iHot; m_tc.Invalidate(); }
		}

		private void OnTabMouseLeave(object sender, EventArgs e)
		{
			if (m_iHot != -1) { m_iHot = -1; m_tc.Invalidate(); }
		}

		/// <summary>WinUI TabView: the selected tab is a card that merges into the page.</summary>
		private void Paint(Graphics g, Rectangle rc)
		{
			Palette p = Theme.P;
			float s = g.DpiX / 96.0f;
			Color clrBg = p.WindowBase;
			for (Control cp = m_tc.Parent; cp != null; cp = cp.Parent) { if (cp.BackColor.A == 255) { clrBg = cp.BackColor; break; } }
			g.Clear(clrBg);
			g.SmoothingMode = SmoothingMode.AntiAlias;

			int yStrip = 0, yPanel = 0;
			for (int i = 0; i < m_tc.TabCount; ++i)
			{
				Rectangle rT = m_tc.GetTabRect(i);
				if (i == 0) yStrip = rT.Y;
				yStrip = Math.Min(yStrip, rT.Y);
				yPanel = Math.Max(yPanel, rT.Bottom);
			}
			if (m_tc.TabCount == 0) yPanel = m_tc.DisplayRectangle.Y - 2;

			float rCard = 8.0f * s;
			RectangleF rPanel = new RectangleF(0.5f, yPanel + 0.5f, rc.Width - 1.0f, rc.Height - yPanel - 1.0f);
			Theme.FillRound(g, p.Layer, rPanel, rCard);
			Theme.DrawRound(g, p.Stroke, rPanel, rCard);

			for (int i = 0; i < m_tc.TabCount; ++i)
			{
				Rectangle r = m_tc.GetTabRect(i);
				r = new Rectangle(r.X, yStrip + (int)(2 * s), r.Width, yPanel - yStrip - (int)(2 * s));
				bool bSel = (i == m_tc.SelectedIndex);

				if (bSel)
				{
					// Card tab: rounded top corners, open at the bottom
					float x0 = r.X + 0.5f, x1 = r.Right - 0.5f, y0 = r.Y + 0.5f, y1 = yPanel + 1.5f;
					float rr = Math.Min(rCard, r.Width / 2.0f);
					using (GraphicsPath gp = new GraphicsPath())
					{
						gp.AddLine(x0, y1, x0, y0 + rr);
						gp.AddArc(x0, y0, rr * 2, rr * 2, 180, 90);
						gp.AddArc(x1 - rr * 2, y0, rr * 2, rr * 2, 270, 90);
						gp.AddLine(x1, y0 + rr, x1, y1);
						using (SolidBrush br = new SolidBrush(p.Layer)) { g.FillPath(br, gp); }
						using (Pen pen = new Pen(p.Stroke)) { g.DrawPath(pen, gp); }
					}
					// Remove the panel border below the tab
					using (SolidBrush br = new SolidBrush(p.Layer))
						g.FillRectangle(br, new RectangleF(x0 + 1.0f, yPanel - 0.5f, (x1 - x0) - 2.0f, 2.5f));
				}
				else if (i == m_iHot)
				{
					Theme.FillRound(g, p.SubtleHover, new RectangleF(r.X + 2 * s, r.Y + 2 * s, r.Width - 4 * s, r.Height - 5 * s), 4 * s);
				}

				TabPage tp = m_tc.TabPages[i];
				int x = r.X;
				int wContent = r.Width;
				ImageList il = m_tc.ImageList;
				Image img = null;
				if ((il != null) && (tp.ImageIndex >= 0) && (tp.ImageIndex < il.Images.Count)) img = il.Images[tp.ImageIndex];

				TextFormatFlags tf = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
					TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
				Color clrText = (bSel ? p.Text : ((i == m_iHot) ? p.Text : p.TextSecondary));
				if (!m_tc.Enabled) clrText = p.TextDisabled;

				if (img != null)
				{
					int d = il.ImageSize.Height;
					Size szT = TextRenderer.MeasureText(g, tp.Text, m_tc.Font, r.Size, tf);
					int gap = (int)(6 * s);
					int xStart = r.X + Math.Max((int)(4 * s), (r.Width - (d + gap + szT.Width)) / 2);
					g.DrawImage((FluentIcons.GetForKeePassImage(img, d, p.Text) ?? img), new Rectangle(xStart, r.Y + (r.Height - d) / 2, d, d));
					TextRenderer.DrawText(g, tp.Text, m_tc.Font, new Rectangle(xStart + d + gap, r.Y, r.Right - xStart - d - gap, r.Height), clrText, tf);
				}
				else
				{
					TextRenderer.DrawText(g, tp.Text, m_tc.Font, r, clrText, tf | TextFormatFlags.HorizontalCenter);
				}
			}
		}
	}

	/// <summary>Flat dialog banners instead of the KeePass gradient ones.</summary>
	internal static class FluentBanner
	{
		public static Image Generate(BfBannerInfo bi)
		{
			if ((bi == null) || (bi.Width <= 0) || (bi.Height <= 0)) return null;

			Palette p = Theme.P;
			// 24 bpp: GDI text (TextRenderer) clears the alpha channel of 32 bpp bitmaps,
			// which turned the glyphs into semi-transparent holes with a dark fringe
			Bitmap bmp = new Bitmap(bi.Width, bi.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				float s = bi.Height / 60.0f;
				g.Clear(p.WindowBase);
				g.SmoothingMode = SmoothingMode.AntiAlias;
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;

				int x = (int)(16 * s);
				if (bi.Icon != null)
				{
					int d = (int)Math.Min(bi.Height - 20 * s, 40 * s);
					int dTile = d + (int)(8 * s);
					Rectangle rTile = new Rectangle(x, (bi.Height - dTile) / 2, dTile, dTile);
					Theme.FillRound(g, p.Card, rTile, 8 * s);
					Theme.DrawRound(g, (p.IsDark ? Color.FromArgb(28, 28, 28) : p.Stroke), rTile, 8 * s);
					g.DrawImage(bi.Icon, new Rectangle(rTile.X + (dTile - d) / 2, rTile.Y + (dTile - d) / 2, d, d));
					x = rTile.Right + (int)(14 * s);
				}

				using (Font fTitle = Theme.DisplayFont(13.0f))
				{
					using (Font fInfo = Theme.UiFont(8.5f, FontStyle.Regular))
					{
						string strTitle = (bi.TitleText ?? string.Empty);
						string strInfo = (bi.InfoText ?? string.Empty);
						// GDI+ with ClearType: GDI (TextRenderer) falls back to greyscale
						// antialiasing in a memory bitmap, which looks blurry for dark text.
						g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
						using (StringFormat sf = (StringFormat)StringFormat.GenericTypographic.Clone())
						{
							sf.FormatFlags |= StringFormatFlags.NoWrap;
							sf.Trimming = StringTrimming.EllipsisCharacter;
							sf.HotkeyPrefix = System.Drawing.Text.HotkeyPrefix.None;

							float hT = fTitle.GetHeight(g);
							float hI = ((strInfo.Length > 0) ? fInfo.GetHeight(g) : 0.0f);
							float gap = ((strInfo.Length > 0) ? 2.0f * s : 0.0f);
							float y = (bi.Height - (hT + gap + hI)) / 2.0f;
							float w = bi.Width - x - 12.0f * s;

							using (SolidBrush br = new SolidBrush(p.Text))
								g.DrawString(strTitle, fTitle, br, new RectangleF(x, y, w, hT + 2), sf);
							if (strInfo.Length > 0)
							{
								using (SolidBrush br = new SolidBrush(p.TextSecondary))
									g.DrawString(strInfo, fInfo, br, new RectangleF(x, y + hT + gap, w, hI + 2), sf);
							}
						}
					}
				}

				using (Pen pen = new Pen(p.Stroke))
				{
					g.DrawLine(pen, 0, bi.Height - 1, bi.Width, bi.Height - 1);
				}
			}
			return bmp;
		}
	}
}
