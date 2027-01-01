using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

using KeePass.Util;
using KeePassLib;
using KeePassLib.Security;
using KeePassLib.Utility;

namespace FluentBox
{
	/// <summary>
	/// Right-hand inspector, like the details pane in Strongbox: entry header,
	/// field cards with copy / reveal / open buttons, live TOTP, notes, tags, dates.
	/// </summary>
	internal sealed class DetailsView : ScrollableControl
	{
		private enum ActionKind { Copy, Reveal, Open, Edit }

		private sealed class FieldItem
		{
			public string Key;        // field name (PwDefs.*Field or custom)
			public string Label;
			public string Value;      // displayed text (already masked if hidden)
			public bool Protected;
			public bool IsUrl;
			public bool IsNotes;
			public bool IsTotp;
			public bool IsMono;
			public int QualityBits = -1; // password strength (estimated bits), -1: not shown
			public Rectangle QualityRect;

			public Rectangle Bounds;  // whole row (content coords)
			public Rectangle ValueRect;
			public Rectangle LabelRect;
		}

		private sealed class ButtonItem
		{
			public ActionKind Kind;
			public FieldItem Field;
			public string GlyphText;
			public string Tip;
			public Rectangle Bounds;
		}

		private sealed class CardItem
		{
			public List<FieldItem> Fields = new List<FieldItem>();
			public Rectangle Bounds;
		}

		private PwEntry m_pe = null;
		private PwDatabase m_pd = null;
		private Image m_imgIcon = null;
		private int m_nSelected = 0;
		private DateTime m_dtLastMod = DateTime.MinValue;

		private readonly List<CardItem> m_lCards = new List<CardItem>();
		private readonly List<ButtonItem> m_lButtons = new List<ButtonItem>();
		private readonly List<string> m_lTags = new List<string>();
		private readonly List<string> m_lAttachments = new List<string>();
		private readonly List<KeyValuePair<string, string>> m_lMeta = new List<KeyValuePair<string, string>>();
		private readonly HashSet<string> m_hsRevealed = new HashSet<string>();

		private string m_strTitle = string.Empty;
		private string m_strPath = string.Empty;
		private Rectangle m_rHeader = Rectangle.Empty;
		private Rectangle m_rTags = Rectangle.Empty;
		private Rectangle m_rAttach = Rectangle.Empty;
		private Rectangle m_rMeta = Rectangle.Empty;
		private ButtonItem m_btnEdit = null;

		private Totp.Info m_totp = null;
		private string m_strTotp = string.Empty;
		private int m_nTotpRemaining = 0;
		private readonly Timer m_tTotp;

		private ButtonItem m_btnHot = null;
		private FieldItem m_fHotUrl = null;
		private readonly ToolTip m_tip;

		private string m_strToast = null;
		private readonly Timer m_tToast;

		private float m_s = 1.0f;
		private Font m_fTitle, m_fPath, m_fLabel, m_fValue, m_fMono, m_fIcons, m_fIconsBig, m_fSmall, m_fEmpty;

		public event EventHandler EditRequested;

		public DetailsView()
		{
			this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
				ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.Selectable, true);
			this.AutoScroll = true;
			this.TabStop = false;

			m_tip = new ToolTip();
			m_tip.InitialDelay = 500;
			m_tip.ReshowDelay = 200;

			m_tTotp = new Timer();
			m_tTotp.Interval = 1000;
			m_tTotp.Tick += OnTotpTick;

			m_tToast = new Timer();
			m_tToast.Interval = 1400;
			m_tToast.Tick += delegate(object sender, EventArgs e)
			{
				m_tToast.Stop();
				m_strToast = null;
				Invalidate();
			};

			CreateFonts();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				m_tTotp.Stop(); m_tTotp.Dispose();
				m_tToast.Stop(); m_tToast.Dispose();
				m_tip.Dispose();
				DisposeFonts();
			}
			base.Dispose(disposing);
		}

		protected override void OnHandleCreated(EventArgs e)
		{
			base.OnHandleCreated(e);
			m_s = Theme.Dpi(this);
			CreateFonts();
			OnThemeChanged();
		}

		public void OnThemeChanged()
		{
			this.BackColor = Theme.P.Layer;
			Native.SetControlTheme(this, Theme.IsDark, "DarkMode_Explorer", "Explorer");
			Invalidate();
		}

		private void CreateFonts()
		{
			DisposeFonts();
			m_fTitle = Theme.DisplayFont(15.0f);
			m_fPath = Theme.UiFont(8.5f, FontStyle.Regular);
			m_fLabel = Theme.UiFont(8.0f, FontStyle.Regular);
			m_fValue = Theme.UiFont(10.0f, FontStyle.Regular);
			m_fMono = Theme.MonoFont(10.0f);
			m_fIcons = Theme.IconFont(10.0f);
			m_fIconsBig = Theme.IconFont(28.0f);
			m_fSmall = Theme.UiFont(8.0f, FontStyle.Regular);
			m_fEmpty = Theme.UiFont(11.0f, FontStyle.Regular);
		}

		private void DisposeFonts()
		{
			Font[] v = new Font[] { m_fTitle, m_fPath, m_fLabel, m_fValue, m_fMono, m_fIcons, m_fIconsBig, m_fSmall, m_fEmpty };
			foreach (Font f in v) { if (f != null) f.Dispose(); }
			m_fTitle = m_fPath = m_fLabel = m_fValue = m_fMono = m_fIcons = m_fIconsBig = m_fSmall = m_fEmpty = null;
		}

		// ============================ Data ============================

		public void SetEntry(PwEntry pe, PwDatabase pd, int nSelected, Image imgIcon)
		{
			bool bSame = ((pe != null) && (pe == m_pe) && (pe.LastModificationTime == m_dtLastMod));

			if (!bSame)
			{
				if (pe != m_pe) m_hsRevealed.Clear();
				m_pe = pe;
				m_pd = pd;
				m_dtLastMod = ((pe != null) ? pe.LastModificationTime : DateTime.MinValue);
				if (pe != null) this.AutoScrollPosition = Point.Empty;
			}

			m_nSelected = nSelected;
			m_imgIcon = imgIcon;

			Rebuild();
		}

		private static string Masked { get { return "••••••••••••"; } }

		private void Rebuild()
		{
			m_lCards.Clear();
			m_lTags.Clear();
			m_lAttachments.Clear();
			m_lMeta.Clear();
			m_totp = null;
			m_tTotp.Stop();

			PwEntry pe = m_pe;
			if ((pe == null) || (m_nSelected > 1))
			{
				this.AutoScrollMinSize = Size.Empty;
				LayoutItems();
				Invalidate();
				return;
			}

			m_strTitle = pe.Strings.ReadSafe(PwDefs.TitleField);
			if (string.IsNullOrEmpty(m_strTitle)) m_strTitle = "—";
			m_strPath = ((pe.ParentGroup != null) ? pe.ParentGroup.GetFullPath(" › ", true) : string.Empty);

			// Card 1: main credentials
			CardItem cMain = new CardItem();
			AddField(cMain, pe, PwDefs.UserNameField, L.UserName, false);
			AddField(cMain, pe, PwDefs.PasswordField, L.Password, true);

			m_totp = Totp.GetInfo(pe);
			if (m_totp != null)
			{
				FieldItem fi = new FieldItem();
				fi.Key = "\u0001totp";
				fi.Label = L.Totp;
				fi.IsTotp = true;
				fi.IsMono = true;
				cMain.Fields.Add(fi);
				UpdateTotp();
				m_tTotp.Start();
			}

			AddField(cMain, pe, PwDefs.UrlField, L.Url, false);
			if (cMain.Fields.Count > 0) m_lCards.Add(cMain);

			// Card 2: custom fields
			CardItem cCustom = new CardItem();
			List<string> lKeys = new List<string>();
			foreach (KeyValuePair<string, ProtectedString> kvp in pe.Strings)
			{
				if (PwDefs.IsStandardField(kvp.Key)) continue;
				if (Totp.IsTotpField(kvp.Key) && (m_totp != null)) continue;
				lKeys.Add(kvp.Key);
			}
			lKeys.Sort(StringComparer.CurrentCultureIgnoreCase);
			foreach (string strKey in lKeys) AddField(cCustom, pe, strKey, strKey, false);
			if (cCustom.Fields.Count > 0) m_lCards.Add(cCustom);

			// Card 3: notes
			string strNotes = pe.Strings.ReadSafe(PwDefs.NotesField);
			if (!string.IsNullOrEmpty(strNotes))
			{
				CardItem cNotes = new CardItem();
				FieldItem fi = new FieldItem();
				fi.Key = PwDefs.NotesField;
				fi.Label = L.Notes;
				fi.Value = strNotes.Replace("\r\n", "\n").TrimEnd();
				fi.IsNotes = true;
				cNotes.Fields.Add(fi);
				m_lCards.Add(cNotes);
			}

			foreach (string strTag in pe.Tags) { if (!string.IsNullOrEmpty(strTag)) m_lTags.Add(strTag); }
			foreach (KeyValuePair<string, ProtectedBinary> kvp in pe.Binaries) m_lAttachments.Add(kvp.Key);

			m_lMeta.Add(new KeyValuePair<string, string>(L.Created, TimeUtil.ToDisplayString(pe.CreationTime)));
			m_lMeta.Add(new KeyValuePair<string, string>(L.Modified, TimeUtil.ToDisplayString(pe.LastModificationTime)));
			if (pe.Expires)
			{
				bool bExpired = (pe.ExpiryTime <= DateTime.UtcNow);
				m_lMeta.Add(new KeyValuePair<string, string>((bExpired ? L.Expired : L.Expires),
					TimeUtil.ToDisplayString(pe.ExpiryTime)));
			}

			LayoutItems();
			Invalidate();
		}

		private void AddField(CardItem c, PwEntry pe, string strKey, string strLabel, bool bForceProtect)
		{
			ProtectedString ps = pe.Strings.Get(strKey);
			if (ps == null) return;
			string str = ps.ReadString();
			if (string.IsNullOrEmpty(str)) return;

			FieldItem fi = new FieldItem();
			fi.Key = strKey;
			fi.Label = strLabel;
			fi.Protected = (bForceProtect || ps.IsProtected);
			fi.IsUrl = (strKey == PwDefs.UrlField);
			fi.IsMono = (strKey == PwDefs.PasswordField) || fi.Protected;
			fi.Value = str;
			if ((strKey == PwDefs.PasswordField) && !str.StartsWith("{REF:", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					char[] v = str.ToCharArray();
					fi.QualityBits = (int)KeePassLib.Cryptography.QualityEstimation.EstimatePasswordBits(v);
					Array.Clear(v, 0, v.Length);
				}
				catch (Exception) { fi.QualityBits = -1; }
			}
			c.Fields.Add(fi);
		}

		private void UpdateTotp()
		{
			if (m_totp == null) return;
			try
			{
				string strCode = Totp.Generate(m_totp, out m_nTotpRemaining);
				if (strCode.Length == 6) strCode = strCode.Substring(0, 3) + " " + strCode.Substring(3);
				else if (strCode.Length == 8) strCode = strCode.Substring(0, 4) + " " + strCode.Substring(4);
				m_strTotp = strCode;
			}
			catch (Exception) { m_strTotp = "—"; m_nTotpRemaining = 0; }
		}

		private void OnTotpTick(object sender, EventArgs e)
		{
			if (m_totp == null) { m_tTotp.Stop(); return; }
			UpdateTotp();
			Invalidate();
		}

		private bool IsRevealed(FieldItem fi)
		{
			return m_hsRevealed.Contains(fi.Key);
		}

		private string GetDisplayValue(FieldItem fi)
		{
			if (fi.IsTotp) return m_strTotp;
			if (fi.Protected && !IsRevealed(fi)) return Masked;
			return fi.Value;
		}

		// ============================ Layout ============================

		private int S(float f) { return (int)Math.Round(f * m_s); }

		protected override void OnResize(EventArgs e)
		{
			base.OnResize(e);
			LayoutItems();
		}

		private void LayoutItems()
		{
			m_lButtons.Clear();
			m_btnEdit = null;
			if (m_fValue == null) return;

			if ((m_pe == null) || (m_nSelected > 1))
			{
				this.AutoScrollMinSize = Size.Empty;
				return;
			}

			int pad = S(16);
			int w = Math.Max(S(120), this.ClientSize.Width - 2 * pad);
			int y = pad;

			using (Graphics g = CreateGraphics())
			{
				// --- Header ---
				int dTile = S(44);
				int xTitle = pad + dTile + S(12);
				int wTitle = Math.Max(S(40), pad + w - xTitle - S(36));
				Size szTitle = TextRenderer.MeasureText(g, m_strTitle, m_fTitle, new Size(wTitle, int.MaxValue),
					TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
				Size szPath = TextRenderer.MeasureText(g, m_strPath, m_fPath, new Size(wTitle, int.MaxValue),
					TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
				int hHeader = Math.Max(dTile, szTitle.Height + S(2) + szPath.Height);
				m_rHeader = new Rectangle(pad, y, w, hHeader);

				m_btnEdit = new ButtonItem();
				m_btnEdit.Kind = ActionKind.Edit;
				m_btnEdit.GlyphText = Glyph.Edit;
				m_btnEdit.Tip = L.Edit;
				m_btnEdit.Bounds = new Rectangle(pad + w - S(32), y + S(6), S(32), S(32));
				m_lButtons.Add(m_btnEdit);

				y += hHeader + S(18);

				// --- Cards ---
				int padIn = S(14);
				int dBtn = S(32);
				foreach (CardItem c in m_lCards)
				{
					int yCard = y;
					y += S(4);

					for (int i = 0; i < c.Fields.Count; ++i)
					{
						FieldItem fi = c.Fields[i];
						List<ActionKind> lActions = new List<ActionKind>();
						if (fi.Protected) lActions.Add(ActionKind.Reveal);
						if (fi.IsUrl) lActions.Add(ActionKind.Open);
						lActions.Add(ActionKind.Copy);

						int wBtns = lActions.Count * dBtn + S(4);
						int wValue = Math.Max(S(40), w - 2 * padIn - (fi.IsNotes ? S(0) : wBtns));
						if (fi.IsNotes) wValue = Math.Max(S(40), w - 2 * padIn - dBtn - S(4));

						Size szLabel = TextRenderer.MeasureText(g, fi.Label, m_fLabel, new Size(wValue, int.MaxValue),
							TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
						Font fVal = (fi.IsMono ? m_fMono : m_fValue);
						string strVal = GetDisplayValue(fi);
						TextFormatFlags tfv = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
							(fi.IsNotes ? TextFormatFlags.WordBreak : (TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis));
						if (fi.Protected && IsRevealed(fi)) tfv = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak;
						Size szVal = TextRenderer.MeasureText(g, (string.IsNullOrEmpty(strVal) ? " " : strVal), fVal,
							new Size(wValue, int.MaxValue), tfv | TextFormatFlags.TextBoxControl);
						int hVal = (fi.IsTotp ? Math.Max(szVal.Height, S(22)) : szVal.Height);
						if (!fi.IsNotes && !(fi.Protected && IsRevealed(fi)))
							hVal = Math.Min(hVal, TextRenderer.MeasureText(g, "Ag", fVal).Height);

						int yRow = y;
						int vPad = S(10);
						fi.LabelRect = new Rectangle(pad + padIn, yRow + vPad, wValue, szLabel.Height);
						fi.ValueRect = new Rectangle(pad + padIn, fi.LabelRect.Bottom + S(3), wValue, hVal);
						int hRow = vPad + szLabel.Height + S(3) + hVal + vPad;
						int hRowMain = hRow; // buttons stay centred on label + value
						if (fi.QualityBits >= 0)
						{
							int hQ = TextRenderer.MeasureText(g, "Ag", m_fLabel).Height;
							fi.QualityRect = new Rectangle(pad + padIn, fi.ValueRect.Bottom + S(8), w - 2 * padIn, hQ);
							hRow += S(8) + hQ;
						}
						fi.Bounds = new Rectangle(pad, yRow, w, hRow);

						int xBtn = pad + w - padIn + S(6) - dBtn;
						int yBtn = (fi.IsNotes ? (yRow + vPad) : (yRow + (hRowMain - dBtn) / 2));
						for (int a = lActions.Count - 1; a >= 0; --a)
						{
							ButtonItem b = new ButtonItem();
							b.Kind = lActions[a];
							b.Field = fi;
							b.Bounds = new Rectangle(xBtn, yBtn, dBtn, dBtn);
							if (b.Kind == ActionKind.Copy) { b.GlyphText = Glyph.Copy; b.Tip = L.Copy; }
							else if (b.Kind == ActionKind.Open) { b.GlyphText = Glyph.Open; b.Tip = L.OpenUrl; }
							else
							{
								bool bRev = IsRevealed(fi);
								b.GlyphText = (bRev ? Glyph.EyeHide : Glyph.Eye);
								b.Tip = (bRev ? L.Conceal : L.Reveal);
							}
							m_lButtons.Add(b);
							xBtn -= dBtn;
						}

						y += hRow;
					}

					y += S(4);
					c.Bounds = new Rectangle(pad, yCard, w, y - yCard);
					y += S(12);
				}

				// --- Tags (chips) ---
				m_rTags = Rectangle.Empty;
				if (m_lTags.Count > 0)
				{
					int hLabel = TextRenderer.MeasureText(g, L.Tags, m_fLabel).Height;
					int x = pad, yChip = y + hLabel + S(6);
					int hChip = S(24);
					foreach (string strTag in m_lTags)
					{
						int wChip = TextRenderer.MeasureText(g, strTag, m_fSmall).Width + S(16);
						if ((x > pad) && (x + wChip > pad + w)) { x = pad; yChip += hChip + S(6); }
						x += wChip + S(6);
					}
					m_rTags = new Rectangle(pad, y, w, yChip + hChip - y);
					y = m_rTags.Bottom + S(16);
				}

				// --- Attachments ---
				m_rAttach = Rectangle.Empty;
				if (m_lAttachments.Count > 0)
				{
					int hLabel = TextRenderer.MeasureText(g, L.Attachments, m_fLabel).Height;
					int hLine = TextRenderer.MeasureText(g, "Ag", m_fSmall).Height + S(4);
					m_rAttach = new Rectangle(pad, y, w, hLabel + S(6) + hLine * m_lAttachments.Count);
					y = m_rAttach.Bottom + S(16);
				}

				// --- Meta ---
				int hMetaLine = TextRenderer.MeasureText(g, "Ag", m_fSmall).Height + S(3);
				m_rMeta = new Rectangle(pad, y, w, hMetaLine * m_lMeta.Count);
				y = m_rMeta.Bottom + pad;
			}

			Size szMin = new Size(0, y);
			if (this.AutoScrollMinSize != szMin) this.AutoScrollMinSize = szMin;
		}

		// ============================ Painting ============================

		protected override void OnPaint(PaintEventArgs e)
		{
			Graphics g = e.Graphics;
			Palette p = Theme.P;
			g.Clear(p.Layer);
			if (m_fValue == null) return;

			if ((m_pe == null) || (m_nSelected > 1))
			{
				PaintEmpty(g);
				return;
			}

			g.TranslateTransform(this.AutoScrollPosition.X, this.AutoScrollPosition.Y);

			PaintHeader(g);

			foreach (CardItem c in m_lCards)
			{
				Theme.FillRound(g, p.Card, c.Bounds, 6 * m_s);
				Theme.DrawRound(g, (p.IsDark ? Color.FromArgb(28, 28, 28) : p.Stroke), c.Bounds, 6 * m_s);

				for (int i = 0; i < c.Fields.Count; ++i)
				{
					FieldItem fi = c.Fields[i];
					if (i > 0)
					{
						using (Pen pen = new Pen(p.StrokeSubtle))
						{
							g.DrawLine(pen, fi.Bounds.X + S(14), fi.Bounds.Y, fi.Bounds.Right - S(14), fi.Bounds.Y);
						}
					}
					PaintField(g, fi);
				}
			}

			PaintTags(g);
			PaintAttachments(g);
			PaintMeta(g);

			foreach (ButtonItem b in m_lButtons) PaintButton(g, b);

			g.ResetTransform();
			PaintToast(g);
		}

		private void PaintEmpty(Graphics g)
		{
			Palette p = Theme.P;
			Rectangle rc = this.ClientRectangle;
			string strMain = ((m_nSelected > 1) ? string.Format(L.MultiSelection, m_nSelected) : L.NoSelection);
			string strGlyph = ((m_nSelected > 1) ? Glyph.Select : Glyph.Key);

			int hGlyph = S(48);
			int hMain = TextRenderer.MeasureText(g, strMain, m_fEmpty).Height;
			int hHint = ((m_nSelected > 1) ? 0 : TextRenderer.MeasureText(g, L.NoSelectionHint, m_fSmall).Height);
			int y = rc.Y + (rc.Height - (hGlyph + S(12) + hMain + S(4) + hHint)) / 2;

			if (Theme.HasIconFont)
				Theme.DrawIconGlyph(g, strGlyph, m_fIconsBig, p.TextDisabled, new Rectangle(rc.X, y, rc.Width, hGlyph));
			y += hGlyph + S(12);

			TextRenderer.DrawText(g, strMain, m_fEmpty, new Rectangle(rc.X, y, rc.Width, hMain), p.TextSecondary,
				TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
			y += hMain + S(4);
			if (hHint > 0)
				TextRenderer.DrawText(g, L.NoSelectionHint, m_fSmall, new Rectangle(rc.X, y, rc.Width, hHint), p.TextTertiary,
					TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
		}

		private void PaintHeader(Graphics g)
		{
			Palette p = Theme.P;
			Rectangle r = m_rHeader;
			int dTile = S(44);
			Rectangle rTile = new Rectangle(r.X, r.Y, dTile, dTile);
			Theme.FillRound(g, p.Card, rTile, 8 * m_s);
			Theme.DrawRound(g, (p.IsDark ? Color.FromArgb(28, 28, 28) : p.Stroke), rTile, 8 * m_s);

			if (m_imgIcon != null)
			{
				int dIcon = S(24);
				InterpolationMode im = g.InterpolationMode;
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.DrawImage(m_imgIcon, new Rectangle(rTile.X + (dTile - dIcon) / 2, rTile.Y + (dTile - dIcon) / 2, dIcon, dIcon));
				g.InterpolationMode = im;
			}

			int xTitle = rTile.Right + S(12);
			int wTitle = Math.Max(S(40), r.Right - xTitle - S(36));
			TextFormatFlags tf = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
			Size szTitle = TextRenderer.MeasureText(g, m_strTitle, m_fTitle, new Size(wTitle, int.MaxValue), tf);
			Size szPath = TextRenderer.MeasureText(g, m_strPath, m_fPath, new Size(wTitle, int.MaxValue), tf);
			int hText = szTitle.Height + S(2) + szPath.Height;
			int y = r.Y + Math.Max(0, (dTile - hText) / 2);

			TextRenderer.DrawText(g, m_strTitle, m_fTitle, new Rectangle(xTitle, y, wTitle, szTitle.Height), p.Text, tf);
			TextRenderer.DrawText(g, m_strPath, m_fPath, new Rectangle(xTitle, y + szTitle.Height + S(2), wTitle, szPath.Height),
				p.TextTertiary, tf);
		}

		private void PaintField(Graphics g, FieldItem fi)
		{
			Palette p = Theme.P;

			TextRenderer.DrawText(g, fi.Label, m_fLabel, fi.LabelRect, p.TextTertiary,
				TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

			if (fi.QualityBits >= 0) PaintQuality(g, fi);

			string strVal = GetDisplayValue(fi);
			Font f = (fi.IsMono ? m_fMono : m_fValue);
			bool bRevealed = (fi.Protected && IsRevealed(fi));

			if (fi.IsTotp)
			{
				Rectangle rCode = fi.ValueRect;
				using (Font fBig = Theme.MonoFont(13.0f))
				{
					TextRenderer.DrawText(g, strVal, fBig, rCode, p.AccentTextOnLayer,
						TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
					int wCode = TextRenderer.MeasureText(g, strVal, fBig, rCode.Size, TextFormatFlags.NoPadding).Width;
					PaintCountdown(g, new Rectangle(rCode.X + wCode + S(10), rCode.Y + (rCode.Height - S(16)) / 2, S(16), S(16)));
				}
				return;
			}

			if (bRevealed)
			{
				PaintColorizedPassword(g, strVal, f, fi.ValueRect);
				return;
			}

			Color clr = p.Text;
			if (fi.IsUrl) clr = p.AccentTextOnLayer;

			TextFormatFlags tf = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl |
				(fi.IsNotes ? TextFormatFlags.WordBreak : (TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis));

			if (fi.IsUrl && (fi == m_fHotUrl))
			{
				using (Font fU = new Font(f, FontStyle.Underline))
				{
					TextRenderer.DrawText(g, strVal, fU, fi.ValueRect, clr, tf);
				}
			}
			else TextRenderer.DrawText(g, strVal, f, fi.ValueRect, (fi.Protected ? p.TextSecondary : clr), tf);
		}

		/// <summary>Password strength: thin Fluent bar (red → yellow → green) and "78 bits · Good".</summary>
		private void PaintQuality(Graphics g, FieldItem fi)
		{
			Palette p = Theme.P;
			Rectangle r = fi.QualityRect;
			int nBits = fi.QualityBits;
			double t = Math.Min(1.0, nBits / 128.0); // same scale as KeePass' quality bar
			Color clr = QualityBarPainter.QualityColor(t, p.IsDark);

			string strText = nBits.ToString() + " " + L.Bits + " \u00B7 " + L.QualityName(nBits);
			TextFormatFlags tf = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter;
			int wText = TextRenderer.MeasureText(g, strText, m_fLabel, r.Size, tf).Width;
			int wBar = Math.Max(S(40), r.Width - wText - S(12));
			int hBar = S(4);
			RectangleF rTrack = new RectangleF(r.X, r.Y + (r.Height - hBar) / 2.0f, wBar, hBar);

			SmoothingMode sm = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			Theme.FillRound(g, (p.IsDark ? Color.FromArgb(60, 60, 60) : Color.FromArgb(225, 225, 225)), rTrack, hBar / 2.0f);
			float wFill = Math.Max(hBar, (float)(wBar * t));
			Theme.FillRound(g, clr, new RectangleF(rTrack.X, rTrack.Y, wFill, hBar), hBar / 2.0f);
			g.SmoothingMode = sm;

			TextRenderer.DrawText(g, strText, m_fLabel, new Rectangle(r.X + wBar + S(12), r.Y, wText + S(2), r.Height), p.TextSecondary, tf);
		}

		/// <summary>Digits and symbols in another colour, like Strongbox does.</summary>
		private void PaintColorizedPassword(Graphics g, string str, Font f, Rectangle r)
		{
			Palette p = Theme.P;
			TextFormatFlags tf = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
			Size szCh = TextRenderer.MeasureText(g, "W", f, new Size(1000, 1000), tf);
			int wCh = szCh.Width, hCh = szCh.Height;
			int nPerLine = Math.Max(1, r.Width / Math.Max(1, wCh));

			for (int i = 0; i < str.Length; ++i)
			{
				char ch = str[i];
				int x = r.X + (i % nPerLine) * wCh;
				int y = r.Y + (i / nPerLine) * hCh;
				Color clr = p.Text;
				if (char.IsDigit(ch)) clr = p.PwDigit;
				else if (!char.IsLetter(ch)) clr = p.PwSymbol;
				string s = ((ch == ' ') ? "\u2423" : ch.ToString());
				TextRenderer.DrawText(g, s, f, new Rectangle(x, y, wCh, hCh), clr, tf | TextFormatFlags.HorizontalCenter);
			}
		}

		private void PaintCountdown(Graphics g, Rectangle r)
		{
			if (m_totp == null) return;
			Palette p = Theme.P;
			float fFrac = Math.Max(0.0f, Math.Min(1.0f, m_nTotpRemaining / (float)m_totp.Period));
			SmoothingMode sm = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using (Pen penBg = new Pen(p.StrokeSubtle, 2.0f * m_s))
			{
				g.DrawEllipse(penBg, r);
			}
			Color clr = ((m_nTotpRemaining <= 5) ? Color.FromArgb(232, 17, 35) : p.Accent);
			using (Pen pen = new Pen(clr, 2.0f * m_s))
			{
				pen.StartCap = LineCap.Round;
				pen.EndCap = LineCap.Round;
				if (fFrac > 0.0f) g.DrawArc(pen, r, -90.0f, 360.0f * fFrac);
			}
			g.SmoothingMode = sm;
		}

		private void PaintButton(Graphics g, ButtonItem b)
		{
			Palette p = Theme.P;
			bool bHot = (b == m_btnHot);
			if (bHot) Theme.FillRound(g, p.SubtleHover, b.Bounds, 4 * m_s);

			Color clr = (bHot ? p.Text : p.TextSecondary);
			if (Theme.HasIconFont) Theme.DrawIconGlyph(g, b.GlyphText, m_fIcons, clr, b.Bounds);
			else
			{
				string strAlt = ((b.Kind == ActionKind.Copy) ? "⧉" : ((b.Kind == ActionKind.Open) ? "↗" :
					((b.Kind == ActionKind.Edit) ? "✎" : "◉")));
				Theme.DrawIconGlyph(g, strAlt, m_fValue, clr, b.Bounds);
			}
		}

		private void PaintTags(Graphics g)
		{
			if (m_rTags.IsEmpty) return;
			Palette p = Theme.P;
			int hLabel = TextRenderer.MeasureText(g, L.Tags, m_fLabel).Height;
			TextRenderer.DrawText(g, L.Tags, m_fLabel, new Point(m_rTags.X + S(2), m_rTags.Y), p.TextTertiary);

			int x = m_rTags.X, y = m_rTags.Y + hLabel + S(6), hChip = S(24);
			foreach (string strTag in m_lTags)
			{
				int wChip = TextRenderer.MeasureText(g, strTag, m_fSmall).Width + S(16);
				if ((x > m_rTags.X) && (x + wChip > m_rTags.Right)) { x = m_rTags.X; y += hChip + S(6); }
				Rectangle rChip = new Rectangle(x, y, wChip, hChip);
				Theme.FillRound(g, p.Card, rChip, hChip / 2.0f);
				Theme.DrawRound(g, p.StrokeSubtle, rChip, hChip / 2.0f);
				TextRenderer.DrawText(g, strTag, m_fSmall, rChip, p.TextSecondary,
					TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
				x += wChip + S(6);
			}
		}

		private void PaintAttachments(Graphics g)
		{
			if (m_rAttach.IsEmpty) return;
			Palette p = Theme.P;
			int hLabel = TextRenderer.MeasureText(g, L.Attachments, m_fLabel).Height;
			TextRenderer.DrawText(g, L.Attachments, m_fLabel, new Point(m_rAttach.X + S(2), m_rAttach.Y), p.TextTertiary);

			int hLine = TextRenderer.MeasureText(g, "Ag", m_fSmall).Height + S(4);
			int y = m_rAttach.Y + hLabel + S(6);
			foreach (string strName in m_lAttachments)
			{
				Rectangle rLine = new Rectangle(m_rAttach.X + S(2), y, m_rAttach.Width, hLine);
				string strText = "📎 " + strName;
				if (Theme.HasIconFont)
				{
					Theme.DrawIconGlyph(g, Glyph.Attach, m_fIcons, p.TextTertiary,
						new Rectangle(rLine.X, rLine.Y, S(16), hLine));
					strText = strName;
				}
				TextRenderer.DrawText(g, strText, m_fSmall, new Rectangle(rLine.X + S(20), rLine.Y, rLine.Width - S(20), hLine),
					p.TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
				y += hLine;
			}
		}

		private void PaintMeta(Graphics g)
		{
			Palette p = Theme.P;
			int hLine = TextRenderer.MeasureText(g, "Ag", m_fSmall).Height + S(3);
			int y = m_rMeta.Y;
			foreach (KeyValuePair<string, string> kvp in m_lMeta)
			{
				bool bExpired = (kvp.Key == L.Expired);
				TextRenderer.DrawText(g, kvp.Key + ": " + kvp.Value, m_fSmall,
					new Rectangle(m_rMeta.X + S(2), y, m_rMeta.Width, hLine),
					(bExpired ? Color.FromArgb(232, 17, 35) : p.TextTertiary),
					TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
				y += hLine;
			}
		}

		private void PaintToast(Graphics g)
		{
			if (string.IsNullOrEmpty(m_strToast)) return;
			Palette p = Theme.P;
			Size sz = TextRenderer.MeasureText(g, m_strToast, m_fPath);
			int w = sz.Width + S(36), h = S(32);
			Rectangle r = new Rectangle((this.ClientSize.Width - w) / 2, this.ClientSize.Height - h - S(16), w, h);

			Theme.FillRound(g, (p.IsDark ? Color.FromArgb(60, 60, 60) : Color.FromArgb(40, 40, 40)), r, h / 2.0f);
			Rectangle rGlyph = new Rectangle(r.X + S(10), r.Y, S(16), h);
			if (Theme.HasIconFont)
				Theme.DrawIconGlyph(g, Glyph.Checkmark, m_fIcons, Color.FromArgb(108, 203, 95), rGlyph);
			TextRenderer.DrawText(g, m_strToast, m_fPath, new Rectangle(rGlyph.Right + S(4), r.Y, r.Width - S(34), h),
				Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
		}

		// ============================ Input ============================

		private Point ToContent(Point pt)
		{
			return new Point(pt.X - this.AutoScrollPosition.X, pt.Y - this.AutoScrollPosition.Y);
		}

		private ButtonItem HitButton(Point ptContent)
		{
			foreach (ButtonItem b in m_lButtons) { if (b.Bounds.Contains(ptContent)) return b; }
			return null;
		}

		private FieldItem HitField(Point ptContent)
		{
			foreach (CardItem c in m_lCards)
			{
				foreach (FieldItem fi in c.Fields) { if (fi.Bounds.Contains(ptContent)) return fi; }
			}
			return null;
		}

		protected override void OnMouseMove(MouseEventArgs e)
		{
			base.OnMouseMove(e);
			Point pt = ToContent(e.Location);

			ButtonItem b = HitButton(pt);
			FieldItem fiUrl = null;
			FieldItem fi = HitField(pt);
			if ((b == null) && (fi != null) && fi.IsUrl && fi.ValueRect.Contains(pt)) fiUrl = fi;

			if ((b != m_btnHot) || (fiUrl != m_fHotUrl))
			{
				m_btnHot = b;
				m_fHotUrl = fiUrl;
				this.Cursor = (((b != null) || (fiUrl != null)) ? Cursors.Hand : Cursors.Default);
				m_tip.SetToolTip(this, ((b != null) ? b.Tip : null));
				Invalidate();
			}
		}

		protected override void OnMouseLeave(EventArgs e)
		{
			base.OnMouseLeave(e);
			if ((m_btnHot != null) || (m_fHotUrl != null))
			{
				m_btnHot = null;
				m_fHotUrl = null;
				this.Cursor = Cursors.Default;
				Invalidate();
			}
		}

		protected override void OnMouseWheel(MouseEventArgs e)
		{
			base.OnMouseWheel(e);
			OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, e.X, e.Y, 0));
		}

		protected override void OnMouseClick(MouseEventArgs e)
		{
			base.OnMouseClick(e);
			if (e.Button != MouseButtons.Left) return;
			Point pt = ToContent(e.Location);

			ButtonItem b = HitButton(pt);
			if (b != null) { Execute(b.Kind, b.Field); return; }

			FieldItem fi = HitField(pt);
			if ((fi != null) && fi.IsUrl && fi.ValueRect.Contains(pt)) Execute(ActionKind.Open, fi);
		}

		protected override void OnMouseDoubleClick(MouseEventArgs e)
		{
			base.OnMouseDoubleClick(e);
			if (e.Button != MouseButtons.Left) return;
			Point pt = ToContent(e.Location);
			if (HitButton(pt) != null) return;

			FieldItem fi = HitField(pt);
			if ((fi != null) && !fi.IsUrl) Execute(ActionKind.Copy, fi);
		}

		private void Execute(ActionKind k, FieldItem fi)
		{
			PwEntry pe = m_pe;
			if (pe == null) return;

			try
			{
				if (k == ActionKind.Edit)
				{
					if (EditRequested != null) EditRequested(this, EventArgs.Empty);
					return;
				}
				if (fi == null) return;

				if (k == ActionKind.Reveal)
				{
					if (!m_hsRevealed.Remove(fi.Key)) m_hsRevealed.Add(fi.Key);
					LayoutItems();
					m_btnHot = null;
					Invalidate();
					return;
				}

				if (k == ActionKind.Open)
				{
					WinUtil.OpenUrl(pe.Strings.ReadSafe(PwDefs.UrlField), pe);
					return;
				}

				if (k == ActionKind.Copy)
				{
					bool bOk;
					if (fi.IsTotp)
					{
						int nRem;
						string strCode = Totp.Generate(m_totp, out nRem);
						bOk = ClipboardUtil.Copy(strCode, false, true, pe, m_pd, this.Handle);
					}
					else
					{
						ProtectedString ps = pe.Strings.Get(fi.Key);
						if (ps == null) return;
						bOk = ClipboardUtil.Copy(ps.ReadString(), true, true, pe, m_pd, this.Handle);
					}

					if (bOk) ShowToast(L.Copied);
				}
			}
			catch (Exception ex) { MessageService.ShowWarning(ex.Message); }
		}

		private void ShowToast(string str)
		{
			m_strToast = str;
			m_tToast.Stop();
			m_tToast.Start();
			Invalidate();
		}
	}
}
