using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FluentBox
{
	/// <summary>
	/// The toolbar quick search (a ComboBox) painted as a WinUI AutoSuggestBox:
	/// one rounded field, padded text, search glyph instead of the drop-down arrow
	/// (clicking it still opens the search history), accent bottom line while focused.
	/// The combo box itself is kept, so KeePass' search behaviour stays the same.
	/// </summary>
	internal sealed class SearchBoxPainter : NativeWindow
	{
		[StructLayout(LayoutKind.Sequential)]
		private struct COMBOBOXINFO
		{
			public int cbSize;
			public Native.RECT rcItem;
			public Native.RECT rcButton;
			public int stateButton;
			public IntPtr hwndCombo;
			public IntPtr hwndItem;
			public IntPtr hwndList;
		}

		[DllImport("user32.dll")]
		private static extern bool GetComboBoxInfo(IntPtr hwndCombo, ref COMBOBOXINFO pcbi);
		[DllImport("user32.dll")]
		private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hAfter, int x, int y, int cx, int cy, uint uFlags);
		[DllImport("user32.dll")]
		private static extern bool GetWindowRect(IntPtr hWnd, out Native.RECT r);
		[DllImport("user32.dll")]
		private static extern bool ScreenToClient(IntPtr hWnd, ref Point pt);

		[DllImport("user32.dll")]
		private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
		private const int EM_SETMARGINS = 0x00D3;
		private const int EC_LEFTMARGIN = 0x0001, EC_RIGHTMARGIN = 0x0002;
		private const int WM_SIZE = 0x0005;
		private const int WM_WINDOWPOSCHANGED = 0x0047;
		private const int WM_SETFONT = 0x0030;
		private const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

		private readonly ComboBox m_cb;
		private bool m_bHot = false;
		private bool m_bInLayout = false;

		public SearchBoxPainter(ComboBox cb)
		{
			m_cb = cb;
			if (cb.IsHandleCreated) { AssignHandle(cb.Handle); LayoutEdit(); }
			cb.HandleCreated += OnHandleCreated;
			cb.HandleDestroyed += OnHandleDestroyed;
			cb.GotFocus += OnStateChanged;
			cb.LostFocus += OnStateChanged;
			cb.Enter += OnStateChanged;
			cb.Leave += OnStateChanged;
			cb.EnabledChanged += OnStateChanged;
			cb.MouseEnter += OnMouseEnter;
			cb.MouseLeave += OnMouseLeave;
		}

		public void Detach()
		{
			HookEditCentering(IntPtr.Zero);
			m_cb.HandleCreated -= OnHandleCreated;
			m_cb.HandleDestroyed -= OnHandleDestroyed;
			m_cb.GotFocus -= OnStateChanged;
			m_cb.LostFocus -= OnStateChanged;
			m_cb.Enter -= OnStateChanged;
			m_cb.Leave -= OnStateChanged;
			m_cb.EnabledChanged -= OnStateChanged;
			if (m_hbrDisabled != IntPtr.Zero) { DeleteObject(m_hbrDisabled); m_hbrDisabled = IntPtr.Zero; }
			m_cb.MouseEnter -= OnMouseEnter;
			m_cb.MouseLeave -= OnMouseLeave;
			ReleaseHandle();
			m_cb.Invalidate();
		}

		private void OnHandleCreated(object sender, EventArgs e) { ReleaseHandle(); AssignHandle(m_cb.Handle); LayoutEdit(); RestoreCue(); ApplyFieldHeight(); }

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern IntPtr SendMessage(IntPtr hWnd, int msg, System.Text.StringBuilder wParam, IntPtr lParam);
		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
		private const int CB_SETCUEBANNER = 0x1703, CB_GETCUEBANNER = 0x1704;
		private string m_strCue = null;

		private string GetCue()
		{
			if (!m_cb.IsHandleCreated) return m_strCue;
			System.Text.StringBuilder sb = new System.Text.StringBuilder(256);
			SendMessage(m_cb.Handle, CB_GETCUEBANNER, sb, new IntPtr(sb.Capacity));
			return ((sb.Length > 0) ? sb.ToString() : m_strCue);
		}

		private void RestoreCue()
		{
			if (!string.IsNullOrEmpty(m_strCue) && m_cb.IsHandleCreated)
				SendMessage(m_cb.Handle, CB_SETCUEBANNER, IntPtr.Zero, m_strCue);
		}
		private void OnHandleDestroyed(object sender, EventArgs e) { ReleaseHandle(); }
		private void OnMouseEnter(object sender, EventArgs e) { m_bHot = true; OnStateChanged(sender, e); }
		private void OnMouseLeave(object sender, EventArgs e)
		{
			// The edit child gets its own enter/leave: only "leave" when the cursor is really outside
			Point pt = m_cb.PointToClient(Cursor.Position);
			m_bHot = m_cb.ClientRectangle.Contains(pt);
			OnStateChanged(sender, e);
		}

		private bool IsFocused { get { return (m_cb.Focused || m_cb.ContainsFocus); } }

		/// <summary>WinUI text boxes get a lighter / darker fill while focused.</summary>
		private Color FillColor
		{
			get
			{
				Palette p = Theme.P;
				if (IsFocused) return (p.IsDark ? Color.FromArgb(31, 31, 31) : Color.White);
				return (m_bHot ? p.ControlFillHover : p.ControlFill);
			}
		}

		private void OnStateChanged(object sender, EventArgs e)
		{
			Color clr = FillColor;
			if (m_cb.BackColor != clr) m_cb.BackColor = clr; // colours the edit child (WM_CTLCOLOREDIT)
			m_cb.Invalidate();
		}

		private const int CB_SETITEMHEIGHT = 0x0153;
		private int m_hField = 0;

		/// <summary>Height of the whole field (the selection field of the combo box is resized).</summary>
		public void SetFieldHeight(int h)
		{
			m_hField = h;
			ApplyFieldHeight();
		}

		private void ApplyFieldHeight()
		{
			if (m_hField <= 0) return;
			// WinForms sizes a DropDown combo box by its font; with OwnerDrawFixed the
			// height follows ItemHeight instead (the history list is painted by OnDrawItem)
			int hItem = Math.Max(m_cb.Font.Height, m_hField - 6);
			if (m_cb.DrawMode != DrawMode.OwnerDrawFixed)
			{
				m_strCue = GetCue(); // set by KeePass once; lost when the handle is recreated
				m_cb.DrawItem -= OnDrawItem;
				m_cb.DrawItem += OnDrawItem;
				m_cb.DrawMode = DrawMode.OwnerDrawFixed; // recreates the handle
			}
			if (m_cb.ItemHeight != hItem) m_cb.ItemHeight = hItem;
			LayoutEdit();
			m_cb.Invalidate();
		}

		/// <summary>Search history drop-down items.</summary>
		private void OnDrawItem(object sender, DrawItemEventArgs e)
		{
			if (e.Index < 0) return; // the selection field is covered by the edit
			Palette p = Theme.P;
			Graphics g = e.Graphics;
			float s = g.DpiX / 96.0f;
			bool bSel = ((e.State & DrawItemState.Selected) != 0);
			using (SolidBrush br = new SolidBrush(p.Flyout)) { g.FillRectangle(br, e.Bounds); }
			if (bSel)
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				Rectangle r = new Rectangle(e.Bounds.X + (int)(3 * s), e.Bounds.Y + (int)(1 * s), e.Bounds.Width - (int)(6 * s), e.Bounds.Height - (int)(2 * s));
				Theme.FillRound(g, p.SubtleHover, r, 4 * s);
			}
			string str = m_cb.GetItemText(m_cb.Items[e.Index]);
			int x = e.Bounds.X + (int)(10 * s);
			if (Theme.HasIconFont)
			{
				using (Font fI = Theme.IconFont(8.0f))
					Theme.DrawIconGlyph(g, "\uE81C", fI, p.TextSecondary, new Rectangle(x, e.Bounds.Y, (int)(16 * s), e.Bounds.Height)); // history
				x += (int)(26 * s);
			}
			TextRenderer.DrawText(g, str, m_cb.Font, new Rectangle(x, e.Bounds.Y, e.Bounds.Right - x - (int)(6 * s), e.Bounds.Height), p.Text,
				TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
		}

		[StructLayout(LayoutKind.Sequential)]
		private struct WINDOWPOS
		{
			public IntPtr hwnd, hwndInsertAfter;
			public int x, y, cx, cy;
			public uint flags;
		}

		/// <summary>The combo box re-positions its edit child at the top of the field;
		/// this keeps it vertically centred whatever the combo box does.</summary>
		private sealed class EditCentering : NativeWindow
		{
			private readonly ComboBox m_cb;
			public EditCentering(ComboBox cb, IntPtr hEdit) { m_cb = cb; AssignHandle(hEdit); }

			protected override void WndProc(ref Message m)
			{
				if ((m.Msg == 0x0046) && (m.LParam != IntPtr.Zero)) // WM_WINDOWPOSCHANGING
				{
					WINDOWPOS wp = (WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(WINDOWPOS));
					if ((wp.flags & 0x3) == 0) // neither SWP_NOSIZE nor SWP_NOMOVE
					{
						int hEdit = m_cb.Font.Height + 2;
						int hClient = m_cb.ClientSize.Height;
						if (hClient > hEdit + 2)
						{
							wp.y = (hClient - hEdit) / 2;
							wp.cy = hEdit;
							Marshal.StructureToPtr(wp, m.LParam, false);
						}
					}
				}
				base.WndProc(ref m);
			}
		}
		private EditCentering m_editCentering = null;

		private void HookEditCentering(IntPtr hEdit)
		{
			if ((m_editCentering != null) && (m_editCentering.Handle == hEdit)) return;
			if (m_editCentering != null) { m_editCentering.ReleaseHandle(); m_editCentering = null; }
			if (hEdit != IntPtr.Zero) m_editCentering = new EditCentering(m_cb, hEdit);
		}

		private COMBOBOXINFO GetInfo()
		{
			COMBOBOXINFO ci = new COMBOBOXINFO();
			ci.cbSize = Marshal.SizeOf(typeof(COMBOBOXINFO));
			if (!m_cb.IsHandleCreated || !GetComboBoxInfo(m_cb.Handle, ref ci)) ci.hwndItem = IntPtr.Zero;
			return ci;
		}

		private float S { get { using (Graphics g = m_cb.CreateGraphics()) { return g.DpiX / 96.0f; } } }

		/// <summary>Moves the edit child: left padding, vertically centred, up to the glyph.</summary>
		private void LayoutEdit()
		{
			if (m_bInLayout || !m_cb.IsHandleCreated) return;
			COMBOBOXINFO ci = GetInfo();
			if (ci.hwndItem == IntPtr.Zero) return;

			m_bInLayout = true;
			try
			{
				// The combo box keeps its edit child where it wants it: pad the text inside the edit
				float s = S;
				int xEdit = ci.rcItem.Left;
				int nLeft = Math.Max(0, (int)(10 * s) - xEdit);
				SendMessage(ci.hwndItem, EM_SETMARGINS, new IntPtr(EC_LEFTMARGIN | EC_RIGHTMARGIN), new IntPtr(nLeft & 0xFFFF));

				// Single-line edits draw the text at the top: keep the edit itself vertically centred
				HookEditCentering(ci.hwndItem);
				int hEdit = m_cb.Font.Height + 2;
				int y = (m_cb.ClientSize.Height - hEdit) / 2;
				Native.RECT rw; GetWindowRect(ci.hwndItem, out rw);
				Point ptE = new Point(rw.Left, rw.Top); ScreenToClient(m_cb.Handle, ref ptE);
				if ((ptE.Y != y) || ((rw.Bottom - rw.Top) != hEdit))
					SetWindowPos(ci.hwndItem, IntPtr.Zero, ptE.X, y, rw.Right - rw.Left, hEdit, SWP_NOZORDER | SWP_NOACTIVATE);
			}
			catch (Exception) { }
			finally { m_bInLayout = false; }
		}

		[DllImport("gdi32.dll")] private static extern int SetBkColor(IntPtr hdc, int clr);
		[DllImport("gdi32.dll")] private static extern int SetTextColor(IntPtr hdc, int clr);
		[DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(int clr);
		[DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
		private IntPtr m_hbrDisabled = IntPtr.Zero;
		private Color m_clrBrDisabled = Color.Empty;

		/// <summary>A disabled edit asks for WM_CTLCOLORSTATIC and would get the system grey.</summary>
		private IntPtr DisabledEditBrush(IntPtr hdc)
		{
			Palette p = Theme.P;
			Color clr = p.ControlFill;
			if ((m_hbrDisabled == IntPtr.Zero) || (m_clrBrDisabled != clr))
			{
				if (m_hbrDisabled != IntPtr.Zero) DeleteObject(m_hbrDisabled);
				m_hbrDisabled = CreateSolidBrush(ColorTranslator.ToWin32(clr));
				m_clrBrDisabled = clr;
			}
			SetBkColor(hdc, ColorTranslator.ToWin32(clr));
			SetTextColor(hdc, ColorTranslator.ToWin32(p.TextDisabled));
			return m_hbrDisabled;
		}

		protected override void WndProc(ref Message m)
		{
			if ((m.Msg == 0x0138) && !m_cb.Enabled) // WM_CTLCOLORSTATIC from the disabled edit
			{
				m.Result = DisabledEditBrush(m.WParam);
				return;
			}
			if (m.Msg == Native.WM_PAINT)
			{
				Native.PAINTSTRUCT ps;
				IntPtr hdc = Native.BeginPaint(m.HWnd, out ps);
				try
				{
					Rectangle rc = m_cb.ClientRectangle;
					if ((rc.Width > 0) && (rc.Height > 0))
					{
						using (Graphics gScreen = Graphics.FromHdc(hdc))
						{
							using (BufferedGraphics bg = BufferedGraphicsManager.Current.Allocate(gScreen, rc))
							{
								PaintBox(bg.Graphics, rc);
								bg.Render(gScreen);
							}
						}
					}
				}
				catch (Exception ex) { Log.Error("SearchBoxPainter", ex); }
				finally { Native.EndPaint(m.HWnd, ref ps); }
				m.Result = IntPtr.Zero;
				return;
			}
			if (m.Msg == Native.WM_ERASEBKGND) { m.Result = new IntPtr(1); return; }

			base.WndProc(ref m);

			if ((m.Msg == WM_SIZE) || (m.Msg == WM_WINDOWPOSCHANGED) || (m.Msg == WM_SETFONT))
				LayoutEdit();
		}

		private static Color ParentBack(Control c)
		{
			for (Control p = c.Parent; p != null; p = p.Parent)
			{
				if (p.BackColor.A == 255) return p.BackColor;
			}
			return Theme.P.WindowBase;
		}

		private void PaintBox(Graphics g, Rectangle rc)
		{
			Palette p = Theme.P;
			float s = g.DpiX / 96.0f;
			bool bFocused = IsFocused;
			float r = 4.0f * s;

			g.Clear(ParentBack(m_cb));
			g.SmoothingMode = SmoothingMode.AntiAlias;
			RectangleF rf = new RectangleF(rc.X + 0.5f, rc.Y + 0.5f, rc.Width - 1.0f, rc.Height - 1.0f);
			Theme.FillRound(g, FillColor, rf, r);
			Theme.DrawRound(g, p.ControlStroke, rf, r);

			g.SmoothingMode = SmoothingMode.None;
			if (bFocused)
			{
				using (SolidBrush br = new SolidBrush(p.Accent))
					g.FillRectangle(br, new RectangleF(r / 2.0f, rc.Height - 2.0f * s, rc.Width - r, 2.0f * s));
			}
			else
			{
				using (Pen pen = new Pen(Palette.Blend(p.ControlStroke, (p.IsDark ? p.Text : Color.Black), 0.25)))
					g.DrawLine(pen, r, rc.Height - 1, rc.Width - 1 - r, rc.Height - 1);
			}

			// Search glyph where the drop-down button is (click opens the history as before)
			COMBOBOXINFO ci = GetInfo();
			Rectangle rBtn = Rectangle.FromLTRB(ci.rcButton.Left, rc.Top, ci.rcButton.Right, rc.Bottom);
			if (rBtn.Width <= 0) rBtn = new Rectangle(rc.Right - (int)(28 * s), rc.Top, (int)(28 * s), rc.Height);
			rBtn = new Rectangle(rBtn.X, rBtn.Y, rBtn.Width - (int)(3 * s), rBtn.Height);
			if (ci.stateButton == 0x8 /* STATE_SYSTEM_PRESSED */)
				Theme.FillRound(g, p.SubtlePressed, Rectangle.Inflate(rBtn, -(int)(2 * s), -(int)(4 * s)), 4 * s);
			if (Theme.HasIconFont)
			{
				using (Font fI = Theme.IconFont(10.0f))
					Theme.DrawIconGlyph(g, Glyph.Search, fI, (m_cb.Enabled ? p.TextSecondary : p.TextDisabled), rBtn);
			}
		}
	}
}
