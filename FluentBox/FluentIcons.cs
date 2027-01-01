using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

using KeePassLib;

namespace FluentBox
{
	/// <summary>
	/// Fluent UI System Icons (MIT, (c) Microsoft) embedded in FluentIconData.cs.
	/// Colour icons are used as they are; outline ("mono") icons are tinted
	/// with the text colour of the current theme.
	/// </summary>
	internal static class FluentIcons
	{
		private sealed class IconInfo
		{
			public bool Mono;
			public SortedDictionary<int, string> Png = new SortedDictionary<int, string>();
		}

		public static bool Enabled = true;

		private static Dictionary<string, string> g_dMap = null;        // key -> icon id
		private static Dictionary<string, IconInfo> g_dIcons = null;    // icon id -> data
		private static readonly Dictionary<string, Image> g_dCache = new Dictionary<string, Image>();
		private static string[] g_vPwIconKeys = null;

		private static void EnsureLoaded()
		{
			if (g_dMap != null) return;

			g_dMap = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (string s in FluentIconData.Map)
			{
				int i = s.IndexOf('=');
				if (i > 0) g_dMap[s.Substring(0, i)] = s.Substring(i + 1);
			}

			g_dIcons = new Dictionary<string, IconInfo>(StringComparer.Ordinal);
			foreach (string s in FluentIconData.Icons)
			{
				string[] v = s.Split('|');
				if (v.Length < 3) continue;
				IconInfo ii = new IconInfo();
				ii.Mono = (v[1] == "m");
				for (int i = 2; i < v.Length; ++i)
				{
					int iColon = v[i].IndexOf(':');
					int sz;
					if ((iColon > 0) && int.TryParse(v[i].Substring(0, iColon), out sz))
						ii.Png[sz] = v[i].Substring(iColon + 1);
				}
				g_dIcons[v[0]] = ii;
			}

			// Standard KeePass icons: the image list index equals the PwIcon value
			string[] vNames = Enum.GetNames(typeof(PwIcon));
			g_vPwIconKeys = new string[(int)PwIcon.Count];
			foreach (string strName in vNames)
			{
				PwIcon ic = (PwIcon)Enum.Parse(typeof(PwIcon), strName);
				int i = (int)ic;
				if ((i >= 0) && (i < g_vPwIconKeys.Length)) g_vPwIconKeys[i] = "pw:" + strName;
			}
		}

		public static bool Has(string strKey)
		{
			EnsureLoaded();
			return g_dMap.ContainsKey(strKey);
		}

		/// <summary>Icon for a KeePass element (menu field name or "pw:..."), or null.</summary>
		public static Image Get(string strKey, int nPx, Color clrTint)
		{
			if (!Enabled || (nPx <= 0)) return null;
			EnsureLoaded();

			string strId;
			if (!g_dMap.TryGetValue(strKey, out strId)) return null;
			IconInfo ii;
			if (!g_dIcons.TryGetValue(strId, out ii)) return null;

			string strCache = strId + "|" + nPx + "|" + (ii.Mono ? clrTint.ToArgb().ToString() : "c");
			Image img;
			if (g_dCache.TryGetValue(strCache, out img)) return img;

			try { img = Create(ii, nPx, clrTint); }
			catch (Exception ex) { Log.Error("FluentIcons " + strKey, ex); img = null; }
			g_dCache[strCache] = img;
			return img;
		}

		/// <summary>Fluent version of a standard entry / group icon (image list index &lt; PwIcon.Count).</summary>
		public static Image GetStandard(int iImageIndex, int nPx, Color clrTint)
		{
			if (!Enabled) return null;
			EnsureLoaded();
			if ((iImageIndex < 0) || (iImageIndex >= g_vPwIconKeys.Length)) return null;
			string strKey = g_vPwIconKeys[iImageIndex];
			return ((strKey != null) ? Get(strKey, nPx, clrTint) : null);
		}

		public static void ClearCache()
		{
			g_dCache.Clear(); // images may still be used by controls, so they aren't disposed
		}

		// ===================== Recognising KeePass' built-in images =====================

		private sealed class Match { public string Key; }
		private static readonly ConditionalWeakTable<Image, Match> g_cwtMatch = new ConditionalWeakTable<Image, Match>();
		private static readonly ConditionalWeakTable<Image, Match> g_cwtOwn = new ConditionalWeakTable<Image, Match>();
		private static List<KeyValuePair<string, float[]>> g_lResSigs = null;

		private const int SigSize = 8;

		/// <summary>Pixel signature: the image scaled to 8x8, premultiplied RGBA.</summary>
		private static float[] Signature(Image img)
		{
			using (Bitmap bmp = new Bitmap(SigSize, SigSize, PixelFormat.Format32bppArgb))
			{
				using (Graphics g = Graphics.FromImage(bmp))
				{
					g.Clear(Color.Transparent);
					g.InterpolationMode = InterpolationMode.HighQualityBilinear;
					g.PixelOffsetMode = PixelOffsetMode.HighQuality;
					g.DrawImage(img, new Rectangle(0, 0, SigSize, SigSize));
				}
				float[] v = new float[SigSize * SigSize * 4];
				int i = 0;
				for (int y = 0; y < SigSize; ++y)
				{
					for (int x = 0; x < SigSize; ++x)
					{
						Color c = bmp.GetPixel(x, y);
						float a = c.A / 255.0f;
						v[i++] = c.R * a; v[i++] = c.G * a; v[i++] = c.B * a; v[i++] = c.A;
					}
				}
				return v;
			}
		}

		private static void EnsureResSigs()
		{
			if (g_lResSigs != null) return;
			g_lResSigs = new List<KeyValuePair<string, float[]>>();
			try
			{
				Type t = typeof(KeePass.Program).Assembly.GetType("KeePass.Properties.Resources");
				if (t == null) return;
				foreach (string strKey in g_dMap.Keys)
				{
					if (!strKey.StartsWith("res:")) continue;
					PropertyInfo pi = t.GetProperty("B16x16_" + strKey.Substring(4), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
					if (pi == null) continue;
					// Not disposed: KeePass may return a shared, cached image object
					Image img = (pi.GetValue(null, null) as Image);
					if (img != null) g_lResSigs.Add(new KeyValuePair<string, float[]>(strKey, Signature(img)));
				}
				// KeePass' blank placeholder (unchecked menu items): matches "nothing"
				PropertyInfo piBlank = t.GetProperty("B16x16_Transparent", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
				Image imgBlank = ((piBlank != null) ? (piBlank.GetValue(null, null) as Image) : null);
				if (imgBlank != null) g_lResSigs.Add(new KeyValuePair<string, float[]>(string.Empty, Signature(imgBlank)));
				else g_lResSigs.Add(new KeyValuePair<string, float[]>(string.Empty, new float[SigSize * SigSize * 4]));
			}
			catch (Exception ex) { Log.Error("FluentIcons.EnsureResSigs", ex); }
		}

		/// <summary>
		/// Fluent replacement for an image KeePass took from its resources (also DPI-scaled copies),
		/// or null if the image isn't recognised. Results are cached per image object.
		/// </summary>
		/// <summary>"res:..." key of a recognised KeePass built-in image, or null.</summary>
		public static string MatchKeePassImage(Image img)
		{
			if (!Enabled || (img == null)) return null;
			GetForKeePassImage(img, 16, Color.Black); // computes and caches the match
			Match mt;
			return (g_cwtMatch.TryGetValue(img, out mt) ? mt.Key : null);
		}

		public static Image GetForKeePassImage(Image img, int nPx, Color clrTint)
		{
			if (!Enabled || (img == null) || (nPx <= 0)) return null;
			Match mt;
			if (g_cwtOwn.TryGetValue(img, out mt)) return null; // already a Fluent icon
			if (!g_cwtMatch.TryGetValue(img, out mt))
			{
				mt = new Match();
				try
				{
					EnsureLoaded();
					EnsureResSigs();
					if ((img.Width <= 64) && (img.Height <= 64) && (Math.Abs(img.Width - img.Height) <= 1))
					{
						float[] v = Signature(img);
						double dBest = double.MaxValue;
						foreach (KeyValuePair<string, float[]> kvp in g_lResSigs)
						{
							double d = 0.0;
							for (int i = 0; i < v.Length; ++i) d += Math.Abs(v[i] - kvp.Value[i]);
							d /= v.Length;
							if (d < dBest) { dBest = d; mt.Key = kvp.Key; }
						}
						if (dBest > 9.0) mt.Key = null; // not a built-in image (plugin icon, custom icon, ...)
						if (mt.Key == string.Empty) mt.Key = null; // blank placeholder
					}
				}
				catch (Exception) { mt.Key = null; }
				g_cwtMatch.Add(img, mt);
			}
			return ((mt.Key != null) ? Get(mt.Key, nPx, clrTint) : null);
		}

		private static Image Create(IconInfo ii, int nPx, Color clrTint)
		{
			// Smallest rendered size >= requested, otherwise the largest one
			int szSrc = -1;
			foreach (int sz in ii.Png.Keys) { if (sz >= nPx) { szSrc = sz; break; } }
			if (szSrc < 0) foreach (int sz in ii.Png.Keys) szSrc = sz;

			Bitmap bmpSrc;
			using (MemoryStream ms = new MemoryStream(Convert.FromBase64String(ii.Png[szSrc])))
			{
				using (Image imgTmp = Image.FromStream(ms)) { bmpSrc = new Bitmap(imgTmp); }
			}

			Bitmap bmp = new Bitmap(nPx, nPx, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				g.CompositingQuality = CompositingQuality.HighQuality;

				ImageAttributes ia = new ImageAttributes();
				if (ii.Mono)
				{
					// Source is white: scale RGB to the tint colour
					ColorMatrix cm = new ColorMatrix();
					cm.Matrix00 = clrTint.R / 255.0f;
					cm.Matrix11 = clrTint.G / 255.0f;
					cm.Matrix22 = clrTint.B / 255.0f;
					cm.Matrix33 = clrTint.A / 255.0f;
					ia.SetColorMatrix(cm);
				}
				ia.SetWrapMode(WrapMode.TileFlipXY); // no dark seams when scaling
				g.DrawImage(bmpSrc, new Rectangle(0, 0, nPx, nPx), 0, 0, bmpSrc.Width, bmpSrc.Height, GraphicsUnit.Pixel, ia);
				ia.Dispose();
			}
			bmpSrc.Dispose();
			g_cwtOwn.Add(bmp, new Match());
			return bmp;
		}

		// ===================== Menus and toolbar of the main window =====================

		private static readonly Dictionary<ToolStripItem, Image> g_dOriginal = new Dictionary<ToolStripItem, Image>();
		private static readonly Dictionary<Image, string> g_dOrigImageToKey = new Dictionary<Image, string>();

		/// <summary>Replaces the images of main window menu / toolbar items and of their context menu copies.</summary>
		public static void ApplyToMainWindow(Form mf, ToolStrip[] vContextMenus, int nPx)
		{
			EnsureLoaded();
			Color clrTint = Theme.P.Text;

			foreach (FieldInfo fi in mf.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
			{
				if (!typeof(ToolStripItem).IsAssignableFrom(fi.FieldType)) continue;
				string strKey = (fi.Name.StartsWith("m_") ? fi.Name.Substring(2) : fi.Name);
				if (!g_dMap.ContainsKey(strKey)) continue;

				ToolStripItem tsi = (fi.GetValue(mf) as ToolStripItem);
				if (tsi == null) continue;
				SetImage(tsi, strKey, nPx, clrTint);
			}

			// KeePass creates context menu items as copies of main menu items;
			// they share the original image objects.
			if (vContextMenus != null)
			{
				foreach (ToolStrip ts in vContextMenus)
				{
					if (ts != null) ApplyToCopies(ts.Items, nPx, clrTint);
				}
			}
		}

		private static void ApplyToCopies(ToolStripItemCollection tsic, int nPx, Color clrTint)
		{
			foreach (ToolStripItem tsi in tsic)
			{
				Image imgOrig;
				if (!g_dOriginal.TryGetValue(tsi, out imgOrig)) imgOrig = tsi.Image;
				string strKey;
				if ((imgOrig != null) && g_dOrigImageToKey.TryGetValue(imgOrig, out strKey))
					SetImage(tsi, strKey, nPx, clrTint);

				ToolStripDropDownItem tsdi = (tsi as ToolStripDropDownItem);
				if ((tsdi != null) && tsdi.HasDropDownItems) ApplyToCopies(tsdi.DropDownItems, nPx, clrTint);
			}
		}

		private static void SetImage(ToolStripItem tsi, string strKey, int nPx, Color clrTint)
		{
			Image imgNew = Get(strKey, nPx, clrTint);
			if (imgNew == null) return;

			if (!g_dOriginal.ContainsKey(tsi))
			{
				g_dOriginal[tsi] = tsi.Image;
				if ((tsi.Image != null) && !g_dOrigImageToKey.ContainsKey(tsi.Image))
					g_dOrigImageToKey[tsi.Image] = strKey;
			}
			if (tsi.Image != imgNew) tsi.Image = imgNew;
		}

		public static void RestoreMainWindow()
		{
			foreach (KeyValuePair<ToolStripItem, Image> kvp in g_dOriginal)
			{
				try { kvp.Key.Image = kvp.Value; }
				catch (Exception) { }
			}
			g_dOriginal.Clear();
			g_dOrigImageToKey.Clear();
		}
	}
}
