using System;

using KeePass;

namespace FluentBox
{
	/// <summary>UI strings (Russian / English, chosen by the KeePass language).</summary>
	internal static class L
	{
		private static bool? g_obRu = null;

		private static bool Ru
		{
			get
			{
				if (!g_obRu.HasValue)
				{
					// Follow KeePass's own UI language. Its built-in English has no
					// translation file, so the code is empty then: that means English,
					// not the Windows language (KeePass itself stays English too).
					string strLang = null;
					try { strLang = Program.Translation.Properties.Iso6391Code; }
					catch (Exception) { }
					if (strLang == null) strLang = string.Empty;
					g_obRu = string.Equals(strLang, "ru", StringComparison.OrdinalIgnoreCase) ||
						string.Equals(strLang, "uk", StringComparison.OrdinalIgnoreCase) ||
						string.Equals(strLang, "be", StringComparison.OrdinalIgnoreCase);
				}
				return g_obRu.Value;
			}
		}

		private static string T(string strRu, string strEn) { return (Ru ? strRu : strEn); }

		public static string MenuRoot { get { return "FluentBox"; } }
		public static string Theme { get { return T("Тема", "Theme"); } }
		public static string ThemeSystem { get { return T("Как в системе", "Use system setting"); } }
		public static string ThemeLight { get { return T("Светлая", "Light"); } }
		public static string ThemeDark { get { return T("Тёмная", "Dark"); } }
		public static string StrongboxLayout { get { return T("Три колонки (как в Strongbox)", "Three columns (Strongbox layout)"); } }
		public static string DetailsPanel { get { return T("Панель подробностей", "Details panel"); } }
		public static string TwoLineList { get { return T("Подзаголовок в списке записей", "Subtitle in the entry list"); } }
		public static string StyleDialogs { get { return T("Оформлять диалоговые окна", "Style dialog windows"); } }
		public static string FluentIconsItem { get { return T("Иконки Fluent", "Fluent icons"); } }
		public static string ResetLayout { get { return T("Сбросить ширину панелей", "Reset panel widths"); } }

		public static string NoEntries { get { return T("Нет записей", "No entries"); } }
		public static string NoTitle { get { return T("(без названия)", "(no title)"); } }
		public static string AllResults { get { return T("Все результаты", "All results"); } }
		public static string NothingFound { get { return T("Ничего не найдено", "No matches"); } }
		public static string Bits { get { return T("бит", "bits"); } }
		/// <summary>Strength in words (thresholds as in KeePassXC).</summary>
		public static string QualityName(int nBits)
		{
			if (nBits < 40) return T("Плохой", "Poor");
			if (nBits < 65) return T("Слабый", "Weak");
			if (nBits < 100) return T("Хороший", "Good");
			return T("Отличный", "Excellent");
		}
		public static string QuickSearchItem { get { return T("Подсказки в поиске", "Search suggestions"); } }
		public static string NoSelection { get { return T("Выберите запись", "Select an entry"); } }
		public static string NoSelectionHint { get { return T("Здесь появятся её поля", "Its fields will appear here"); } }
		public static string MultiSelection { get { return T("Выбрано записей: {0}", "{0} entries selected"); } }

		public static string UserName { get { return T("Имя пользователя", "User name"); } }
		public static string Password { get { return T("Пароль", "Password"); } }
		public static string Url { get { return T("Ссылка", "URL"); } }
		public static string Totp { get { return T("Одноразовый код (TOTP)", "One-time code (TOTP)"); } }
		public static string Notes { get { return T("Заметки", "Notes"); } }
		public static string Tags { get { return T("Теги", "Tags"); } }
		public static string Attachments { get { return T("Вложения", "Attachments"); } }
		public static string Created { get { return T("Создано", "Created"); } }
		public static string Modified { get { return T("Изменено", "Modified"); } }
		public static string Expires { get { return T("Истекает", "Expires"); } }
		public static string Expired { get { return T("Срок действия истёк", "Expired"); } }

		public static string Copy { get { return T("Копировать", "Copy"); } }
		public static string Copied { get { return T("Скопировано", "Copied"); } }
		public static string Reveal { get { return T("Показать", "Show"); } }
		public static string Conceal { get { return T("Скрыть", "Hide"); } }
		public static string OpenUrl { get { return T("Открыть", "Open"); } }
		public static string Edit { get { return T("Изменить запись", "Edit entry"); } }
	}
}
