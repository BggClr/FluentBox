using System;
using System.Security.Cryptography;
using System.Text;

using KeePassLib;
using KeePassLib.Security;

namespace FluentBox
{
	/// <summary>
	/// TOTP (RFC 6238) for the KeePass fields TimeOtp-* and for the
	/// "otp" field with an otpauth:// URI (KeePassXC, Strongbox).
	/// </summary>
	internal static class Totp
	{
		public sealed class Info
		{
			public byte[] Key;
			public int Digits = 6;
			public int Period = 30;
			public string Algorithm = "SHA1";
		}

		public static bool IsTotpField(string strName)
		{
			if (string.IsNullOrEmpty(strName)) return false;
			return strName.StartsWith("TimeOtp-", StringComparison.OrdinalIgnoreCase) ||
				string.Equals(strName, "otp", StringComparison.OrdinalIgnoreCase) ||
				string.Equals(strName, "TOTP Seed", StringComparison.OrdinalIgnoreCase) ||
				string.Equals(strName, "TOTP Settings", StringComparison.OrdinalIgnoreCase);
		}

		public static Info GetInfo(PwEntry pe)
		{
			if (pe == null) return null;
			try
			{
				Info i = GetKeePassInfo(pe);
				if (i == null) i = GetUriInfo(pe.Strings.ReadSafe("otp"));
				if (i == null)
				{
					string strSeed = pe.Strings.ReadSafe("TOTP Seed"); // KeeTrayTOTP / Tray TOTP
					if (!string.IsNullOrEmpty(strSeed))
					{
						i = new Info();
						i.Key = Base32Decode(strSeed);
						string strSet = pe.Strings.ReadSafe("TOTP Settings"); // "30;6"
						if (!string.IsNullOrEmpty(strSet))
						{
							string[] v = strSet.Split(';');
							int n;
							if ((v.Length > 0) && int.TryParse(v[0], out n) && (n > 0)) i.Period = n;
							if ((v.Length > 1) && int.TryParse(v[1], out n) && (n >= 6) && (n <= 10)) i.Digits = n;
						}
					}
				}
				if ((i == null) || (i.Key == null) || (i.Key.Length == 0)) return null;
				return i;
			}
			catch (Exception) { return null; }
		}

		private static Info GetKeePassInfo(PwEntry pe)
		{
			byte[] pbKey = null;
			ProtectedString ps;

			if ((ps = pe.Strings.Get("TimeOtp-Secret-Base32")) != null) pbKey = Base32Decode(ps.ReadString());
			else if ((ps = pe.Strings.Get("TimeOtp-Secret-Hex")) != null) pbKey = HexDecode(ps.ReadString());
			else if ((ps = pe.Strings.Get("TimeOtp-Secret-Base64")) != null) pbKey = Convert.FromBase64String(ps.ReadString().Trim());
			else if ((ps = pe.Strings.Get("TimeOtp-Secret")) != null) pbKey = Encoding.UTF8.GetBytes(ps.ReadString());

			if (pbKey == null) return null;

			Info i = new Info();
			i.Key = pbKey;

			int n;
			if (int.TryParse(pe.Strings.ReadSafe("TimeOtp-Length"), out n) && (n >= 1) && (n <= 10)) i.Digits = n;
			if (int.TryParse(pe.Strings.ReadSafe("TimeOtp-Period"), out n) && (n > 0)) i.Period = n;

			string strAlg = pe.Strings.ReadSafe("TimeOtp-Algorithm").ToUpperInvariant();
			if (strAlg.Contains("256")) i.Algorithm = "SHA256";
			else if (strAlg.Contains("512")) i.Algorithm = "SHA512";

			return i;
		}

		private static Info GetUriInfo(string strUri)
		{
			if (string.IsNullOrEmpty(strUri)) return null;
			strUri = strUri.Trim();

			Info i = new Info();

			if (!strUri.StartsWith("otpauth://", StringComparison.OrdinalIgnoreCase))
			{
				// KeeOtp format: key=...&step=30&size=6 or a plain Base32 secret
				if (strUri.IndexOf('=') < 0) { i.Key = Base32Decode(strUri); return i; }
			}
			else if (!strUri.StartsWith("otpauth://totp", StringComparison.OrdinalIgnoreCase))
				return null; // HOTP not supported

			int iQ = strUri.IndexOf('?');
			string strQuery = ((iQ >= 0) ? strUri.Substring(iQ + 1) : strUri);

			foreach (string strPair in strQuery.Split('&'))
			{
				int iEq = strPair.IndexOf('=');
				if (iEq <= 0) continue;
				string k = strPair.Substring(0, iEq).ToLowerInvariant();
				string v = Uri.UnescapeDataString(strPair.Substring(iEq + 1));
				int n;

				if ((k == "secret") || (k == "key")) i.Key = Base32Decode(v);
				else if (((k == "digits") || (k == "size")) && int.TryParse(v, out n) && (n >= 1) && (n <= 10)) i.Digits = n;
				else if (((k == "period") || (k == "step")) && int.TryParse(v, out n) && (n > 0)) i.Period = n;
				else if (k == "algorithm")
				{
					v = v.ToUpperInvariant();
					if (v.Contains("256")) i.Algorithm = "SHA256";
					else if (v.Contains("512")) i.Algorithm = "SHA512";
				}
			}

			return ((i.Key != null) ? i : null);
		}

		public static string Generate(Info i, out int nRemaining)
		{
			long lUnix = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
			long lCounter = lUnix / i.Period;
			nRemaining = i.Period - (int)(lUnix % i.Period);

			byte[] pbCounter = new byte[8];
			for (int b = 7; b >= 0; --b) { pbCounter[b] = (byte)(lCounter & 0xFF); lCounter >>= 8; }

			HMAC h;
			if (i.Algorithm == "SHA256") h = new HMACSHA256(i.Key);
			else if (i.Algorithm == "SHA512") h = new HMACSHA512(i.Key);
			else h = new HMACSHA1(i.Key);

			byte[] pbHash;
			using (h) { pbHash = h.ComputeHash(pbCounter); }

			int o = pbHash[pbHash.Length - 1] & 0x0F;
			int nBin = ((pbHash[o] & 0x7F) << 24) | (pbHash[o + 1] << 16) | (pbHash[o + 2] << 8) | pbHash[o + 3];

			long lMod = 1;
			for (int d = 0; d < i.Digits; ++d) lMod *= 10;
			long lCode = nBin % lMod;

			return lCode.ToString().PadLeft(i.Digits, '0');
		}

		private static byte[] Base32Decode(string str)
		{
			if (str == null) return null;
			const string strAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
			StringBuilder sb = new StringBuilder();
			foreach (char ch in str.ToUpperInvariant())
			{
				if ((ch == '=') || char.IsWhiteSpace(ch) || (ch == '-')) continue;
				sb.Append(ch);
			}
			string s = sb.ToString();

			byte[] pb = new byte[s.Length * 5 / 8];
			int nBuf = 0, nBits = 0, iOut = 0;
			foreach (char ch in s)
			{
				int v = strAlphabet.IndexOf(ch);
				if (v < 0) return null;
				nBuf = (nBuf << 5) | v;
				nBits += 5;
				if (nBits >= 8)
				{
					nBits -= 8;
					if (iOut < pb.Length) pb[iOut++] = (byte)((nBuf >> nBits) & 0xFF);
				}
			}
			return pb;
		}

		private static byte[] HexDecode(string str)
		{
			StringBuilder sb = new StringBuilder();
			foreach (char ch in str) { if (Uri.IsHexDigit(ch)) sb.Append(ch); }
			string s = sb.ToString();
			if ((s.Length % 2) != 0) return null;
			byte[] pb = new byte[s.Length / 2];
			for (int i = 0; i < pb.Length; ++i) pb[i] = Convert.ToByte(s.Substring(i * 2, 2), 16);
			return pb;
		}
	}
}
