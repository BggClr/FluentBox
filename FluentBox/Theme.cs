using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

using Microsoft.Win32;

namespace FluentBox
{
	public enum ThemeMode
	{
		System = 0,
		Light = 1,
		Dark = 2
	}

	/// <summary>
	/// WinUI 3 (Fluent 2) colour palette, approximated with opaque colours,
	/// because WinForms can't draw on a Mica backdrop.
	/// </summary>
	public sealed class Palette
	{
		public bool IsDark;

		public Color WindowBase;      // Mica base: title bar, menu, toolbar, sidebar
		public Color Layer;           // content layer: entry list, details
		public Color Card;            // cards in the details panel
		public Color CardHover;
		public Color Stroke;          // card / divider stroke
		public Color StrokeSubtle;    // dividers inside cards
		public Color Flyout;          // menus, drop-downs

		public Color Text;
		public Color TextSecondary;
		public Color TextTertiary;
		public Color TextDisabled;

		public Color SubtleHover;     // hover fill of list items and buttons
		public Color SubtlePressed;
		public Color Selected;        // selected list item
		public Color SelectedHover;

		public Color Accent;          // AccentFillColorDefault
		public Color AccentHover;
		public Color AccentText;      // text on accent
		public Color AccentTextOnLayer; // accent-coloured text / links

		public Color ControlFill;     // buttons, text boxes
		public Color ControlFillHover;
		public Color ControlStroke;

		public Color PwDigit;
		public Color PwSymbol;

		public static Palette Create(bool bDark, Color clrAccentLight, Color clrAccentDark)
		{
			Palette p = new Palette();
			p.IsDark = bDark;

			if (bDark)
			{
				p.WindowBase = Color.FromArgb(32, 32, 32);
				p.Layer = Color.FromArgb(39, 39, 39);
				p.Card = Color.FromArgb(45, 45, 45);
				p.CardHover = Color.FromArgb(50, 50, 50);
				p.Stroke = Color.FromArgb(29, 29, 29);
				p.StrokeSubtle = Color.FromArgb(56, 56, 56);
				p.Flyout = Color.FromArgb(44, 44, 44);

				p.Text = Color.FromArgb(255, 255, 255);
				p.TextSecondary = Color.FromArgb(206, 206, 206);
				p.TextTertiary = Color.FromArgb(157, 157, 157);
				p.TextDisabled = Color.FromArgb(113, 113, 113);

				p.SubtleHover = Color.FromArgb(45, 45, 45);
				p.SubtlePressed = Color.FromArgb(41, 41, 41);
				p.Selected = Color.FromArgb(52, 52, 52);
				p.SelectedHover = Color.FromArgb(58, 58, 58);

				p.Accent = clrAccentDark;
				p.AccentHover = Blend(clrAccentDark, Color.Black, 0.1);
				p.AccentText = Color.Black;
				p.AccentTextOnLayer = clrAccentDark;

				p.ControlFill = Color.FromArgb(45, 45, 45);
				p.ControlFillHover = Color.FromArgb(50, 50, 50);
				p.ControlStroke = Color.FromArgb(66, 66, 66);

				p.PwDigit = Color.FromArgb(108, 180, 255);
				p.PwSymbol = Color.FromArgb(255, 170, 90);
			}
			else
			{
				p.WindowBase = Color.FromArgb(243, 243, 243);
				p.Layer = Color.FromArgb(249, 249, 249);
				p.Card = Color.FromArgb(255, 255, 255);
				p.CardHover = Color.FromArgb(251, 251, 251);
				p.Stroke = Color.FromArgb(229, 229, 229);
				p.StrokeSubtle = Color.FromArgb(235, 235, 235);
				p.Flyout = Color.FromArgb(249, 249, 249);

				p.Text = Color.FromArgb(26, 26, 26);
				p.TextSecondary = Color.FromArgb(93, 93, 93);
				p.TextTertiary = Color.FromArgb(135, 135, 135);
				p.TextDisabled = Color.FromArgb(160, 160, 160);

				p.SubtleHover = Color.FromArgb(234, 234, 234);
				p.SubtlePressed = Color.FromArgb(237, 237, 237);
				p.Selected = Color.FromArgb(232, 232, 232);
				p.SelectedHover = Color.FromArgb(226, 226, 226);

				p.Accent = clrAccentLight;
				p.AccentHover = Blend(clrAccentLight, Color.White, 0.1);
				p.AccentText = Color.White;
				p.AccentTextOnLayer = clrAccentLight;

				p.ControlFill = Color.FromArgb(251, 251, 251);
				p.ControlFillHover = Color.FromArgb(246, 246, 246);
				p.ControlStroke = Color.FromArgb(214, 214, 214);

				p.PwDigit = Color.FromArgb(0, 95, 184);
				p.PwSymbol = Color.FromArgb(196, 80, 0);
			}

			return p;
		}

		public static Color Blend(Color a, Color b, double t)
		{
			if (t < 0.0) t = 0.0;
			if (t > 1.0) t = 1.0;
			return Color.FromArgb(
				(int)Math.Round(a.R + (b.R - a.R) * t),
				(int)Math.Round(a.G + (b.G - a.G) * t),
				(int)Math.Round(a.B + (b.B - a.B) * t));
		}
	}

	public static class Theme
	{
		public static event EventHandler Changed;

		private static ThemeMode g_mode = ThemeMode.System;
		private static Palette g_p = null;

		public static Palette P
		{
			get
			{
				if (g_p == null) Rebuild();
				return g_p;
			}
		}

		public static ThemeMode Mode
		{
			get { return g_mode; }
			set
			{
				g_mode = value;
				Rebuild();
			}
		}

		public static bool IsDark { get { return P.IsDark; } }

		public static void Rebuild()
		{
			bool bDark;
			if (g_mode == ThemeMode.Dark) bDark = true;
			else if (g_mode == ThemeMode.Light) bDark = false;
			else bDark = !SystemUsesLightTheme();

			Color clrL, clrD;
			GetSystemAccent(out clrL, out clrD);

			g_p = Palette.Create(bDark, clrL, clrD);

			if (Changed != null) Changed(null, EventArgs.Empty);
		}

		public static bool SystemUsesLightTheme()
		{
			try
			{
				using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
					"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize"))
				{
					if (k != null)
					{
						object o = k.GetValue("AppsUseLightTheme");
						if (o is int) return ((int)o != 0);
					}
				}
			}
			catch (Exception) { }
			return true;
		}

		/// <summary>
		/// WinUI uses AccentDark1 as the accent in light theme and
		/// AccentLight2 in dark theme. Both are in the system AccentPalette.
		/// </summary>
		private static void GetSystemAccent(out Color clrForLight, out Color clrForDark)
		{
			clrForLight = Color.FromArgb(0, 95, 184);   // WinUI default #005FB8
			clrForDark = Color.FromArgb(96, 205, 255);  // WinUI default #60CDFF

			try
			{
				using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
					"Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Accent"))
				{
					if (k == null) return;
					byte[] pb = (k.GetValue("AccentPalette") as byte[]);
					if ((pb == null) || (pb.Length < 32)) return;

					// 8 RGBA entries: Light3, Light2, Light1, Base, Dark1, Dark2, Dark3, (unused)
					clrForDark = Color.FromArgb(pb[4], pb[5], pb[6]);
					clrForLight = Color.FromArgb(pb[16], pb[17], pb[18]);
				}
			}
			catch (Exception) { }
		}

		// ---------------- Fonts ----------------

		private static string g_strUi = null;
		private static string g_strDisplay = null;
		private static string g_strIcons = null;
		private static string g_strMono = null;

		private static bool FontExists(string strName)
		{
			try
			{
				using (InstalledFontCollection fc = new InstalledFontCollection())
				{
					foreach (FontFamily ff in fc.Families)
					{
						if (string.Equals(ff.Name, strName, StringComparison.OrdinalIgnoreCase))
							return true;
					}
				}
			}
			catch (Exception) { }
			return false;
		}

		private static void EnsureFontNames()
		{
			if (g_strUi != null) return;

			g_strUi = (FontExists("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI");
			// WinUI titles use Semibold (600); GDI renders Bold (700) of the variable font much heavier.
			// The named instance is listed with a truncated family name (LF_FACESIZE).
			g_strDisplay = (FontExists("Segoe UI Variable Display Semib") ? "Segoe UI Variable Display Semib" : "Segoe UI Semibold");
			g_strIcons = (FontExists("Segoe Fluent Icons") ? "Segoe Fluent Icons" :
				(FontExists("Segoe MDL2 Assets") ? "Segoe MDL2 Assets" : null));
			g_strMono = (FontExists("Cascadia Mono") ? "Cascadia Mono" : "Consolas");
		}

		public static bool HasIconFont
		{
			get { EnsureFontNames(); return (g_strIcons != null); }
		}

		public static Font UiFont(float fPt, FontStyle fs)
		{
			EnsureFontNames();
			return new Font(g_strUi, fPt, fs, GraphicsUnit.Point);
		}

		public static Font DisplayFont(float fPt)
		{
			EnsureFontNames();
			return new Font(g_strDisplay, fPt, FontStyle.Regular, GraphicsUnit.Point);
		}

		public static Font IconFont(float fPt)
		{
			EnsureFontNames();
			return new Font(g_strIcons ?? "Segoe UI Symbol", fPt, FontStyle.Regular, GraphicsUnit.Point);
		}

		public static Font MonoFont(float fPt)
		{
			EnsureFontNames();
			return new Font(g_strMono, fPt, FontStyle.Regular, GraphicsUnit.Point);
		}

		// ---------------- Drawing helpers ----------------

		public static float Dpi(Control c)
		{
			try
			{
				using (Graphics g = c.CreateGraphics()) { return g.DpiX / 96.0f; }
			}
			catch (Exception) { return 1.0f; }
		}

		public static GraphicsPath RoundRect(RectangleF r, float fRadius)
		{
			GraphicsPath gp = new GraphicsPath();
			float d = fRadius * 2.0f;
			if ((d <= 0.0f) || (r.Width < d) || (r.Height < d))
			{
				gp.AddRectangle(r);
				return gp;
			}

			gp.AddArc(r.X, r.Y, d, d, 180, 90);
			gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
			gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
			gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
			gp.CloseFigure();
			return gp;
		}

		public static void FillRound(Graphics g, Color clr, RectangleF r, float fRadius)
		{
			SmoothingMode sm = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using (GraphicsPath gp = RoundRect(r, fRadius))
			{
				using (SolidBrush br = new SolidBrush(clr)) { g.FillPath(br, gp); }
			}
			g.SmoothingMode = sm;
		}

		public static void DrawRound(Graphics g, Color clr, RectangleF r, float fRadius)
		{
			SmoothingMode sm = g.SmoothingMode;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using (GraphicsPath gp = RoundRect(r, fRadius))
			{
				using (Pen pen = new Pen(clr, 1.0f)) { g.DrawPath(pen, gp); }
			}
			g.SmoothingMode = sm;
		}

		/// <summary>The accent "pill" that WinUI's NavigationView and ListView draw next to the selected item.</summary>
		public static void DrawSelectionPill(Graphics g, Rectangle rItem, float fScale)
		{
			float w = 3.0f * fScale;
			float h = Math.Min(16.0f * fScale, rItem.Height - 8.0f * fScale);
			float x = rItem.X;
			float y = rItem.Y + (rItem.Height - h) / 2.0f;
			FillRound(g, P.Accent, new RectangleF(x, y, w, h), w / 2.0f);
		}

		public static void DrawIconGlyph(Graphics g, string strGlyph, Font fIcon, Color clr, Rectangle r)
		{
			TextRenderer.DrawText(g, strGlyph, fIcon, r, clr,
				TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
				TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
		}
	}

	/// <summary>Segoe Fluent Icons / Segoe MDL2 Assets code points.</summary>
	public static class Glyph
	{
		public const string ChevronRight = "\uE76C";
		public const string ChevronDown = "\uE70D";
		public const string Copy = "\uE8C8";
		public const string Search = "\uE721";
		public const string Eye = "\uE7B3";
		public const string EyeHide = "\uED1A";
		public const string Open = "\uE8A7";
		public const string Key = "\uE8D7";
		public const string Lock = "\uE72E";
		public const string Person = "\uE77B";
		public const string Globe = "\uE774";
		public const string Note = "\uE70B";
		public const string Tag = "\uE8EC";
		public const string Attach = "\uE723";
		public const string Clock = "\uE823";
		public const string Calendar = "\uE787";
		public const string Checkmark = "\uE73E";
		public const string Edit = "\uE70F";
		public const string Select = "\uE8B3";
		public const string Star = "\uE734";
		public const string Info = "\uE946";
	}
}
