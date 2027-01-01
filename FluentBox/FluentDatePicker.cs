using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FluentBox
{
	/// <summary>
	/// WinUI CalendarDatePicker in place of a native DateTimePicker (which ignores colours
	/// and has an old-style drop-down month calendar). The native picker stays in the form,
	/// hidden: KeePass keeps reading and writing its Value / Enabled, this control mirrors them.
	/// </summary>
	internal sealed class FluentDatePicker : Control
	{
		private sealed class Marker { }
		private static readonly ConditionalWeakTable<DateTimePicker, Marker> g_cwt = new ConditionalWeakTable<DateTimePicker, Marker>();

		private readonly DateTimePicker m_dtp;
		private bool m_bHot = false;
		private ToolStripDropDown m_dd = null;
		private DateTime m_dtClosed = DateTime.MinValue;

		public static void Attach(DateTimePicker dtp)
		{
			if ((dtp == null) || dtp.ShowCheckBox || dtp.ShowUpDown) return;
			Marker t;
			if (g_cwt.TryGetValue(dtp, out t)) return;
			g_cwt.Add(dtp, new Marker());

			// Not while the parent's control collection is being enumerated
			MethodInvoker fn = delegate()
			{
				try
				{
					if ((dtp.Parent == null) || dtp.IsDisposed) return;
					FluentDatePicker fdp = new FluentDatePicker(dtp);
					Control p = dtp.Parent;
					p.Controls.Add(fdp);
					p.Controls.SetChildIndex(fdp, p.Controls.GetChildIndex(dtp));
					dtp.Visible = false;
				}
				catch (Exception ex) { Log.Error("FluentDatePicker", ex); }
			};
			if (dtp.IsHandleCreated) dtp.BeginInvoke(fn);
			else
			{
				EventHandler eh = null;
				eh = delegate(object sender, EventArgs e) { dtp.HandleCreated -= eh; dtp.BeginInvoke(fn); };
				dtp.HandleCreated += eh;
			}
		}

		private FluentDatePicker(DateTimePicker dtp)
		{
			m_dtp = dtp;
			SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
			this.Bounds = dtp.Bounds;
			this.Anchor = dtp.Anchor;
			this.Dock = dtp.Dock;
			this.TabIndex = dtp.TabIndex;
			this.TabStop = dtp.TabStop;
			this.Font = dtp.Font;
			this.Enabled = dtp.Enabled;
			this.AccessibleName = dtp.AccessibleName;
			this.Cursor = Cursors.Hand;

			dtp.EnabledChanged += delegate(object sender, EventArgs e) { this.Enabled = m_dtp.Enabled; Invalidate(); };
			dtp.ValueChanged += delegate(object sender, EventArgs e) { Invalidate(); };
			dtp.LocationChanged += delegate(object sender, EventArgs e) { this.Bounds = m_dtp.Bounds; };
			dtp.SizeChanged += delegate(object sender, EventArgs e) { this.Bounds = m_dtp.Bounds; };
			dtp.VisibleChanged += delegate(object sender, EventArgs e) { if (m_dtp.Visible) m_dtp.Visible = false; };
			dtp.Disposed += delegate(object sender, EventArgs e) { Dispose(); };
		}

		private float S { get { using (Graphics g = CreateGraphics()) { return g.DpiX / 96.0f; } } }

		internal static bool FormatHasTime(DateTimePicker dtp)
		{
			if (dtp.Format == DateTimePickerFormat.Time) return true;
			if (dtp.Format != DateTimePickerFormat.Custom) return false;
			string f = (dtp.CustomFormat ?? string.Empty);
			return ((f.IndexOf('H') >= 0) || (f.IndexOf('h') >= 0) || (f.IndexOf('m') >= 0));
		}

		private string DisplayText()
		{
			DateTime dt = m_dtp.Value;
			try
			{
				switch (m_dtp.Format)
				{
					case DateTimePickerFormat.Long: return dt.ToLongDateString();
					case DateTimePickerFormat.Short: return dt.ToShortDateString();
					case DateTimePickerFormat.Time: return dt.ToLongTimeString();
					default:
						return (string.IsNullOrEmpty(m_dtp.CustomFormat) ? dt.ToString() : dt.ToString(m_dtp.CustomFormat));
				}
			}
			catch (Exception) { return dt.ToString(); }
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

		protected override void OnPaint(PaintEventArgs e)
		{
			try { PaintBox(e); }
			catch (Exception ex) { Log.Error("FluentDatePicker.OnPaint", ex); }
		}

		private void PaintBox(PaintEventArgs e)
		{
			Graphics g = e.Graphics;
			Palette p = Theme.P;
			float s = g.DpiX / 96.0f;
			Rectangle rc = ClientRectangle;
			bool bOpen = (m_dd != null);

			g.Clear(ParentBack(this));
			g.SmoothingMode = SmoothingMode.AntiAlias;
			RectangleF rf = new RectangleF(0.5f, 0.5f, rc.Width - 1.0f, rc.Height - 1.0f);
			float r = 4.0f * s;
			Color clrFill = (!Enabled ? Palette.Blend(p.ControlFill, ParentBack(this), 0.4) :
				((m_bHot || bOpen) ? p.ControlFillHover : p.ControlFill));
			Theme.FillRound(g, clrFill, rf, r);
			Theme.DrawRound(g, (Enabled ? p.ControlStroke : p.StrokeSubtle), rf, r);

			g.SmoothingMode = SmoothingMode.None;
			if (Enabled)
			{
				if (Focused || bOpen)
				{
					using (SolidBrush br = new SolidBrush(p.Accent))
						g.FillRectangle(br, new RectangleF(r / 2.0f, rc.Height - 2.0f * s, rc.Width - r, 2.0f * s));
				}
				else
				{
					using (Pen pen = new Pen(Palette.Blend(p.ControlStroke, (p.IsDark ? p.Text : Color.Black), 0.25)))
						g.DrawLine(pen, r, rc.Height - 1, rc.Width - 1 - r, rc.Height - 1);
				}
			}

			Color clrText = (Enabled ? p.Text : p.TextDisabled);
			int wGlyph = (int)(32 * s);
			Rectangle rText = new Rectangle((int)(10 * s), 0, Math.Max(0, rc.Width - wGlyph - (int)(10 * s)), rc.Height);
			TextRenderer.DrawText(g, DisplayText(), Font, rText, clrText, TextFormatFlags.VerticalCenter |
				TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

			if (Theme.HasIconFont)
			{
				using (Font fI = Theme.IconFont(10.0f))
				{
					Theme.DrawIconGlyph(g, "\uE787", fI, (Enabled ? p.TextSecondary : p.TextDisabled),
						new Rectangle(rc.Width - wGlyph, 0, wGlyph - (int)(4 * s), rc.Height));
				}
			}
		}

		protected override void OnMouseEnter(EventArgs e) { m_bHot = true; Invalidate(); base.OnMouseEnter(e); }
		protected override void OnMouseLeave(EventArgs e) { m_bHot = false; Invalidate(); base.OnMouseLeave(e); }
		protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
		protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
		protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

		protected override void OnMouseDown(MouseEventArgs e)
		{
			base.OnMouseDown(e);
			if (e.Button != MouseButtons.Left) return;
			Focus();
			// A click on the box while the flyout is open closes it (the flyout closes first)
			if ((DateTime.UtcNow - m_dtClosed).TotalMilliseconds < 250) return;
			ShowFlyout();
		}

		protected override bool IsInputKey(Keys keyData)
		{
			Keys k = (keyData & Keys.KeyCode);
			if ((k == Keys.Up) || (k == Keys.Down)) return true;
			return base.IsInputKey(keyData);
		}

		protected override void OnKeyDown(KeyEventArgs e)
		{
			base.OnKeyDown(e);
			if ((e.KeyCode == Keys.F4) || (e.Alt && (e.KeyCode == Keys.Down)) || (e.KeyCode == Keys.Space))
			{
				ShowFlyout(); e.Handled = true; e.SuppressKeyPress = true;
			}
			else if (e.KeyCode == Keys.Up) { SetValue(m_dtp.Value.AddDays(1)); e.Handled = true; }
			else if (e.KeyCode == Keys.Down) { SetValue(m_dtp.Value.AddDays(-1)); e.Handled = true; }
		}

		internal void SetValue(DateTime dt)
		{
			if (dt < m_dtp.MinDate) dt = m_dtp.MinDate;
			if (dt > m_dtp.MaxDate) dt = m_dtp.MaxDate;
			m_dtp.Value = dt;
			Invalidate();
		}

		private void ShowFlyout()
		{
			if (!Enabled || (m_dd != null)) return;

			CalendarPanel cp = new CalendarPanel(this, m_dtp, FormatHasTime(m_dtp), S);
			ToolStripControlHost h = new ToolStripControlHost(cp);
			h.Margin = Padding.Empty;
			h.Padding = Padding.Empty;
			h.AutoSize = false;
			h.Size = cp.Size;

			ToolStripDropDown dd = new ToolStripDropDown();
			dd.Padding = Padding.Empty;
			dd.AutoSize = true;
			dd.Items.Add(h);
			dd.Closed += delegate(object sender, ToolStripDropDownClosedEventArgs e)
			{
				m_dd = null;
				m_dtClosed = DateTime.UtcNow;
				Invalidate();
				dd.BeginInvoke(new MethodInvoker(delegate() { dd.Dispose(); }));
			};
			m_dd = dd;
			Invalidate();

			// Below the box, or above if there is no room
			Point pt = new Point(0, Height + (int)(2 * S));
			Rectangle rScreen = Screen.FromControl(this).WorkingArea;
			Point ptScreen = PointToScreen(pt);
			if (ptScreen.Y + cp.Height > rScreen.Bottom) pt = new Point(0, -cp.Height - (int)(2 * S));
			dd.Show(this, pt);
			Native.SetRoundCorners(dd.Handle);
			cp.Focus();
		}

		internal void CloseFlyout()
		{
			if (m_dd != null) m_dd.Close(ToolStripDropDownCloseReason.ItemClicked);
			Focus();
		}

		// ===================== Flyout: month calendar + optional time =====================

		private sealed class CalendarPanel : Control
		{
			private readonly FluentDatePicker m_owner;
			private readonly DateTimePicker m_dtp;
			private readonly bool m_bTime;
			private readonly float m_s;
			private DateTime m_dtMonth;      // first day of the shown month
			private DateTime m_dtSel;        // selected date and time (not yet committed if m_bTime)
			private Point m_ptHot = new Point(-1, -1);
			private readonly CultureInfo m_ci = CultureInfo.CurrentCulture;

			private int Pad { get { return (int)(12 * m_s); } }
			private int Cell { get { return (int)(38 * m_s); } }
			private int HeaderH { get { return (int)(44 * m_s); } }
			private int WeekH { get { return (int)(30 * m_s); } }
			private int TimeH { get { return (m_bTime ? (int)(56 * m_s) : 0); } }
			private int FooterH { get { return (m_bTime ? (int)(48 * m_s) : 0); } }

			public CalendarPanel(FluentDatePicker owner, DateTimePicker dtp, bool bTime, float s)
			{
				m_owner = owner;
				m_dtp = dtp;
				m_bTime = bTime;
				m_s = s;
				m_dtSel = dtp.Value;
				m_dtMonth = new DateTime(m_dtSel.Year, m_dtSel.Month, 1);
				SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
					ControlStyles.UserPaint | ControlStyles.Selectable, true);
				this.Font = owner.Font;
				this.Size = new Size(2 * Pad + 7 * Cell, HeaderH + WeekH + 6 * Cell + Pad / 2 + TimeH + FooterH);
			}

			// ---- Layout ----
			private Rectangle PrevRect { get { return new Rectangle(Width - Pad - 2 * (int)(32 * m_s), (int)(6 * m_s), (int)(32 * m_s), HeaderH - (int)(12 * m_s)); } }
			private Rectangle NextRect { get { Rectangle r = PrevRect; r.X += r.Width; return r; } }
			private int GridY { get { return HeaderH + WeekH; } }
			private int TimeY { get { return GridY + 6 * Cell + Pad / 2; } }
			private Rectangle HourRect { get { return new Rectangle(Pad, TimeY + (int)(8 * m_s), (Width - 2 * Pad - (int)(16 * m_s)) / 2, TimeH - (int)(16 * m_s)); } }
			private Rectangle MinuteRect { get { Rectangle r = HourRect; r.X = Width - Pad - r.Width; return r; } }
			private Rectangle OkRect { get { return new Rectangle(Pad, TimeY + TimeH + (int)(4 * m_s), (Width - 2 * Pad - (int)(8 * m_s)) / 2, FooterH - (int)(12 * m_s)); } }
			private Rectangle CancelRect { get { Rectangle r = OkRect; r.X = Width - Pad - r.Width; return r; } }

			private DateTime FirstCellDate()
			{
				int iFirst = (int)m_ci.DateTimeFormat.FirstDayOfWeek;
				int iOffset = ((int)m_dtMonth.DayOfWeek - iFirst + 7) % 7;
				return m_dtMonth.AddDays(-iOffset);
			}

			private Rectangle CellRect(int row, int col)
			{
				return new Rectangle(Pad + col * Cell, GridY + row * Cell, Cell, Cell);
			}

			private bool HitCell(Point pt, out int row, out int col)
			{
				row = -1; col = -1;
				if ((pt.X < Pad) || (pt.Y < GridY)) return false;
				col = (pt.X - Pad) / Cell; row = (pt.Y - GridY) / Cell;
				return ((col >= 0) && (col < 7) && (row >= 0) && (row < 6));
			}

			// ---- Painting ----
			protected override void OnPaint(PaintEventArgs e)
			{
				try { PaintCalendar(e); }
				catch (Exception ex) { Log.Error("FluentDatePicker.Calendar", ex); }
			}

			private void PaintCalendar(PaintEventArgs e)
			{
				Graphics g = e.Graphics;
				Palette p = Theme.P;
				float s = m_s;
				g.Clear(p.Flyout);
				g.SmoothingMode = SmoothingMode.AntiAlias;

				using (Pen pen = new Pen(p.Stroke)) { g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); }

				// Header: "January 2027" and month navigation
				string strMonth = m_dtMonth.ToString("MMMM yyyy", m_ci);
				if (strMonth.Length > 0) strMonth = char.ToUpper(strMonth[0], m_ci) + strMonth.Substring(1);
				using (Font fH = Theme.DisplayFont(11.0f))
				{
					TextRenderer.DrawText(g, strMonth, fH, new Rectangle(Pad + (int)(6 * s), 0, Width - 2 * Pad, HeaderH), p.Text,
						TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
				}
				DrawNavButton(g, PrevRect, "\uE70E", (m_ptHot.X == -2));
				DrawNavButton(g, NextRect, "\uE70D", (m_ptHot.X == -3));

				// Weekday names
				DateTimeFormatInfo dfi = m_ci.DateTimeFormat;
				int iFirst = (int)dfi.FirstDayOfWeek;
				for (int c = 0; c < 7; ++c)
				{
					string strDay = dfi.ShortestDayNames[(iFirst + c) % 7];
					TextRenderer.DrawText(g, strDay, Font, new Rectangle(Pad + c * Cell, HeaderH, Cell, WeekH), p.TextSecondary,
						TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
				}

				// Days
				DateTime dt = FirstCellDate();
				DateTime dtToday = DateTime.Today;
				for (int row = 0; row < 6; ++row)
				{
					for (int col = 0; col < 7; ++col)
					{
						Rectangle r = CellRect(row, col);
						RectangleF rc = new RectangleF(r.X + 3 * s, r.Y + 3 * s, r.Width - 6 * s, r.Height - 6 * s);
						bool bInMonth = (dt.Month == m_dtMonth.Month);
						bool bToday = (dt.Date == dtToday);
						bool bSel = (dt.Date == m_dtSel.Date);
						bool bHot = ((m_ptHot.X == col) && (m_ptHot.Y == row));
						bool bAllowed = ((dt.Date >= m_dtp.MinDate.Date) && (dt.Date <= m_dtp.MaxDate.Date));

						if (bToday) { using (SolidBrush br = new SolidBrush(bHot ? p.AccentHover : p.Accent)) g.FillEllipse(br, rc); }
						else if (bHot && bAllowed) { using (SolidBrush br = new SolidBrush(p.SubtleHover)) g.FillEllipse(br, rc); }
						if (bSel)
						{
							using (Pen pen = new Pen((bToday ? p.AccentText : p.Accent), 2.0f * s))
							{
								RectangleF rs = (bToday ? RectangleF.Inflate(rc, -2.0f * s, -2.0f * s) : rc);
								g.DrawEllipse(pen, rs);
							}
						}

						Color clr = (bToday ? p.AccentText : (!bAllowed ? p.TextDisabled : (bInMonth ? p.Text : p.TextTertiary)));
						TextRenderer.DrawText(g, dt.Day.ToString(m_ci), Font, r, clr,
							TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
						dt = dt.AddDays(1);
					}
				}

				if (m_bTime)
				{
					using (Pen pen = new Pen(p.StrokeSubtle)) { g.DrawLine(pen, 0, TimeY, Width, TimeY); }
					DrawSpin(g, HourRect, m_dtSel.Hour.ToString("00", m_ci), (m_ptHot.X == -4));
					DrawSpin(g, MinuteRect, m_dtSel.Minute.ToString("00", m_ci), (m_ptHot.X == -5));
					TextRenderer.DrawText(g, ":", Font, new Rectangle(HourRect.Right, HourRect.Y, MinuteRect.X - HourRect.Right, HourRect.Height),
						p.TextSecondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

					using (Pen pen = new Pen(p.StrokeSubtle)) { g.DrawLine(pen, 0, TimeY + TimeH, Width, TimeY + TimeH); }
					DrawFooterButton(g, OkRect, "\uE73E", true, (m_ptHot.X == -6));
					DrawFooterButton(g, CancelRect, "\uE711", false, (m_ptHot.X == -7));
				}
			}

			private void DrawNavButton(Graphics g, Rectangle r, string strGlyph, bool bHot)
			{
				Palette p = Theme.P;
				if (bHot) Theme.FillRound(g, p.SubtleHover, r, 4 * m_s);
				if (!Theme.HasIconFont) return;
				using (Font f = Theme.IconFont(9.0f)) { Theme.DrawIconGlyph(g, strGlyph, f, p.TextSecondary, r); }
			}

			private void DrawSpin(Graphics g, Rectangle r, string strValue, bool bHot)
			{
				Palette p = Theme.P;
				RectangleF rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.0f, r.Height - 1.0f);
				Theme.FillRound(g, (bHot ? p.ControlFillHover : p.ControlFill), rf, 4 * m_s);
				Theme.DrawRound(g, p.ControlStroke, rf, 4 * m_s);
				using (Font f = Theme.UiFont(11.0f, FontStyle.Regular))
				{
					TextRenderer.DrawText(g, strValue, f, r, p.Text, TextFormatFlags.HorizontalCenter |
						TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
				}
				if (Theme.HasIconFont)
				{
					int w = (int)(24 * m_s);
					using (Font fI = Theme.IconFont(7.0f))
					{
						Theme.DrawIconGlyph(g, "\uE70E", fI, p.TextSecondary, new Rectangle(r.Right - w, r.Y, w, r.Height / 2));
						Theme.DrawIconGlyph(g, "\uE70D", fI, p.TextSecondary, new Rectangle(r.Right - w, r.Y + r.Height / 2, w, r.Height / 2));
					}
				}
			}

			private void DrawFooterButton(Graphics g, Rectangle r, string strGlyph, bool bAccent, bool bHot)
			{
				Palette p = Theme.P;
				RectangleF rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.0f, r.Height - 1.0f);
				Color clrFill = (bAccent ? (bHot ? p.AccentHover : p.Accent) : (bHot ? p.ControlFillHover : p.ControlFill));
				Theme.FillRound(g, clrFill, rf, 4 * m_s);
				if (!bAccent) Theme.DrawRound(g, p.ControlStroke, rf, 4 * m_s);
				if (!Theme.HasIconFont) return;
				using (Font f = Theme.IconFont(10.0f)) { Theme.DrawIconGlyph(g, strGlyph, f, (bAccent ? p.AccentText : p.Text), r); }
			}

			// ---- Input ----
			private Point HitTest(Point pt)
			{
				int row, col;
				if (PrevRect.Contains(pt)) return new Point(-2, 0);
				if (NextRect.Contains(pt)) return new Point(-3, 0);
				if (m_bTime)
				{
					if (HourRect.Contains(pt)) return new Point(-4, 0);
					if (MinuteRect.Contains(pt)) return new Point(-5, 0);
					if (OkRect.Contains(pt)) return new Point(-6, 0);
					if (CancelRect.Contains(pt)) return new Point(-7, 0);
				}
				if (HitCell(pt, out row, out col)) return new Point(col, row);
				return new Point(-1, -1);
			}

			protected override void OnMouseMove(MouseEventArgs e)
			{
				base.OnMouseMove(e);
				Point pt = HitTest(e.Location);
				if (pt != m_ptHot) { m_ptHot = pt; Invalidate(); }
			}

			protected override void OnMouseLeave(EventArgs e)
			{
				base.OnMouseLeave(e);
				m_ptHot = new Point(-1, -1); Invalidate();
			}

			protected override void OnMouseDown(MouseEventArgs e)
			{
				base.OnMouseDown(e);
				if (e.Button != MouseButtons.Left) return;
				Point pt = HitTest(e.Location);
				if (pt.X == -2) { m_dtMonth = m_dtMonth.AddMonths(-1); Invalidate(); }
				else if (pt.X == -3) { m_dtMonth = m_dtMonth.AddMonths(1); Invalidate(); }
				else if ((pt.X == -4) || (pt.X == -5))
				{
					bool bUp = (e.Y < (pt.X == -4 ? HourRect : MinuteRect).Y + HourRect.Height / 2);
					Spin(pt.X == -4, bUp ? 1 : -1);
				}
				else if (pt.X == -6) Commit();
				else if (pt.X == -7) m_owner.CloseFlyout();
				else if (pt.X >= 0)
				{
					DateTime dt = FirstCellDate().AddDays(pt.Y * 7 + pt.X);
					if ((dt.Date < m_dtp.MinDate.Date) || (dt.Date > m_dtp.MaxDate.Date)) return;
					m_dtSel = new DateTime(dt.Year, dt.Month, dt.Day, m_dtSel.Hour, m_dtSel.Minute, m_dtSel.Second);
					if (dt.Month != m_dtMonth.Month) m_dtMonth = new DateTime(dt.Year, dt.Month, 1);
					if (m_bTime) Invalidate();
					else Commit();
				}
			}

			protected override void OnMouseWheel(MouseEventArgs e)
			{
				base.OnMouseWheel(e);
				int d = ((e.Delta > 0) ? 1 : -1);
				Point pt = HitTest(e.Location);
				if (pt.X == -4) Spin(true, d);
				else if (pt.X == -5) Spin(false, d);
				else { m_dtMonth = m_dtMonth.AddMonths(-d); Invalidate(); }
			}

			private void Spin(bool bHour, int d)
			{
				m_dtSel = (bHour ? m_dtSel.AddHours(d) : m_dtSel.AddMinutes(d));
				m_dtMonth = new DateTime(m_dtSel.Year, m_dtSel.Month, 1);
				Invalidate();
			}

			private void Commit()
			{
				m_owner.SetValue(m_dtSel);
				m_owner.CloseFlyout();
			}

			protected override bool IsInputKey(Keys keyData)
			{
				switch (keyData & Keys.KeyCode)
				{
					case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
					case Keys.Enter: case Keys.Escape: case Keys.PageUp: case Keys.PageDown:
						return true;
				}
				return base.IsInputKey(keyData);
			}

			protected override void OnKeyDown(KeyEventArgs e)
			{
				base.OnKeyDown(e);
				int d = 0;
				switch (e.KeyCode)
				{
					case Keys.Left: d = -1; break;
					case Keys.Right: d = 1; break;
					case Keys.Up: d = -7; break;
					case Keys.Down: d = 7; break;
					case Keys.PageUp: m_dtSel = m_dtSel.AddMonths(-1); break;
					case Keys.PageDown: m_dtSel = m_dtSel.AddMonths(1); break;
					case Keys.Enter: Commit(); e.Handled = true; return;
					case Keys.Escape: m_owner.CloseFlyout(); e.Handled = true; return;
					default: return;
				}
				m_dtSel = m_dtSel.AddDays(d);
				m_dtMonth = new DateTime(m_dtSel.Year, m_dtSel.Month, 1);
				e.Handled = true;
				Invalidate();
			}
		}
	}
}
