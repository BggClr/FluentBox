using System;
using System.IO;

namespace FluentBox
{
	/// <summary>Writes unexpected errors to %TEMP%\FluentBox.log (the theme must never break KeePass).</summary>
	internal static class Log
	{
		public static void Error(string strWhere, Exception ex)
		{
			try
			{
				string strPath = Path.Combine(Path.GetTempPath(), "FluentBox.log");
				File.AppendAllText(strPath, DateTime.Now.ToString("s") + " " + strWhere + ": " +
					((ex != null) ? ex.ToString() : "?") + Environment.NewLine);
			}
			catch (Exception) { }
		}
	}
}
