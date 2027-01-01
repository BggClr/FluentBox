using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

using KeePassLib;

namespace FluentBox
{
	/// <summary>
	/// Fluent look for the search window of the AutoTypeSearch plugin (by Alex Vallat).
	/// The window is created by that plugin without GlobalWindowManager, so it is
	/// caught by a message filter as soon as it is in Application.OpenForms (before
	/// its first paint). Everything is found by reflection and guarded: if a future
	/// version of the plugin changes, the window simply keeps its own look.
	/// </summary>
	internal sealed class AutoTypeSearchStyler : IMessageFilter
	{
		private const string WindowType = "AutoTypeSearch.SearchWindow";

		private static AutoTypeSearchStyler g_inst = null;
		private static readonly ConditionalWeakTable<Form, AutoTypeSearchStyler> g_cwtDone = new ConditionalWeakTable<Form, AutoTypeSearchStyler>();
		private int m_nFormsSeen = -1;

		public static bool Enabled = true;

		public static void Install()
		{
			if (g_inst != null) return;
			g_inst = new AutoTypeSearchStyler();
			Application.AddMessageFilter(g_inst);
		}

		public static void Uninstall()
		{
			if (g_inst == null) return;
			Application.RemoveMessageFilter(g_inst);
			g_inst = null;
		}

		public bool PreFilterMessage(ref Message m)
		{
			// Cheap: only look at the forms when their number changed
			int n = Application.OpenForms.Count;
			if (n == m_nFormsSeen) return false;
			m_nFormsSeen = n;
			if (!Enabled || !DialogStyler.Enabled) return false; // follows "style dialogs"
			try
			{
				foreach (Form f in Application.OpenForms)
				{
					if ((f == null) || (f.GetType().FullName != WindowType)) continue;
					AutoTypeSearchStyler x;
					if (g_cwtDone.TryGetValue(f, out x)) continue;
					g_cwtDone.Add(f, this);
					Window.Style(f);
				}
			}
			catch (Exception ex) { Log.Error("AutoTypeSearchStyler", ex); }
			return false;
		}

		// ======================================================================

		private sealed class Window
		{
			private readonly Form m_f;
			private readonly ListBox m_lb;
			private readonly TextBox m_tb;
			private readonly float m_s;

			// SearchResult members
			private PropertyInfo m_piDb, m_piEntry, m_piFieldName, m_piFieldValue, m_piStart, m_piLength, m_piTitle, m_piUniquePart;
			private MethodInfo m_miDisplayFieldName, m_miReadField;
			private bool m_bResolveRefs = false;

			private Window(Form f, ListBox lb, TextBox tb)
			{
				m_f = f; m_lb = lb; m_tb = tb;
				using (Graphics g = f.CreateGraphics()) { m_s = g.DpiX / 96.0f; }
			}

			private int S(int n) { return (int)Math.Round(n * m_s); }

			private static T Field<T>(object o, string strName) where T : class
			{
				FieldInfo fi = o.GetType().GetField(strName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
				return ((fi != null) ? (fi.GetValue(o) as T) : null);
			}

			public static void Style(Form f)
			{
				ListBox lb = Field<ListBox>(f, "mResults");
				TextBox tb = Field<TextBox>(f, "mSearch");
				if ((lb == null) || (tb == null)) return; // unknown version
				Window w = new Window(f, lb, tb);
				w.Apply();
				Theme.Changed += w.OnThemeChanged;
				f.FormClosed += delegate(object sender, FormClosedEventArgs e) { Theme.Changed -= w.OnThemeChanged; };
			}

			private void OnThemeChanged(object sender, EventArgs e)
			{
				try { ApplyColors(); m_f.Invalidate(true); }
				catch (Exception ex) { Log.Error("AutoTypeSearchStyler.Theme", ex); }
			}

			private void Apply()
			{
				Palette p = Theme.P;
				m_f.SuspendLayout();
				try
				{
					int hFrame = m_f.Height - m_f.ClientSize.Height;
					int hOldMin = m_f.MinimumSize.Height;
					int hOldItem = Math.Max(1, m_lb.ItemHeight);
					bool bCollapsed = (m_f.Height <= m_f.MinimumSize.Height);

					// Search box: WinUI text box
					m_tb.Font = Theme.UiFont(11.0f, FontStyle.Regular);
					m_tb.Margin = new Padding(S(8), S(8), S(8), S(8));

					// Results: two-line WinUI list items
					m_lb.Font = Theme.UiFont(9.0f, FontStyle.Regular);
					m_lb.ItemHeight = Math.Min(255, m_lb.Font.Height * 2 + S(16));
					HookDrawItem();

					ApplyColors();

					Button btnClose = Field<Button>(m_f, "mCloseButton");
					if (btnClose != null)
					{
						btnClose.FlatStyle = FlatStyle.Flat;
						btnClose.FlatAppearance.BorderSize = 0;
						btnClose.UseVisualStyleBackColor = false;
						if (Theme.HasIconFont) { btnClose.Font = Theme.IconFont(8.0f); btnClose.Text = "\uE711"; } // Cancel
					}

					Label lblNo = Field<Label>(m_f, "mNoResultsLabel");
					if (lblNo != null) lblNo.Font = Theme.UiFont(9.0f, FontStyle.Italic);

					StyleInfoBar();

					m_f.ResumeLayout(true);

					// The window computed its collapsed height from the old search box
					m_f.PerformLayout();
					int hCollapsed = m_tb.Bottom + m_tb.Margin.Bottom + hFrame;
					m_f.MinimumSize = new Size(m_f.MinimumSize.Width, hCollapsed);
					if (bCollapsed || (m_f.Height < hCollapsed)) m_f.Height = hCollapsed;
					FieldInfo fiMax = m_f.GetType().GetField("mMaximumExpandHeight", BindingFlags.Instance | BindingFlags.NonPublic);
					if (fiMax != null)
					{
						// The plugin remembers the expanded height in pixels: keep the number of visible rows
						int hMax = (int)fiMax.GetValue(m_f);
						int nRows = Math.Max(1, (int)Math.Round((hMax - hOldMin) / (double)hOldItem));
						int hNew = hCollapsed + nRows * m_lb.ItemHeight;
						int hScreen = Screen.FromControl(m_f).WorkingArea.Height;
						if (hNew > hScreen * 2 / 3) hNew = Math.Max(hCollapsed + m_lb.ItemHeight, hScreen * 2 / 3);
						fiMax.SetValue(m_f, hNew);
					}
				}
				catch (Exception ex)
				{
					Log.Error("AutoTypeSearchStyler.Apply", ex);
					try { m_f.ResumeLayout(true); } catch (Exception) { }
				}

				if (m_tb.IsHandleCreated) TextBoxFrame.Attach(m_tb);
				else m_tb.HandleCreated += delegate(object sender, EventArgs e) { TextBoxFrame.Attach(m_tb); };
				if (m_f.IsHandleCreated) StyleWindow();
				else m_f.HandleCreated += delegate(object sender, EventArgs e) { StyleWindow(); };
			}

			private void StyleWindow()
			{
				DialogStyler.StyleTitle(m_f);
				Native.SetRoundCorners(m_f.Handle);
				Native.SetControlTheme(m_lb, Theme.P.IsDark, "DarkMode_Explorer", "Explorer"); // scroll bar
			}

			/// <summary>WinUI InfoBar: a rounded card with the informational icon
			/// (accent circle with "i") and the message, inset like the search box.</summary>
			private void StyleInfoBar()
			{
				Control pnl = Field<Control>(m_f, "mInfoBanner");
				Label lbl = Field<Label>(m_f, "mInfoLabel");
				if ((pnl == null) || (lbl == null) || string.IsNullOrEmpty(lbl.Text)) return; // no info text: the bar is hidden
				Control pic = Field<Control>(m_f, "mInfoBannerImage");
				if (pic != null) pic.Visible = false;

				lbl.Font = Theme.UiFont(9.0f, FontStyle.Regular);
				lbl.AutoSize = false;
				lbl.Dock = DockStyle.Fill;
				lbl.TextAlign = ContentAlignment.MiddleLeft;
				lbl.AutoEllipsis = true;
				lbl.UseMnemonic = false;
				lbl.Padding = Padding.Empty;
				lbl.Margin = Padding.Empty;

				// Room for the icon on the left; 1 px for the card stroke elsewhere
				pnl.Padding = new Padding(S(44), S(1), S(12), S(1));
				pnl.Margin = new Padding(S(8), S(8), S(8), 0);
				pnl.Height = Math.Max(S(40), lbl.Font.Height + S(18));
				PropertyInfo piDb = typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
				if (piDb != null) piDb.SetValue(pnl, true, null);
				pnl.Paint += OnInfoBarPaint;
				pnl.Resize += delegate(object sender, EventArgs e) { pnl.Invalidate(); };
			}

			private void OnInfoBarPaint(object sender, PaintEventArgs e)
			{
				try
				{
					Control pnl = (Control)sender;
					Palette p = Theme.P;
					Graphics g = e.Graphics;
					g.Clear(m_f.BackColor);
					g.SmoothingMode = SmoothingMode.AntiAlias;
					RectangleF r = new RectangleF(0.5f, 0.5f, pnl.Width - 1.0f, pnl.Height - 1.0f);
					Theme.FillRound(g, p.Card, r, 4 * m_s);
					Theme.DrawRound(g, p.Stroke, r, 4 * m_s);

					// Informational icon: accent circle with a white "i"
					float d = 16 * m_s;
					RectangleF rc = new RectangleF(S(16), (pnl.Height - d) / 2.0f, d, d);
					using (SolidBrush br = new SolidBrush(p.Accent)) { g.FillEllipse(br, rc); }
					float cx = rc.X + d / 2.0f;
					using (SolidBrush br = new SolidBrush(p.AccentText))
					{
						float dDot = 2.2f * m_s;
						g.FillEllipse(br, cx - dDot / 2.0f, rc.Y + 3.2f * m_s, dDot, dDot);
						g.FillRectangle(br, cx - 0.9f * m_s, rc.Y + 6.6f * m_s, 1.8f * m_s, 6.2f * m_s);
					}
				}
				catch (Exception ex) { Log.Error("AutoTypeSearchStyler.InfoBar", ex); }
			}

			private void ApplyColors()
			{
				Palette p = Theme.P;
				Color clrBack = p.Flyout;
				m_f.BackColor = clrBack;
				m_f.ForeColor = p.Text;
				Control lay = Field<Control>(m_f, "mLayout");
				if (lay != null) lay.BackColor = clrBack;

				m_tb.BackColor = p.ControlFill;
				m_tb.ForeColor = p.Text;
				m_lb.BackColor = clrBack;
				m_lb.ForeColor = p.Text;

				Control thr = Field<Control>(m_f, "mThrobber");
				if (thr != null) thr.BackColor = p.ControlFill;

				Label lblNo = Field<Label>(m_f, "mNoResultsLabel");
				if (lblNo != null) { lblNo.BackColor = clrBack; lblNo.ForeColor = p.TextSecondary; }

				// "AutoType failed to find ..." info bar (WinUI InfoBar, informational)
				Control pnlInfo = Field<Control>(m_f, "mInfoBanner");
				if (pnlInfo != null) { pnlInfo.BackColor = clrBack; pnlInfo.Invalidate(); }
				Label lblInfo = Field<Label>(m_f, "mInfoLabel");
				if (lblInfo != null) { lblInfo.BackColor = p.Card; lblInfo.ForeColor = p.Text; }

				Button btnClose = Field<Button>(m_f, "mCloseButton");
				if (btnClose != null)
				{
					btnClose.BackColor = clrBack;
					btnClose.ForeColor = p.TextSecondary;
					btnClose.FlatAppearance.MouseOverBackColor = p.SubtleHover;
					btnClose.FlatAppearance.MouseDownBackColor = p.SubtlePressed;
				}
				Native.SetControlTheme(m_lb, p.IsDark, "DarkMode_Explorer", "Explorer");
				if (m_f.IsHandleCreated) DialogStyler.StyleTitle(m_f);
			}

			// ---------------- Result items ----------------

			private void HookDrawItem()
			{
				Type tWnd = m_f.GetType();
				MethodInfo miTheirs = tWnd.GetMethod("mResults_DrawItem", BindingFlags.Instance | BindingFlags.NonPublic);
				Type tRes = tWnd.Assembly.GetType("AutoTypeSearch.SearchResult");
				if ((miTheirs == null) || (tRes == null)) return;

				const BindingFlags bfP = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
				m_piDb = tRes.GetProperty("Database", bfP);
				m_piEntry = tRes.GetProperty("Entry", bfP);
				m_piFieldName = tRes.GetProperty("FieldName", bfP);
				m_piFieldValue = tRes.GetProperty("FieldValue", bfP);
				m_piStart = tRes.GetProperty("Start", bfP);
				m_piLength = tRes.GetProperty("Length", bfP);
				m_piTitle = tRes.GetProperty("Title", bfP);
				m_piUniquePart = tRes.GetProperty("UniqueTitlePart", bfP);
				if ((m_piEntry == null) || (m_piFieldName == null) || (m_piFieldValue == null) || (m_piStart == null) ||
					(m_piLength == null) || (m_piTitle == null)) return;

				m_miDisplayFieldName = tWnd.GetMethod("GetDisplayFieldName", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
				m_miReadField = tWnd.GetMethod("ReadFieldValue", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
				try
				{
					Type tSet = tWnd.Assembly.GetType("AutoTypeSearch.Properties.Settings");
					object oDef = ((tSet != null) ? tSet.GetProperty("Default", BindingFlags.Static | BindingFlags.Public).GetValue(null, null) : null);
					PropertyInfo piRes = ((oDef != null) ? oDef.GetType().GetProperty("ResolveReferences") : null);
					if (piRes != null) m_bResolveRefs = (bool)piRes.GetValue(oDef, null);
				}
				catch (Exception) { }

				Delegate dTheirs = Delegate.CreateDelegate(typeof(DrawItemEventHandler), m_f, miTheirs, false);
				if (dTheirs == null) return;
				m_lb.DrawItem -= (DrawItemEventHandler)dTheirs;
				m_lb.DrawItem += OnDrawItem;
			}

			private string DisplayFieldName(string strField)
			{
				try { if (m_miDisplayFieldName != null) return (m_miDisplayFieldName.Invoke(null, new object[] { strField }) as string) ?? strField; }
				catch (Exception) { }
				return strField;
			}

			private string UserName(PwDatabase pd, PwEntry pe)
			{
				try
				{
					if (m_miReadField != null)
						return (m_miReadField.Invoke(null, new object[] { pd, pe, PwDefs.UserNameField, m_bResolveRefs }) as string) ?? string.Empty;
				}
				catch (Exception) { }
				return pe.Strings.ReadSafe(PwDefs.UserNameField);
			}

			private static string Reverse(string str)
			{
				char[] v = new char[str.Length];
				int n = 0;
				for (int i = str.Length - 1; i >= 0; --i) { if (str[i] == '\0') continue; v[n++] = str[i]; }
				return new string(v, 0, n);
			}

			private static string TrimNul(string str)
			{
				int i = str.IndexOf('\0');
				return ((i >= 0) ? str.Substring(0, i) : str);
			}

			private Image EntryIcon(PwDatabase pd, PwEntry pe, int nPx)
			{
				try
				{
					if (!pe.CustomIconUuid.Equals(PwUuid.Zero) && (pd != null))
					{
						Image img = pd.GetCustomIcon(pe.CustomIconUuid, nPx, nPx);
						if (img != null) return img;
					}
					Image imgF = FluentIcons.GetStandard((int)pe.IconId, nPx, Theme.P.Text);
					if (imgF != null) return imgF;
					ImageList il = KeePass.Program.MainForm.ClientIcons;
					int iIcon = (int)pe.IconId;
					if ((il != null) && (iIcon >= 0) && (iIcon < il.Images.Count)) return il.Images[iIcon];
				}
				catch (Exception) { }
				return null;
			}

			private const TextFormatFlags TfBase = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

			private void OnDrawItem(object sender, DrawItemEventArgs e)
			{
				try { DrawItem(e); }
				catch (Exception ex) { Log.Error("AutoTypeSearchStyler.DrawItem", ex); }
			}

			private void DrawItem(DrawItemEventArgs e)
			{
				Graphics g = e.Graphics;
				Palette p = Theme.P;
				Color clrBack = m_lb.BackColor;
				using (SolidBrush br = new SolidBrush(clrBack)) { g.FillRectangle(br, e.Bounds); }
				if ((e.Index < 0) || (e.Index >= m_lb.Items.Count)) return;
				object r = m_lb.Items[e.Index];
				if ((r == null) || !m_piEntry.DeclaringType.IsInstanceOfType(r)) return;

				PwEntry pe = (PwEntry)m_piEntry.GetValue(r, null);
				PwDatabase pd = ((m_piDb != null) ? (m_piDb.GetValue(r, null) as PwDatabase) : null);
				string strFieldName = (m_piFieldName.GetValue(r, null) as string) ?? string.Empty;
				string strFieldValue = (m_piFieldValue.GetValue(r, null) as string) ?? string.Empty;
				int iStart = (int)m_piStart.GetValue(r, null);
				int nLen = (int)m_piLength.GetValue(r, null);
				string strTitle = (m_piTitle.GetValue(r, null) as string) ?? string.Empty;
				string strUnique = ((m_piUniquePart != null) ? (m_piUniquePart.GetValue(r, null) as string) : null);

				bool bSel = ((e.State & DrawItemState.Selected) != 0);
				Rectangle rc = e.Bounds;
				g.SmoothingMode = SmoothingMode.AntiAlias;
				if (bSel)
				{
					Rectangle rPill = new Rectangle(rc.X + S(4), rc.Y + S(2), rc.Width - S(8), rc.Height - S(4));
					Theme.FillRound(g, p.Selected, rPill, 4 * m_s);
					float hBar = rPill.Height * 0.4f;
					Theme.FillRound(g, p.Accent, new RectangleF(rPill.X, rPill.Y + (rPill.Height - hBar) / 2.0f, 3 * m_s, hBar), 1.5f * m_s);
					clrBack = p.Selected;
				}
				Color clrHl = Palette.Blend(p.Accent, clrBack, p.IsDark ? 0.55 : 0.72);

				// Icon
				int dIcon = S(20);
				int xIcon = rc.X + S(16);
				Image img = ((pe != null) ? EntryIcon(pd, pe, dIcon) : null);
				if (img != null)
				{
					g.InterpolationMode = InterpolationMode.HighQualityBicubic;
					g.DrawImage(img, new Rectangle(xIcon, rc.Y + (rc.Height - dIcon) / 2, dIcon, dIcon));
				}

				Font f = m_lb.Font;
				int hLine = f.Height;
				int xText = xIcon + dIcon + S(14);
				int wText = rc.Right - xText - S(12);
				int yTop = rc.Y + (rc.Height - 2 * hLine - S(2)) / 2;
				Rectangle rLine1 = new Rectangle(xText, yTop, wText, hLine);
				Rectangle rLine2 = new Rectangle(xText, yTop + hLine + S(2), wText, hLine);

				bool bInTitle = (strFieldName == PwDefs.TitleField);
				string strTitleShown = (bInTitle ? strFieldValue : strTitle).Replace('\n', ' ');

				// Line 1: [unique group part, grey] title (match highlighted)
				int wUnique = 0;
				if (!string.IsNullOrEmpty(strUnique))
				{
					string strU = strUnique.Replace('\n', ' ');
					int wTitle = TextRenderer.MeasureText(g, strTitleShown, f, rLine1.Size, TfBase | TextFormatFlags.EndEllipsis).Width;
					int wAvail = rLine1.Width - wTitle;
					if (wAvail > S(20))
					{
						string strRev = Reverse(strU);
						wUnique = TextRenderer.MeasureText(g, strRev, f, new Size(wAvail, hLine), TfBase | TextFormatFlags.EndEllipsis | TextFormatFlags.ModifyString).Width;
						strU = Reverse(TrimNul(strRev));
						TextRenderer.DrawText(g, strU, f, new Rectangle(rLine1.X, rLine1.Y, wUnique, hLine), p.TextTertiary, TfBase);
					}
				}
				Rectangle rTitle = new Rectangle(rLine1.X + wUnique, rLine1.Y, rLine1.Width - wUnique, hLine);
				if (bInTitle && (nLen > 0) && (iStart >= 0) && (iStart + nLen <= strTitleShown.Length))
					DrawHighlight(g, f, rTitle, strTitleShown, iStart, nLen, clrHl);
				TextRenderer.DrawText(g, strTitleShown, f, rTitle, p.Text, TfBase | TextFormatFlags.EndEllipsis);

				// Line 2: user name, or "Field: …context [match] context…"
				if (bInTitle)
				{
					string strUser = ((pe != null) ? UserName(pd, pe) : string.Empty);
					if (strUser.Length > 0)
						TextRenderer.DrawText(g, strUser, f, rLine2, p.TextSecondary, TfBase | TextFormatFlags.EndEllipsis);
					return;
				}

				string strValue = strFieldValue.Replace('\n', ' ');
				if ((iStart < 0) || (iStart > strValue.Length)) iStart = 0;
				if (iStart + nLen > strValue.Length) nLen = strValue.Length - iStart;
				string strPrefix = DisplayFieldName(strFieldName) + ": ";
				int wRemain = rLine2.Width;
				int wPrefix = TextRenderer.MeasureText(g, strPrefix, f, new Size(wRemain, hLine), TfBase | TextFormatFlags.EndEllipsis).Width;
				wRemain -= wPrefix;

				string strLeft = strValue.Substring(0, iStart);
				string strHl = strValue.Substring(iStart, nLen);
				string strRight = strValue.Substring(iStart + nLen);
				int wHl = 0, wLeft = 0, wRight = 0;

				if (nLen == 0) wHl = wRemain;
				else
				{
					if (wRemain > 0)
					{
						wHl = TextRenderer.MeasureText(g, strHl, f, new Size(wRemain, hLine), TfBase | TextFormatFlags.EndEllipsis).Width;
						wRemain -= wHl;
					}
					if (strLeft.Length > 0)
					{
						string strRev = Reverse(strLeft);
						wLeft = TextRenderer.MeasureText(g, strRev, f, new Size(Math.Max(0, wRemain / 2), hLine), TfBase | TextFormatFlags.EndEllipsis | TextFormatFlags.ModifyString).Width;
						if (wLeft > wRemain) { wHl -= (wLeft - wRemain); wRemain = 0; }
						else wRemain -= wLeft;
						strLeft = Reverse(TrimNul(strRev));
					}
					if ((wRemain > 0) && (strRight.Length > 0))
					{
						wRight = TextRenderer.MeasureText(g, strRight, f, new Size(wRemain, hLine), TfBase | TextFormatFlags.EndEllipsis).Width;
						if (wRight > wRemain) wRight = 0;
					}
				}

				Rectangle b = new Rectangle(rLine2.X, rLine2.Y, wPrefix, hLine);
				TextRenderer.DrawText(g, strPrefix, f, b, p.TextTertiary, TfBase | TextFormatFlags.EndEllipsis);
				if (wLeft > 0)
				{
					b.X += b.Width; b.Width = wLeft;
					TextRenderer.DrawText(g, strLeft, f, b, p.TextSecondary, TfBase);
				}
				if (wHl > 0)
				{
					b.X += b.Width; b.Width = wHl;
					if (nLen > 0) Theme.FillRound(g, clrHl, new RectangleF(b.X - 1, b.Y, b.Width + 2, b.Height), 3 * m_s);
					TextRenderer.DrawText(g, strHl, f, b, (nLen > 0) ? p.Text : p.TextSecondary, TfBase | TextFormatFlags.EndEllipsis);
				}
				if (wRight > 0)
				{
					b.X += b.Width; b.Width = wRight;
					TextRenderer.DrawText(g, strRight, f, b, p.TextSecondary, TfBase | TextFormatFlags.EndEllipsis);
				}
			}

			private void DrawHighlight(Graphics g, Font f, Rectangle rLine, string str, int iStart, int nLen, Color clr)
			{
				int x0 = ((iStart > 0) ? TextRenderer.MeasureText(g, str.Substring(0, iStart), f, Size.Empty, TfBase).Width : 0);
				int x1 = TextRenderer.MeasureText(g, str.Substring(0, iStart + nLen), f, Size.Empty, TfBase).Width;
				int w = Math.Min(x1, rLine.Width) - x0;
				if (w <= 0) return;
				Theme.FillRound(g, clr, new RectangleF(rLine.X + x0 - 1, rLine.Y, w + 2, rLine.Height), 3 * m_s);
			}
		}
	}
}
