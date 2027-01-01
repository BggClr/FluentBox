using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

using Microsoft.Win32;

using KeePass;
using KeePass.App.Configuration;
using KeePass.Forms;
using KeePass.Plugins;
using KeePass.UI;
using KeePass.UI.ToolStripRendering;
using KeePassLib;

namespace FluentBox
{
	/// <summary>
	/// FluentBox: a WinUI 3 (Fluent) theme for KeePass 2.x with a three-column
	/// layout like Strongbox: groups sidebar, entry list, details inspector.
	/// </summary>
	public sealed class FluentBoxExt : Plugin
	{
		private const string CfgTheme = "FluentBox.Theme";
		private const string CfgLayout = "FluentBox.StrongboxLayout";
		private const string CfgDetails = "FluentBox.DetailsPanel";
		private const string CfgTwoLine = "FluentBox.TwoLineList";
		private const string CfgDialogs = "FluentBox.StyleDialogs";
		private const string CfgLayoutInit = "FluentBox.LayoutInitialized";
		private const string CfgFluentIcons = "FluentBox.FluentIcons";
		private const string CfgQuickSearch = "FluentBox.QuickSearch";

		private IPluginHost m_host = null;
		private MainForm m_mf = null;

		private TreeView m_tvGroups = null;
		private ListView m_lvEntries = null;
		private Control m_richEntryView = null;
		private SplitContainer m_splitH = null;
		private SplitContainer m_splitV = null;
		private ToolStrip m_toolMain = null;
		private MenuStrip m_menuMain = null;
		private StatusStrip m_statusMain = null;
		private ToolStripComboBox m_tbQuickFind = null;
		private TabControl m_tabMain = null;

		private GroupTreeStyler m_treeStyler = null;
		private EntryListStyler m_listStyler = null;
		private DetailsView m_details = null;
		private SearchBoxPainter m_searchPainter = null;
		private QuickSearch m_quickSearch = null;

		private bool m_bLayout = true;
		private bool m_bDetails = true;
		private bool m_bTwoLine = true;
		private bool m_bDialogs = true;

		private bool m_bRefreshPending = false;
		private int m_nLastIdle = 0;
		private BfBannerGenerator m_fnPrevBanner = null;
		private bool m_bSetUp = false;
		private float m_s = 1.0f;

		/// <summary>KeePass update check: version file attached to the latest GitHub release
		/// (created by .github/workflows/build.yml).</summary>
		public override string UpdateUrl
		{
			get { return "https://github.com/BggClr/FluentBox/releases/latest/download/version.txt"; }
		}

		public override bool Initialize(IPluginHost host)
		{
			if (host == null) return false;
			m_host = host;
			m_mf = host.MainWindow;

			m_bLayout = host.CustomConfig.GetBool(CfgLayout, true);
			m_bDetails = host.CustomConfig.GetBool(CfgDetails, true);
			m_bTwoLine = host.CustomConfig.GetBool(CfgTwoLine, true);
			m_bDialogs = host.CustomConfig.GetBool(CfgDialogs, true);
			FluentIcons.Enabled = host.CustomConfig.GetBool(CfgFluentIcons, true);
			QuickSearch.Enabled = host.CustomConfig.GetBool(CfgQuickSearch, true);
			long lTheme = host.CustomConfig.GetLong(CfgTheme, 0);
			if ((lTheme < 0) || (lTheme > 2)) lTheme = 0;

			Theme.Mode = (ThemeMode)lTheme;
			Theme.Changed += OnThemeChanged;

			DialogStyler.Enabled = m_bDialogs;

			TsrPool.AddFactory(new FluentTsrFactory());
			ToolStripManager.Renderer = new FluentTsr();

			m_fnPrevBanner = BannerFactory.CustomGenerator;
			BannerFactory.CustomGenerator = FluentBanner.Generate;

			GlobalWindowManager.WindowAdded += OnWindowAdded;
			AutoTypeSearchStyler.Install();
			GlobalWindowManager.WindowRemoved += OnWindowRemoved;
			SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

			Native.SetAppDarkMode(Theme.IsDark);

			m_mf.FormLoadPost += OnFormLoadPost;
			SetupMainWindow();
			return true;
		}


		public override void Terminate()
		{
			if (m_mf == null) return;

			Application.Idle -= OnIdle;
			m_mf.FormLoadPost -= OnFormLoadPost;
			m_mf.UIStateUpdated -= OnUIStateUpdated;
			if (m_lvEntries != null) m_lvEntries.SelectedIndexChanged -= OnEntrySelectionChanged;
			if (m_splitH != null) m_splitH.Paint -= OnSplitPaint;
			if (m_splitV != null) m_splitV.Paint -= OnSplitPaint;

			GlobalWindowManager.WindowAdded -= OnWindowAdded;
			AutoTypeSearchStyler.Uninstall();
			GlobalWindowManager.WindowRemoved -= OnWindowRemoved;
			SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
			Theme.Changed -= OnThemeChanged;

			BannerFactory.CustomGenerator = m_fnPrevBanner;
			TsrPool.RemoveFactory(FluentTsrFactory.FactoryUuid);

			if (m_treeStyler != null) { m_treeStyler.Dispose(); m_treeStyler = null; }
			if (m_listStyler != null) { m_listStyler.Dispose(); m_listStyler = null; }
			FluentIcons.RestoreMainWindow();
			if (m_searchPainter != null) { m_searchPainter.Detach(); m_searchPainter = null; }
			if (m_quickSearch != null) { m_quickSearch.Detach(); m_quickSearch = null; }
			if (m_details != null)
			{
				if (m_details.Parent != null) m_details.Parent.Controls.Remove(m_details);
				m_details.Dispose();
				m_details = null;
			}
			if (m_richEntryView != null) m_richEntryView.Visible = true;
		}

		// ======================= Setup =======================

		private static T GetField<T>(object o, string strName) where T : class
		{
			try
			{
				FieldInfo fi = o.GetType().GetField(strName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
				return ((fi != null) ? (fi.GetValue(o) as T) : null);
			}
			catch (Exception) { return null; }
		}

		private int S(float f) { return (int)Math.Round(f * m_s); }

		private void SetupMainWindow()
		{
			try { SetupMainWindowCore(); }
			catch (Exception ex) { Log.Error("SetupMainWindow", ex); }
		}

		private void SetupMainWindowCore()
		{
			if (m_bSetUp) return;

			m_tvGroups = GetField<TreeView>(m_mf, "m_tvGroups");
			m_lvEntries = GetField<ListView>(m_mf, "m_lvEntries");
			m_richEntryView = GetField<Control>(m_mf, "m_richEntryView");
			m_splitH = GetField<SplitContainer>(m_mf, "m_splitHorizontal");
			m_splitV = GetField<SplitContainer>(m_mf, "m_splitVertical");
			m_toolMain = GetField<ToolStrip>(m_mf, "m_toolMain");
			m_menuMain = GetField<MenuStrip>(m_mf, "m_menuMain");
			m_statusMain = GetField<StatusStrip>(m_mf, "m_statusMain");
			m_tbQuickFind = GetField<ToolStripComboBox>(m_mf, "m_tbQuickFind");
			m_tabMain = GetField<TabControl>(m_mf, "m_tabMain");

			if ((m_tvGroups == null) || (m_lvEntries == null) || (m_splitH == null) || (m_splitV == null))
				return; // unknown KeePass version: only menus, dialogs and banners are styled

			m_bSetUp = true;
			m_s = Theme.Dpi(m_mf);

			m_treeStyler = new GroupTreeStyler(m_tvGroups);
			m_listStyler = new EntryListStyler(m_lvEntries, m_bTwoLine);

			m_splitH.Paint += OnSplitPaint;
			m_splitV.Paint += OnSplitPaint;

			if (m_toolMain != null)
			{
				m_toolMain.GripStyle = ToolStripGripStyle.Hidden;
				m_toolMain.Padding = new Padding(S(6), 0, S(6), 0); // no vertical padding: SizeToFit would squash the icons
				ApplyToolbarSize();
				m_toolMain.ItemAdded += delegate(object sender, ToolStripItemEventArgs e) { ApplyToolbarSize(); };
			}
			if (m_menuMain != null) m_menuMain.Padding = new Padding(S(4), S(2), 0, S(2));

			if ((m_richEntryView != null) && (m_richEntryView.Parent != null))
			{
				m_details = new DetailsView();
				m_details.Dock = DockStyle.Fill;
				m_details.EditRequested += OnEditRequested;
				m_richEntryView.Parent.Controls.Add(m_details);
				m_details.BringToFront();
				UpdateDetailsVisibility();
			}

			m_lvEntries.SelectedIndexChanged += OnEntrySelectionChanged;
			m_mf.UIStateUpdated += OnUIStateUpdated;
			m_mf.HandleCreated += delegate(object sender, EventArgs e) { ApplyMainColors(); };

			ApplyMainColors();
			ApplyIcons();
			Application.Idle += OnIdle;
		}

		private void OnFormLoadPost(object sender, EventArgs e)
		{
			SetupMainWindow();

			// KeePass restores splitter positions and column widths late; apply ours after that
			Timer t = new Timer();
			t.Interval = 400;
			t.Tick += delegate(object s2, EventArgs e2)
			{
				t.Stop();
				t.Dispose();
				try { ApplyLayout(false); }
				catch (Exception ex) { Log.Error("ApplyLayout", ex); }
			};
			t.Start();

			ApplyMainColors();
			ScheduleDetailsRefresh();
		}

		private void ApplyLayout(bool bForceWidths)
		{
			if (!m_bSetUp) return;

			bool bSideBySide = (Program.Config.MainWindow.Layout == AceMainWindowLayout.SideBySide);
			if (m_bLayout && !bSideBySide) SetKeePassLayout(true);

			bool bInit = m_host.CustomConfig.GetBool(CfgLayoutInit, false);
			if (m_bLayout && (!bInit || bForceWidths))
			{
				m_mf.BeginInvoke(new MethodInvoker(delegate()
				{
					try
					{
						int wAll = m_splitH.Width;
						if (m_splitH.Orientation == Orientation.Vertical)
						{
							int wDetails = Math.Min(S(400), Math.Max(S(300), wAll * 32 / 100));
							int d = wAll - wDetails - m_splitH.SplitterWidth;
							if (d > S(300)) m_splitH.SplitterDistance = d;
						}

						int wSidebar = Math.Min(S(260), Math.Max(S(180), wAll * 20 / 100));
						if (m_splitV.Width > wSidebar + S(160)) m_splitV.SplitterDistance = wSidebar;

						// Title column wide, the rest share what is left
						int n = m_lvEntries.Columns.Count;
						int wList = m_lvEntries.ClientSize.Width - S(4);
						if ((n > 0) && (wList > S(200)))
						{
							int wFirst = ((n == 1) ? wList : Math.Max(S(200), wList * 45 / 100));
							m_lvEntries.Columns[0].Width = wFirst;
							for (int i = 1; i < n; ++i)
								m_lvEntries.Columns[i].Width = Math.Max(S(60), (wList - wFirst) / (n - 1));
						}
						m_host.CustomConfig.SetBool(CfgLayoutInit, true);
					}
					catch (Exception) { }
				}));
			}
		}

		private void SetKeePassLayout(bool bSideBySide)
		{
			try
			{
				MethodInfo mi = typeof(MainForm).GetMethod("SetMainWindowLayout",
					BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
				if (mi != null) mi.Invoke(m_mf, new object[] { bSideBySide });
			}
			catch (Exception) { }
		}

		private void UpdateDetailsVisibility()
		{
			if ((m_details == null) || (m_richEntryView == null)) return;
			m_details.Visible = m_bDetails;
			if (m_bDetails && m_richEntryView.Visible) m_richEntryView.Visible = false;
			else if (!m_bDetails && !m_richEntryView.Visible) m_richEntryView.Visible = true;
		}

		private void ApplyMainColors()
		{
			Palette p = Theme.P;

			if (!(ToolStripManager.Renderer is FluentTsr)) ToolStripManager.Renderer = new FluentTsr();

			if (m_mf.IsHandleCreated)
				Native.StyleTitleBar(m_mf.Handle, p.IsDark, p.WindowBase, p.Text, p.Stroke);

			if (!m_bSetUp) return;

			m_mf.BackColor = p.WindowBase;

			ToolStrip[] vStrips = new ToolStrip[] { m_toolMain, m_menuMain, m_statusMain,
				GetField<ToolStrip>(m_mf, "m_ctxPwList"), GetField<ToolStrip>(m_mf, "m_ctxGroupList"),
				GetField<ToolStrip>(m_mf, "m_ctxTray") };
			foreach (ToolStrip ts in vStrips)
			{
				if (ts == null) continue;
				ts.RenderMode = ToolStripRenderMode.ManagerRenderMode;
				ts.BackColor = (ts is ContextMenuStrip ? p.Flyout : p.WindowBase);
				ts.ForeColor = p.Text;
				ts.Invalidate();
			}

			m_splitV.BackColor = p.WindowBase;
			m_splitV.Panel1.BackColor = p.WindowBase;
			m_splitV.Panel2.BackColor = p.Layer;
			m_splitH.BackColor = p.WindowBase;
			m_splitH.Panel1.BackColor = p.WindowBase;
			m_splitH.Panel2.BackColor = p.Layer;
			m_splitV.Invalidate();
			m_splitH.Invalidate();

			if (m_tbQuickFind != null)
			{
				ComboBox cb = m_tbQuickFind.ComboBox;
				cb.FlatStyle = FlatStyle.Standard; // flat style paints a light border from SystemColors.Window
				cb.BackColor = p.ControlFill;
				cb.ForeColor = p.Text;
				Native.SetControlTheme(cb, p.IsDark, "DarkMode_CFD", "CFD");
				if (m_searchPainter == null) m_searchPainter = new SearchBoxPainter(cb);
				m_searchPainter.SetFieldHeight(S(32)); // WinUI text box height
				ApplyToolbarSize();
				if (m_quickSearch == null) m_quickSearch = new QuickSearch(m_mf, cb);
				else m_quickSearch.OnThemeChanged();
				int wSearch = S(240);
				if (m_tbQuickFind.Width < wSearch) m_tbQuickFind.Size = new Size(wSearch, m_tbQuickFind.Height);
				cb.Invalidate();
			}

			if ((m_tabMain != null) && p.IsDark) TabPainter.Attach(m_tabMain);
			if (m_tabMain != null) m_tabMain.Invalidate();

			if (m_details != null) m_details.OnThemeChanged();
		}

		/// <summary>WinUI CommandBar proportions: roomy square buttons, 32 px search box, about 44 px high.</summary>
		private void ApplyToolbarSize()
		{
			if (m_toolMain == null) return;
			try
			{
				m_toolMain.SuspendLayout();
				Padding padBtn = new Padding(S(7));
				foreach (ToolStripItem tsi in m_toolMain.Items)
				{
					if ((tsi is ToolStripButton) || (tsi is ToolStripDropDownButton) || (tsi is ToolStripSplitButton))
					{
						if (tsi.Padding != padBtn) tsi.Padding = padBtn;
						if (tsi.Margin.Left < S(1)) tsi.Margin = new Padding(S(1), 0, S(1), 0);
					}
					else if (tsi is ToolStripComboBox) tsi.Margin = new Padding(S(8), S(6), S(4), S(6));
				}
				// KeePass locks the toolbar height (CustomToolStripEx.LockHeight): unlock, resize, lock again
				int h = S(48);
				MethodInfo miLock = m_toolMain.GetType().GetMethod("LockHeight", BindingFlags.Instance | BindingFlags.Public);
				if (m_toolMain.Height != h)
				{
					if (miLock != null) miLock.Invoke(m_toolMain, new object[] { false });
					m_toolMain.AutoSize = false;
					m_toolMain.Height = h;
					if (miLock != null) miLock.Invoke(m_toolMain, new object[] { true });
				}
				m_toolMain.ResumeLayout(true);
			}
			catch (Exception ex) { Log.Error("ApplyToolbarSize", ex); }
		}

		private void ApplyIcons()
		{
			if (!m_bSetUp) return;
			try
			{
				if (!FluentIcons.Enabled) { FluentIcons.RestoreMainWindow(); return; }
				int nPx = S(16);
				if ((m_toolMain != null) && (m_toolMain.ImageScalingSize.Height > 0)) nPx = m_toolMain.ImageScalingSize.Height;
				FluentIcons.ApplyToMainWindow(m_mf, new ToolStrip[] { GetField<ToolStrip>(m_mf, "m_ctxPwList"),
					GetField<ToolStrip>(m_mf, "m_ctxGroupList"), GetField<ToolStrip>(m_mf, "m_ctxTray") }, nPx);
			}
			catch (Exception ex) { Log.Error("ApplyIcons", ex); }
		}

		private void OnSplitPaint(object sender, PaintEventArgs e)
		{
			SplitContainer sc = (sender as SplitContainer);
			if (sc == null) return;
			Palette p = Theme.P;

			Rectangle r = sc.SplitterRectangle;
			bool bSidebar = (sc == m_splitV);
			using (SolidBrush br = new SolidBrush(bSidebar ? p.WindowBase : p.Layer))
			{
				e.Graphics.FillRectangle(br, r);
			}

			using (Pen pen = new Pen(bSidebar ? p.Stroke : p.StrokeSubtle))
			{
				if (sc.Orientation == Orientation.Vertical)
				{
					int x = (bSidebar ? r.Right - 1 : r.X + r.Width / 2);
					e.Graphics.DrawLine(pen, x, r.Top, x, r.Bottom);
				}
				else
				{
					int y = r.Y + r.Height / 2;
					e.Graphics.DrawLine(pen, r.Left, y, r.Right, y);
				}
			}
		}

		// ======================= Events =======================

		private void OnIdle(object sender, EventArgs e)
		{
			int t = Environment.TickCount;
			if (unchecked(t - m_nLastIdle) < 300) return;
			m_nLastIdle = t;

			try
			{
				if (m_treeStyler != null) m_treeStyler.Apply();
				if (m_listStyler != null) m_listStyler.Apply();
				UpdateDetailsVisibility();
			}
			catch (Exception) { }
		}

		private void OnEntrySelectionChanged(object sender, EventArgs e)
		{
			ScheduleDetailsRefresh();
		}

		private void OnUIStateUpdated(object sender, EventArgs e)
		{
			ScheduleDetailsRefresh();
		}

		private void ScheduleDetailsRefresh()
		{
			if ((m_details == null) || m_bRefreshPending || !m_mf.IsHandleCreated) return;
			m_bRefreshPending = true;
			m_mf.BeginInvoke(new MethodInvoker(RefreshDetails));
		}

		private void RefreshDetails()
		{
			m_bRefreshPending = false;
			if ((m_details == null) || m_details.IsDisposed) return;

			try
			{
				uint n = m_mf.GetSelectedEntriesCount();
				PwEntry pe = ((n == 1) ? m_mf.GetSelectedEntry(true) : null);
				PwDatabase pd = m_mf.ActiveDatabase;
				m_details.SetEntry(pe, pd, (int)n, GetEntryIcon(pe, pd));
			}
			catch (Exception) { m_details.SetEntry(null, null, 0, null); }
		}

		private Image GetEntryIcon(PwEntry pe, PwDatabase pd)
		{
			if (pe == null) return null;
			try
			{
				if (!pe.CustomIconUuid.Equals(PwUuid.Zero) && (pd != null))
				{
					Image img = pd.GetCustomIcon(pe.CustomIconUuid, S(32), S(32));
					if (img != null) return img;
				}
				else
				{
					Image imgF = FluentIcons.GetStandard((int)pe.IconId, S(24), Theme.P.Text);
					if (imgF != null) return imgF;
				}

				if (m_lvEntries.SelectedItems.Count > 0)
				{
					ImageList il = ((m_listStyler != null) ? m_listStyler.Icons : null);
					int i = m_lvEntries.SelectedItems[0].ImageIndex;
					if ((il != null) && (i >= 0) && (i < il.Images.Count)) return il.Images[i];
				}
			}
			catch (Exception) { }
			return null;
		}

		private void OnEditRequested(object sender, EventArgs e)
		{
			ToolStripMenuItem tsmi = GetField<ToolStripMenuItem>(m_mf, "m_menuEntryEdit");
			if (tsmi == null) tsmi = GetField<ToolStripMenuItem>(m_mf, "m_ctxEntryEdit");
			if ((tsmi != null) && tsmi.Enabled) tsmi.PerformClick();
		}

		private void OnWindowAdded(object sender, GwmWindowEventArgs e)
		{
			if ((e == null) || (e.Form == null) || (e.Form == m_mf)) return;
			if (m_bDialogs) DialogStyler.Attach(e.Form);
		}

		private void OnWindowRemoved(object sender, GwmWindowEventArgs e)
		{
			// The options dialog re-creates the renderer from its own setting
			if (!(ToolStripManager.Renderer is FluentTsr))
				ToolStripManager.Renderer = new FluentTsr();
		}

		private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
		{
			if ((e.Category != UserPreferenceCategory.General) && (e.Category != UserPreferenceCategory.Color) &&
				(e.Category != UserPreferenceCategory.VisualStyle))
				return;
			if ((m_mf == null) || !m_mf.IsHandleCreated) return;

			// System dark mode or accent colour may have changed
			m_mf.BeginInvoke(new MethodInvoker(delegate() { Theme.Rebuild(); }));
		}

		private void OnThemeChanged(object sender, EventArgs e)
		{
			if (m_mf == null) return;
			Native.SetAppDarkMode(Theme.IsDark);
			ToolStripManager.Renderer = new FluentTsr();
			ApplyMainColors();
			if (m_treeStyler != null) m_treeStyler.OnThemeChanged();
			if (m_listStyler != null) m_listStyler.OnThemeChanged();
			FluentIcons.ClearCache(); // outline icons are tinted with the text colour
			ApplyIcons();
			ScheduleDetailsRefresh();
			Native.RedrawAll(m_mf);
		}

		// ======================= Menu =======================

		public override ToolStripMenuItem GetMenuItem(PluginMenuType t)
		{
			if (t != PluginMenuType.Main) return null;

			ToolStripMenuItem tsmi = new ToolStripMenuItem(L.MenuRoot);
			tsmi.Image = FluentIcons.Get("FluentBoxMenu", S(16), Theme.P.Text);

			ToolStripMenuItem tsmiTheme = new ToolStripMenuItem(L.Theme);
			ToolStripMenuItem tSys = new ToolStripMenuItem(L.ThemeSystem);
			ToolStripMenuItem tLight = new ToolStripMenuItem(L.ThemeLight);
			ToolStripMenuItem tDark = new ToolStripMenuItem(L.ThemeDark);
			tSys.Click += delegate(object sender, EventArgs e) { SetThemeMode(ThemeMode.System); };
			tLight.Click += delegate(object sender, EventArgs e) { SetThemeMode(ThemeMode.Light); };
			tDark.Click += delegate(object sender, EventArgs e) { SetThemeMode(ThemeMode.Dark); };
			tsmiTheme.DropDownItems.Add(tSys);
			tsmiTheme.DropDownItems.Add(tLight);
			tsmiTheme.DropDownItems.Add(tDark);
			tsmi.DropDownItems.Add(tsmiTheme);
			tsmi.DropDownItems.Add(new ToolStripSeparator());

			ToolStripMenuItem tLayout = new ToolStripMenuItem(L.StrongboxLayout);
			tLayout.Click += delegate(object sender, EventArgs e)
			{
				m_bLayout = !m_bLayout;
				m_host.CustomConfig.SetBool(CfgLayout, m_bLayout);
				SetKeePassLayout(m_bLayout);
				if (m_bLayout) ApplyLayout(true);
			};
			tsmi.DropDownItems.Add(tLayout);

			ToolStripMenuItem tDetails = new ToolStripMenuItem(L.DetailsPanel);
			tDetails.Click += delegate(object sender, EventArgs e)
			{
				m_bDetails = !m_bDetails;
				m_host.CustomConfig.SetBool(CfgDetails, m_bDetails);
				UpdateDetailsVisibility();
				ScheduleDetailsRefresh();
			};
			tsmi.DropDownItems.Add(tDetails);

			ToolStripMenuItem tTwoLine = new ToolStripMenuItem(L.TwoLineList);
			tTwoLine.Click += delegate(object sender, EventArgs e)
			{
				m_bTwoLine = !m_bTwoLine;
				m_host.CustomConfig.SetBool(CfgTwoLine, m_bTwoLine);
				if (m_listStyler != null) m_listStyler.TwoLine = m_bTwoLine;
			};
			tsmi.DropDownItems.Add(tTwoLine);

			ToolStripMenuItem tDialogs = new ToolStripMenuItem(L.StyleDialogs);
			tDialogs.Click += delegate(object sender, EventArgs e)
			{
				m_bDialogs = !m_bDialogs;
				DialogStyler.Enabled = m_bDialogs;
				m_host.CustomConfig.SetBool(CfgDialogs, m_bDialogs);
			};
			tsmi.DropDownItems.Add(tDialogs);

			ToolStripMenuItem tIcons = new ToolStripMenuItem(L.FluentIconsItem);
			tIcons.Click += delegate(object sender, EventArgs e)
			{
				FluentIcons.Enabled = !FluentIcons.Enabled;
				m_host.CustomConfig.SetBool(CfgFluentIcons, FluentIcons.Enabled);
				ApplyIcons();
				ScheduleDetailsRefresh();
				if (m_tvGroups != null) m_tvGroups.Invalidate();
				if (m_lvEntries != null) m_lvEntries.Invalidate();
			};
			tsmi.DropDownItems.Add(tIcons);

			ToolStripMenuItem tQuick = new ToolStripMenuItem(L.QuickSearchItem);
			tQuick.Click += delegate(object sender, EventArgs e)
			{
				QuickSearch.Enabled = !QuickSearch.Enabled;
				m_host.CustomConfig.SetBool(CfgQuickSearch, QuickSearch.Enabled);
				if (!QuickSearch.Enabled && (m_quickSearch != null)) m_quickSearch.Hide();
			};
			tsmi.DropDownItems.Add(tQuick);

			tsmi.DropDownItems.Add(new ToolStripSeparator());
			ToolStripMenuItem tReset = new ToolStripMenuItem(L.ResetLayout);
			tReset.Click += delegate(object sender, EventArgs e) { ApplyLayout(true); };
			tsmi.DropDownItems.Add(tReset);

			tsmi.DropDownOpening += delegate(object sender, EventArgs e)
			{
				tSys.Checked = (Theme.Mode == ThemeMode.System);
				tLight.Checked = (Theme.Mode == ThemeMode.Light);
				tDark.Checked = (Theme.Mode == ThemeMode.Dark);
				tLayout.Checked = m_bLayout;
				tDetails.Checked = m_bDetails;
				tTwoLine.Checked = m_bTwoLine;
				tDialogs.Checked = m_bDialogs;
				tIcons.Checked = FluentIcons.Enabled;
				tQuick.Checked = QuickSearch.Enabled;
				tReset.Enabled = m_bLayout;
			};

			return tsmi;
		}

		private void SetThemeMode(ThemeMode m)
		{
			m_host.CustomConfig.SetLong(CfgTheme, (long)m);
			Theme.Mode = m; // raises Theme.Changed
		}
	}
}
