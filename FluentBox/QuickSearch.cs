using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

using KeePass.Forms;

using KeePassLib;
using KeePassLib.Collections;

namespace FluentBox
{
	/// <summary>
	/// WinUI AutoSuggestBox behaviour for the toolbar quick search: while typing,
	/// up to 10 matching entries are shown below the box; arrow keys / Enter / mouse
	/// jump to an entry (its group is opened and the entry selected). The last row
	/// runs KeePass' normal search. The popup never takes the keyboard focus.
	/// </summary>
	internal sealed class QuickSearch : NativeWindow, IMessageFilter
	{
		private const int MaxResults = 10;

		private readonly MainForm m_mf;
		private readonly ComboBox m_cb;
		private readonly SuggestPopup m_popup;
		private readonly Timer m_tmr = new Timer();
		private IntPtr m_hEdit = IntPtr.Zero;
		private bool m_bSuppress = false;

		public static bool Enabled = true;

		[StructLayout(LayoutKind.Sequential)]
		private struct COMBOBOXINFO
		{
			public int cbSize;
			public Native.RECT rcItem, rcButton;
			public int stateButton;
			public IntPtr hwndCombo, hwndItem, hwndList;
		}
		[DllImport("user32.dll")]
		private static extern bool GetComboBoxInfo(IntPtr hwndCombo, ref COMBOBOXINFO pcbi);

		private const int WM_KEYDOWN = 0x0100, WM_CHAR = 0x0102, WM_KILLFOCUS = 0x0008;

		public QuickSearch(MainForm mf, ComboBox cb)
		{
			m_mf = mf;
			m_cb = cb;
			m_popup = new SuggestPopup(this);

			m_tmr.Interval = 120; // debounce typing
			m_tmr.Tick += delegate(object sender, EventArgs e) { m_tmr.Stop(); UpdateSuggestions(); };

			cb.TextUpdate += OnTextChanged;
			cb.TextChanged += OnTextChanged;
			cb.Leave += delegate(object sender, EventArgs e) { Hide(); };
			cb.DropDown += delegate(object sender, EventArgs e) { Hide(); }; // history list
			cb.HandleCreated += delegate(object sender, EventArgs e) { HookEdit(); };
			mf.Deactivate += delegate(object sender, EventArgs e) { Hide(); };
			mf.Move += delegate(object sender, EventArgs e) { Hide(); };
			mf.Resize += delegate(object sender, EventArgs e) { Hide(); };
			HookEdit();
			Application.AddMessageFilter(this);
		}

		public void Detach()
		{
			Application.RemoveMessageFilter(this);
			Hide();
			m_tmr.Stop();
			m_cb.TextUpdate -= OnTextChanged;
			m_cb.TextChanged -= OnTextChanged;
			ReleaseHandle();
			m_popup.Dispose();
		}

		private void HookEdit()
		{
			if (!m_cb.IsHandleCreated) return;
			COMBOBOXINFO ci = new COMBOBOXINFO();
			ci.cbSize = Marshal.SizeOf(typeof(COMBOBOXINFO));
			if (!GetComboBoxInfo(m_cb.Handle, ref ci) || (ci.hwndItem == IntPtr.Zero)) return;
			if (ci.hwndItem == m_hEdit) return;
			ReleaseHandle();
			m_hEdit = ci.hwndItem;
			AssignHandle(m_hEdit); // after WinForms' own subclass: we see the keys first
		}

		private void OnTextChanged(object sender, EventArgs e)
		{
			if (m_bSuppress || !Enabled) return;
			if (!m_cb.Focused && !m_cb.ContainsFocus) return; // text set by KeePass, not typed
			m_tmr.Stop();
			m_tmr.Start();
		}

		internal void Hide()
		{
			if (m_popup.Visible) m_popup.Hide();
		}

		// ---------------- Keyboard (edit child) ----------------

		/// <summary>Runs before WinForms' key preprocessing: KeePass' ProcessCmdKey would
		/// otherwise see Esc first (and minimise the window, depending on the options).</summary>
		public bool PreFilterMessage(ref Message m)
		{
			if (!m_popup.Visible || (m.HWnd != m_hEdit) || (m_hEdit == IntPtr.Zero)) return false;
			if ((m.Msg != WM_KEYDOWN) && (m.Msg != WM_CHAR) && (m.Msg != 0x0101)) return false;
			Message m2 = m;
			if (!HandleKey(ref m2)) return false;
			return true; // eaten
		}

		private bool HandleKey(ref Message m)
		{
			Keys k = (Keys)((int)m.WParam & 0xFFFF);
			if (m.Msg == 0x0101) // WM_KEYUP of handled keys
				return ((k == Keys.Escape) || (k == Keys.Up) || (k == Keys.Down) || (k == Keys.PageUp) || (k == Keys.PageDown));
			if (m.Msg == WM_CHAR) return (((int)m.WParam == 27) || (((int)m.WParam == 13) && (m_popup.SelectedIndex >= 0)));
			if (m.Msg != WM_KEYDOWN) return false;
			switch (k)
			{
				case Keys.Down: m_popup.MoveSelection(1); return true;
				case Keys.Up: m_popup.MoveSelection(-1); return true;
				case Keys.PageDown: m_popup.MoveSelection(MaxResults); return true;
				case Keys.PageUp: m_popup.MoveSelection(-MaxResults); return true;
				case Keys.Escape: Hide(); return true;
				case Keys.Enter:
					if (m_popup.SelectedIndex < 0) { Hide(); return false; } // KeePass' normal search
					int i = m_popup.SelectedIndex;
					m_cb.BeginInvoke(new MethodInvoker(delegate() { Activate(i); }));
					return true;
				default: return false;
			}
		}

		protected override void WndProc(ref Message m)
		{
			base.WndProc(ref m);
			if (m.Msg == WM_KILLFOCUS)
			{
				// Clicks into the popup don't take the focus (WS_EX_NOACTIVATE)
				m_cb.BeginInvoke(new MethodInvoker(delegate() { if (!m_cb.ContainsFocus) Hide(); }));
			}
		}

		// ---------------- Searching ----------------

		internal sealed class Result
		{
			public PwEntry Entry;
			public string Title, UserName, Path;
			public bool IsShowAll;
			public int Total;
		}

		private static int Score(string strHay, string strNeedle, int nStart, int nContains)
		{
			if (string.IsNullOrEmpty(strHay)) return 0;
			int i = strHay.IndexOf(strNeedle, StringComparison.CurrentCultureIgnoreCase);
			if (i < 0) return 0;
			if (i == 0) return nStart;
			// Word start is almost as good as the start
			char ch = strHay[i - 1];
			if (!char.IsLetterOrDigit(ch)) return (nStart + nContains) / 2;
			return nContains;
		}


		private void UpdateSuggestions()
		{
			string strQuery = (m_cb.Text ?? string.Empty).Trim();
			PwDatabase pd = ((m_mf != null) ? m_mf.ActiveDatabase : null);
			if ((strQuery.Length == 0) || (pd == null) || !pd.IsOpen) { Hide(); return; }

			List<KeyValuePair<int, PwEntry>> l = new List<KeyValuePair<int, PwEntry>>();
			PwGroup pgRecycle = null;
			if (pd.RecycleBinEnabled && !pd.RecycleBinUuid.Equals(PwUuid.Zero))
				pgRecycle = pd.RootGroup.FindGroup(pd.RecycleBinUuid, true);

			string[] vWords = strQuery.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
			foreach (PwEntry pe in pd.RootGroup.GetEntries(true))
			{
				if ((pgRecycle != null) && pe.IsContainedIn(pgRecycle)) continue;

				string strTitle = pe.Strings.ReadSafe(PwDefs.TitleField);
				string strUser = pe.Strings.ReadSafe(PwDefs.UserNameField);
				string strUrl = pe.Strings.ReadSafe(PwDefs.UrlField);
				string strTags = string.Join(" ", pe.Tags.ToArray());
				string strNotes = pe.Strings.ReadSafe(PwDefs.NotesField);

				// Every word has to match somewhere
				int nScore = 0;
				bool bAll = true;
				foreach (string w in vWords)
				{
					int n = Math.Max(Math.Max(Score(strTitle, w, 100, 60), Score(strUser, w, 45, 35)),
						Math.Max(Math.Max(Score(strUrl, w, 40, 30), Score(strTags, w, 40, 30)), Score(strNotes, w, 10, 8)));
					if (n == 0) { bAll = false; break; }
					nScore += n;
				}
				if (!bAll) continue;
				if (pe.Expires && (pe.ExpiryTime <= DateTime.UtcNow)) nScore -= 5;
				l.Add(new KeyValuePair<int, PwEntry>(nScore, pe));
			}

			l.Sort(delegate(KeyValuePair<int, PwEntry> a, KeyValuePair<int, PwEntry> b)
			{
				int c = b.Key.CompareTo(a.Key);
				if (c != 0) return c;
				return string.Compare(a.Value.Strings.ReadSafe(PwDefs.TitleField), b.Value.Strings.ReadSafe(PwDefs.TitleField),
					StringComparison.CurrentCultureIgnoreCase);
			});

			List<Result> lRes = new List<Result>();
			for (int i = 0; (i < l.Count) && (i < MaxResults); ++i)
			{
				PwEntry pe = l[i].Value;
				Result r = new Result();
				r.Entry = pe;
				r.Title = pe.Strings.ReadSafe(PwDefs.TitleField);
				if (r.Title.Length == 0) r.Title = L.NoTitle;
				r.UserName = pe.Strings.ReadSafe(PwDefs.UserNameField);
				r.Path = GroupPath(pe.ParentGroup, pd.RootGroup);
				lRes.Add(r);
			}
			Result rAll = new Result();
			rAll.IsShowAll = true;
			rAll.Total = l.Count;
			lRes.Add(rAll);

			m_popup.SetResults(lRes, pd);
			ShowPopup();
		}

		private static string GroupPath(PwGroup pg, PwGroup pgRoot)
		{
			List<string> l = new List<string>();
			for (PwGroup g = pg; (g != null) && (g != pgRoot); g = g.ParentGroup) l.Insert(0, g.Name);
			if (l.Count == 0) return ((pgRoot != null) ? pgRoot.Name : string.Empty);
			return string.Join(" \u203A ", l.ToArray());
		}

		private void ShowPopup()
		{
			Control cHost = m_cb;
			Point pt = cHost.PointToScreen(new Point(0, cHost.Height + (int)(4 * m_popup.UiScale)));
			int w = Math.Max(cHost.Width, (int)(420 * m_popup.UiScale));
			m_popup.ShowAt(pt, w, m_mf);
		}

		// ---------------- Actions ----------------

		internal void Activate(int iIndex)
		{
			Result r = m_popup.GetResult(iIndex);
			if (r == null) return;
			Hide();
			if (r.IsShowAll) { RunKeePassSearch(); return; }
			NavigateTo(r.Entry);
		}

		private void RunKeePassSearch()
		{
			try
			{
				MethodInfo mi = typeof(MainForm).GetMethod("OnQuickFindKeyDown", BindingFlags.Instance | BindingFlags.NonPublic);
				if (mi != null) mi.Invoke(m_mf, new object[] { m_cb, new KeyEventArgs(Keys.Enter) });
			}
			catch (Exception ex) { Log.Error("QuickSearch.RunKeePassSearch", ex); }
		}

		private void NavigateTo(PwEntry pe)
		{
			if ((pe == null) || (pe.ParentGroup == null)) return;
			try
			{
				m_bSuppress = true;
				PwGroup pg = pe.ParentGroup;
				m_mf.UpdateUI(false, null, true, pg, true, pg, false);
				PwObjectList<PwEntry> l = new PwObjectList<PwEntry>();
				l.Add(pe);
				MethodInfo miSel = typeof(MainForm).GetMethod("SelectEntries", BindingFlags.Instance | BindingFlags.NonPublic, null,
					new Type[] { typeof(PwObjectList<PwEntry>), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, null);
				if (miSel != null) miSel.Invoke(m_mf, new object[] { l, true, true, true, true }); // ... bEnsureVisible, bUpdateUIState
				else { m_mf.SelectEntries(l, true, true); m_mf.EnsureVisibleEntry(pe.Uuid); }

				// Keyboard goes on in the entry list (Enter opens, Ctrl+C copies ...)
				FieldInfo fiLv = typeof(MainForm).GetField("m_lvEntries", BindingFlags.Instance | BindingFlags.NonPublic);
				Control lv = ((fiLv != null) ? (fiLv.GetValue(m_mf) as Control) : null);
				if ((lv != null) && lv.CanFocus) lv.Focus();
			}
			catch (Exception ex) { Log.Error("QuickSearch.NavigateTo", ex); }
			finally { m_bSuppress = false; }
		}

		public void OnThemeChanged() { m_popup.Invalidate(); }

		// ===================== Popup window =====================

		private sealed class SuggestPopup : Form
		{
			private readonly QuickSearch m_owner;
			private List<Result> m_l = new List<Result>();
			private PwDatabase m_pd = null;
			private int m_iSel = -1;
			private int m_iHot = -1;
			public readonly float UiScale;

			private const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x00000080, WS_EX_TOPMOST = 0x00000008;
			private const int CS_DROPSHADOW = 0x00020000;
			private const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;

			public SuggestPopup(QuickSearch owner)
			{
				m_owner = owner;
				FormBorderStyle = FormBorderStyle.None;
				ShowInTaskbar = false;
				StartPosition = FormStartPosition.Manual;
				SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
					ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
				using (Graphics g = CreateGraphics()) { UiScale = g.DpiX / 96.0f; }
				Font = Theme.UiFont(9.0f, FontStyle.Regular);
			}

			[DllImport("user32.dll")]
			private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hAfter, int x, int y, int cx, int cy, uint uFlags);

			protected override bool ShowWithoutActivation { get { return true; } }

			protected override CreateParams CreateParams
			{
				get
				{
					CreateParams cp = base.CreateParams;
					cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW; // owned by KeePass: above it, not above other apps
					cp.ClassStyle |= CS_DROPSHADOW;
					return cp;
				}
			}

			protected override void WndProc(ref Message m)
			{
				if (m.Msg == WM_MOUSEACTIVATE) { m.Result = new IntPtr(MA_NOACTIVATE); return; }
				base.WndProc(ref m);
			}

			private int RowH { get { return (int)(44 * UiScale); } }
			private int AllH { get { return (int)(36 * UiScale); } }
			private int Pad { get { return (int)(4 * UiScale); } }

			public int SelectedIndex { get { return m_iSel; } }

			public Result GetResult(int i) { return (((i >= 0) && (i < m_l.Count)) ? m_l[i] : null); }

			public void SetResults(List<Result> l, PwDatabase pd)
			{
				m_l = l;
				m_pd = pd;
				m_iSel = -1; // as in WinUI: Enter submits the query (KeePass search) unless a suggestion is selected
				m_iHot = -1;
				Invalidate();
			}

			public void ShowAt(Point pt, int w, Form fOwner)
			{
				int h = 2 * Pad;
				foreach (Result r in m_l) h += (r.IsShowAll ? AllH : RowH);
				Rectangle rScreen = Screen.FromPoint(pt).WorkingArea;
				if (pt.X + w > rScreen.Right) pt.X = Math.Max(rScreen.Left, rScreen.Right - w);
				Bounds = new Rectangle(pt, new Size(w, h));
				if (TopMost != fOwner.TopMost) TopMost = fOwner.TopMost; // KeePass "Always on top"
				if (!Visible)
				{
					if (Owner != fOwner) Owner = fOwner;
					Show();
					Native.SetRoundCorners(Handle);
				}
				SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // HWND_TOP, no size/move/activate: above the owner
				Invalidate();
			}

			public void MoveSelection(int d)
			{
				if (m_l.Count == 0) return;
				int i = m_iSel + d;
				if (i < -1) i = -1; // -1: back to the text (Enter = KeePass search)
				if (i >= m_l.Count) i = m_l.Count - 1;
				m_iSel = i;
				Invalidate();
			}

			private Rectangle RowRect(int i)
			{
				int y = Pad;
				for (int j = 0; j < i; ++j) y += (m_l[j].IsShowAll ? AllH : RowH);
				return new Rectangle(Pad, y, Width - 2 * Pad, (m_l[i].IsShowAll ? AllH : RowH));
			}

			private int HitTest(Point pt)
			{
				for (int i = 0; i < m_l.Count; ++i) { if (RowRect(i).Contains(pt)) return i; }
				return -1;
			}

			protected override void OnMouseMove(MouseEventArgs e)
			{
				base.OnMouseMove(e);
				int i = HitTest(e.Location);
				if (i != m_iHot) { m_iHot = i; Invalidate(); }
			}

			protected override void OnMouseLeave(EventArgs e)
			{
				base.OnMouseLeave(e);
				m_iHot = -1; Invalidate();
			}

			protected override void OnMouseDown(MouseEventArgs e)
			{
				base.OnMouseDown(e);
				if (e.Button != MouseButtons.Left) return;
				int i = HitTest(e.Location);
				if (i >= 0) m_owner.Activate(i);
			}

			private Image EntryIcon(PwEntry pe, int nPx)
			{
				try
				{
					if (!pe.CustomIconUuid.Equals(PwUuid.Zero) && (m_pd != null))
					{
						Image img = m_pd.GetCustomIcon(pe.CustomIconUuid, nPx, nPx);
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

			protected override void OnPaint(PaintEventArgs e)
			{
				try { PaintList(e.Graphics); }
				catch (Exception ex) { Log.Error("QuickSearch.Paint", ex); }
			}

			private void PaintList(Graphics g)
			{
				Palette p = Theme.P;
				float s = UiScale;
				g.Clear(p.Flyout);
				using (Pen pen = new Pen(p.IsDark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(215, 215, 215)))
					g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
				g.SmoothingMode = SmoothingMode.AntiAlias;

				TextFormatFlags tf = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
					TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;

				using (Font fTitle = Theme.UiFont(9.5f, FontStyle.Regular))
				{
					using (Font fSmall = Theme.UiFont(8.0f, FontStyle.Regular))
					{
						for (int i = 0; i < m_l.Count; ++i)
						{
							Result r = m_l[i];
							Rectangle rc = RowRect(i);
							bool bSel = (i == m_iSel);
							bool bHot = (i == m_iHot);

							if (r.IsShowAll)
							{
								using (Pen pen = new Pen(p.StrokeSubtle)) { g.DrawLine(pen, 0, rc.Y, Width, rc.Y); }
							}
							if (bSel || bHot)
							{
								Rectangle rPill = new Rectangle(rc.X, rc.Y + (int)(2 * s), rc.Width, rc.Height - (int)(4 * s));
								Theme.FillRound(g, (bSel ? p.Selected : p.SubtleHover), rPill, 4 * s);
								if (bSel)
								{
									float hBar = rPill.Height * 0.45f;
									Theme.FillRound(g, p.Accent, new RectangleF(rPill.X, rPill.Y + (rPill.Height - hBar) / 2.0f, 3 * s, hBar), 1.5f * s);
								}
							}

							if (r.IsShowAll)
							{
								string strAll = ((r.Total == 0) ? L.NothingFound : (L.AllResults + " (" + r.Total.ToString() + ")"));
								int xA = rc.X + (int)(14 * s);
								if (Theme.HasIconFont)
								{
									using (Font fI = Theme.IconFont(9.0f))
										Theme.DrawIconGlyph(g, Glyph.Search, fI, p.TextSecondary, new Rectangle(xA, rc.Y, (int)(20 * s), rc.Height));
									xA += (int)(30 * s);
								}
								TextRenderer.DrawText(g, strAll, Font, new Rectangle(xA, rc.Y, rc.Right - xA - (int)(70 * s), rc.Height), p.TextSecondary, tf);
								TextRenderer.DrawText(g, "Enter", fSmall, new Rectangle(rc.Right - (int)(70 * s), rc.Y, (int)(60 * s), rc.Height),
									p.TextTertiary, tf | TextFormatFlags.Right);
								continue;
							}

							int dIcon = (int)(20 * s);
							int xIcon = rc.X + (int)(12 * s);
							Image img = EntryIcon(r.Entry, dIcon);
							if (img != null)
							{
								g.InterpolationMode = InterpolationMode.HighQualityBicubic;
								g.DrawImage(img, new Rectangle(xIcon, rc.Y + (rc.Height - dIcon) / 2, dIcon, dIcon));
							}

							int xText = xIcon + dIcon + (int)(12 * s);
							int wPath = Math.Min((int)(160 * s), rc.Width / 3);
							int wText = rc.Right - xText - wPath - (int)(12 * s);
							int hT = fTitle.Height, hS = fSmall.Height;
							int yT = rc.Y + (rc.Height - hT - hS) / 2;
							bool bExpired = (r.Entry.Expires && (r.Entry.ExpiryTime <= DateTime.UtcNow));
							TextRenderer.DrawText(g, r.Title, fTitle, new Rectangle(xText, yT, wText, hT), (bExpired ? p.TextTertiary : p.Text), tf);
							if (r.UserName.Length > 0)
								TextRenderer.DrawText(g, r.UserName, fSmall, new Rectangle(xText, yT + hT, wText, hS), p.TextSecondary, tf);
							TextRenderer.DrawText(g, r.Path, fSmall, new Rectangle(rc.Right - wPath - (int)(10 * s), rc.Y, wPath, rc.Height),
								p.TextTertiary, tf | TextFormatFlags.Right);
						}
					}
				}

				if (m_l.Count == 1) // only the "all results" row: nothing found
				{
					// The row itself says "(0)"; nothing else to draw
				}
			}
		}
	}
}
