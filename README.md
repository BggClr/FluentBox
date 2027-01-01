# FluentBox: a WinUI 3 theme for KeePass 2.x

A KeePass 2.x plugin (Windows) that gives KeePass the look of WinUI 3 (Fluent) and arranges the main panels the way Strongbox does:

```
┌──────────────┬───────────────────────────┬──────────────────────┐
│  Groups      │  Entries                  │  Details             │
│  (sidebar)   │  title                    │  header + path       │
│  ▸ Personal  │  user name                │  ┌ field card ─────┐ │
│    ▾ Work    │                           │  │ user name  [⧉]  │ │
│  ▌   Dev     │ ▌ GitHub                  │  │ password [👁][⧉] │ │
│      Social  │   octo-dev                │  │ TOTP 123 456 ◔  │ │
│              │   GitLab                  │  │ URL     [↗][⧉]  │ │
│              │                           │  └─────────────────┘ │
└──────────────┴───────────────────────────┴──────────────────────┘
```

## Features

- **Three columns, like Strongbox.** Groups on the left, entries in the middle, an inspector on the right. Uses KeePass' built-in "Side by side" layout; panel widths are chosen automatically.
- **A Strongbox-style details panel** instead of KeePass' text box:
  - icon, title and group path, an "Edit entry" button;
  - field cards with Copy, Show and Open buttons; double-clicking a field copies it, too;
  - revealed passwords with digits and symbols in their own colours;
  - password strength right in the panel: a red-to-green bar and a label such as "78 bits · Good" (KeePass' estimate, on the same 128-bit scale as the entry dialog);
  - a live **TOTP** code with a countdown ring. Supports `TimeOtp-*` fields (KeePass), `otp` with `otpauth://` (KeePassXC, Strongbox) and `TOTP Seed`;
  - custom fields (protected ones hidden), notes, tag chips, attachments, dates; expired entries are highlighted;
  - a "Copied" toast. Copying goes through KeePass, so clipboard auto-clearing works as usual.
- **Fluent styling:**
  - the WinUI 3 palette (Mica base / layer / card), light and dark themes;
  - a "use system setting" mode that follows Windows on the fly;
  - the accent colour comes from Windows;
  - a NavigationView-style sidebar: tall rows, rounded selection, accent pill, chevrons;
  - an entry list with rounded selection. Below the title it shows what no column shows: the user name if its column is hidden, otherwise the URL. If both columns are visible, rows are single-line;
  - menus, toolbar, context menus and status bar drawn by an own renderer: rounded highlights, accent check marks;
  - a toolbar with WinUI CommandBar proportions (48 px, roomy buttons) and a 32 px search box;
  - a WinUI AutoSuggestBox-style search box: one rounded field, text padding, a magnifier on the right (click it for the search history), lighter fill and an accent line when focused;
  - search suggestions while typing: up to 10 matching entries (icon, title, user name, group). ↑/↓ select, Enter or a click jumps to the entry (opens its group and selects it); the "All results" row, or Enter without a selection, runs KeePass' normal search; Esc closes the list. Can be turned off ("Search suggestions");
  - a title bar in the window's background colour (Windows 11), dark scroll bars and context menus;
  - dialogs in both themes: Segoe UI instead of Microsoft Sans Serif, a flat banner, rounded buttons (OK filled with the accent), text boxes with a rounded frame and an accent line when focused, cards instead of group frames, TabView-style tabs, WinUI check boxes and radio buttons, lists, the password quality bar, Fluent icons on buttons and in menus;
  - a WinUI CalendarDatePicker-style date picker (month calendar, time, ✓ / ✕) instead of the old DateTimePicker; KeePass' own control stays hidden and receives the chosen value;
  - KeePass' built-in images are recognised by their pixels and replaced with Fluent icons in any menu and on any button, including dynamic menus (password generator) and menus of other plugins.
- **Fluent UI System Icons** (Microsoft, MIT) instead of KeePass' old images:
  - toolbar, main menu, context menus, tray menu;
  - the 69 standard group and entry icons: coloured where the set has them, otherwise outlined in the theme's text colour; folders are yellow;
  - custom icons from the database (site logos) stay as they are; nothing is written to the database;
  - disabled menu items are translucent, as in WinUI;
  - can be turned off ("Fluent icons").
- **AutoTypeSearch support.** The search window of the AutoTypeSearch plugin gets the same look: a WinUI text box, two-line results with Fluent icons, highlighted matches, the accent selection pill, the dark theme. Follows "Style dialog windows". If a future AutoTypeSearch version changes, its window simply keeps its own look.
- English or Russian user interface, following KeePass' language.

## Installation

1. Close KeePass.
2. Download **one** of these files from [Releases](https://github.com/BggClr/FluentBox/releases/latest) and put it into the `Plugins` folder next to `KeePass.exe`:
   - `FluentBox.plgx`: a package that KeePass compiles itself on the first start (recommended);
   - `FluentBox.dll`: a ready-made build.
3. Start KeePass. The settings are in **Tools → FluentBox**.
4. KeePass reports new versions itself: **Help → Check for Updates** (and automatically, if update checks are enabled in the options).

## Tools → FluentBox menu

| Item | What it does |
|---|---|
| Theme → Use system setting / Light / Dark | Switches the theme at once, no restart needed |
| Three columns (Strongbox layout) | Switches between the side-by-side layout and KeePass' usual one |
| Details panel | The FluentBox inspector or KeePass' standard text box |
| Subtitle in the entry list | 48 px rows with a subtitle (when there is something to show) or compact 34 px rows |
| Fluent icons | Fluent UI System Icons or KeePass' own icons |
| Search suggestions | The list of matching entries below the search box |
| Style dialog windows | WinUI styling of dialogs (applies to windows opened after switching) |
| Reset panel widths | Restores the default widths of the sidebar, the inspector and the columns |

## Building

All you need is .NET Framework 4.x (part of Windows) and `KeePass.exe`:

```powershell
.\build.ps1 -KeePassDir "C:\Program Files\KeePass Password Safe 2"          # dist\FluentBox.dll
.\build.ps1 -KeePassDir "..." -Plgx                                          # + dist\FluentBox.plgx
.\build.ps1 -KeePassDir "..." -Install                                       # copies the DLL to Plugins
```

The code is C# 5, so that KeePass can compile the PLGX with the .NET Framework's own compiler.

### Releases

GitHub Actions (`.github/workflows/build.yml`) builds the DLL and the PLGX on every push and pull request (as build artifacts).

Every push to `main` publishes a release. The version is `major.minor.patch`: major and minor come from `AssemblyVersion` in `FluentBox/Properties/AssemblyInfo.cs` (raise them by hand for bigger steps), the patch number is counted by the workflow (last `v<major>.<minor>.*` tag + 1). There is nothing to bump for an ordinary release.

Each release carries `FluentBox.plgx`, `FluentBox.dll` and `version.txt`. KeePass checks for updates with that file: the plugin's `UpdateUrl` points to `releases/latest/download/version.txt`.

### Icons

The icons are already in `FluentBox/FluentIconData.cs` (PNG at 16/24/32/48 px, base64). Regenerate them only if you change the mapping in `tools/IconGen/icons.txt`:

```powershell
$F = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$F\csc.exe" /out:IconGen.exe "/r:$F\WPF\PresentationCore.dll" "/r:$F\WPF\WindowsBase.dll" "/r:$F\System.Xaml.dll" /r:System.Xml.dll /r:System.Core.dll tools\IconGen\IconGen.cs

git clone --filter=blob:none --no-checkout --depth 1 https://github.com/microsoft/fluentui-system-icons fsi
git -C fsi ls-tree -r --name-only HEAD assets > svglist.txt
.\IconGen.exe plan tools\IconGen\icons.txt svglist.txt needed.txt      # which SVGs are needed
git -C fsi sparse-checkout init --no-cone                               # then put needed.txt into fsi\.git\info\sparse-checkout (lines starting with /)
git -C fsi checkout HEAD
.\IconGen.exe render tools\IconGen\icons.txt svglist.txt fsi FluentBox\FluentIconData.cs
```

For every KeePass item, `icons.txt` lists candidates; the first one that exists is used. `name`: the colour variant if there is one, otherwise the outlined one. `name@filled#RRGGBB`: the filled variant in a fixed colour.

## Structure

| File | Purpose |
|---|---|
| `FluentBoxExt.cs` | Entry point: layout, events, menu, settings |
| `Theme.cs` | WinUI 3 palette, system theme and accent, fonts (Segoe UI Variable, Segoe Fluent Icons), rounded shapes |
| `FluentTsr.cs` | Renderer for menus, toolbar and status bar (also selectable in Options → Interface) |
| `GroupTreeStyler.cs` | NavigationView-style group tree |
| `EntryListStyler.cs` | WinUI ListView-style entry list |
| `DetailsView.cs` | Entry inspector (cards, TOTP, tags, password strength) |
| `Totp.cs` | TOTP generation (RFC 6238) |
| `DialogStyler.cs` | Dialogs, tabs, group cards, flat banners |
| `ButtonPainter.cs`, `CheckPainter.cs`, `TextBoxFrame.cs`, `HeaderTextFixer.cs`, `QualityBarPainter.cs` | Buttons, check boxes and radio buttons, text boxes, the password quality bar; list header text colour in the dark theme |
| `FluentDatePicker.cs` | WinUI CalendarDatePicker-style date picker |
| `SearchBoxPainter.cs`, `QuickSearch.cs` | The search box (painting, height, history) and the suggestion popup that jumps to entries |
| `AutoTypeSearchStyler.cs` | Styling of the AutoTypeSearch plugin's search window (through reflection, no dependency on it) |
| `Native.cs` | DWM / uxtheme (dark title bar, caption colour, dark scroll bars) |
| `FluentIcons.cs`, `FluentIconData.cs` | Loading, tinting and substituting Fluent icons (the data is generated) |
| `tools/IconGen/` | Icon generator: SVG → PNG through WPF, mapping table `icons.txt` |

## Limitations

- WinForms cannot do real Mica or Acrylic, so translucent layers are replaced with opaque colours from the WinUI palette.
- Date fields with a check box or up/down arrows (ShowCheckBox, ShowUpDown) stay native.
- Unexpected errors are written to `%TEMP%\FluentBox.log`; the plugin keeps working without breaking KeePass.
- Tested with KeePass 2.62 on Windows 11 at 150% scaling.

## Licences

Icons: [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons), © Microsoft Corporation, MIT licence (see `tools/IconGen/FLUENT-ICONS-LICENSE.txt`).
