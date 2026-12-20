// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Nexus.Sync.Paths
{
	/// <summary>Ways to write a path for the clipboard.</summary>
	public enum PathFormat
	{
		Windows,
		Quoted,
		Unix,
		Wsl,
		FileUrl,
		Unc,
	}

	/// <summary>Suffix added by "Duplicate with suffix".</summary>
	public enum DuplicateSuffix
	{
		/// <summary>"rapport - copie.docx".</summary>
		Copy,

		/// <summary>"rapport_v2.docx", then v3...</summary>
		Version,

		/// <summary>"rapport_2026-12-20.docx".</summary>
		Date,
	}

	/// <summary>
	/// Path and name helpers of the NEXUS context menu.
	/// </summary>
	public static partial class PathNames
	{
		[GeneratedRegex(@"^(?<stem>.*?)_v(?<n>\d+)$", RegexOptions.CultureInvariant)]
		private static partial Regex VersionRegex();

		/// <param name="uncRootOf">Returns the share of a mapped drive ("Z:" to "\\serveur\partage"), or null.</param>
		public static string Format(string path, PathFormat format, string machineName, Func<string, string?>? uncRootOf = null)
			=> format switch
			{
				PathFormat.Quoted => $"\"{path}\"",
				PathFormat.Unix => path.Replace('\\', '/'),
				PathFormat.Wsl => ToWsl(path),
				PathFormat.FileUrl => ToFileUrl(path),
				PathFormat.Unc => ToUnc(path, machineName, uncRootOf),
				_ => path,
			};

		/// <summary>"C:\Users\a b" to "/mnt/c/Users/a b". UNC paths keep their slashes reversed only.</summary>
		public static string ToWsl(string path)
		{
			if (path.Length >= 2 && path[1] == ':' && char.IsAsciiLetter(path[0]))
				return "/mnt/" + char.ToLowerInvariant(path[0]) + path[2..].Replace('\\', '/').TrimEnd('/');

			return path.Replace('\\', '/');
		}

		/// <summary>"C:\a b\é.txt" to "file:///C:/a%20b/%C3%A9.txt".</summary>
		public static string ToFileUrl(string path)
		{
			var isUnc = path.StartsWith(@"\\", StringComparison.Ordinal);
			var parts = (isUnc ? path[2..] : path).Split(['\\', '/']);
			var builder = new StringBuilder(isUnc ? "file://" : "file:///");
			for (var i = 0; i < parts.Length; i++)
			{
				if (i > 0)
					builder.Append('/');

				var part = parts[i];
				builder.Append(i == 0 && !isUnc && part.Length == 2 && part[1] == ':' ? part : Uri.EscapeDataString(part));
			}

			return builder.ToString();
		}

		/// <summary>The share of a mapped drive, or the administrative share of the computer (\\PC\C$\...).</summary>
		public static string ToUnc(string path, string machineName, Func<string, string?>? uncRootOf = null)
		{
			if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length < 2 || path[1] != ':')
				return path;

			var drive = path[..2].ToUpperInvariant();
			var rest = path.Length > 2 ? path[2..].TrimStart('\\') : string.Empty;
			var root = uncRootOf?.Invoke(drive) ?? $@"\\{machineName}\{char.ToUpperInvariant(path[0])}$";
			return rest.Length == 0 ? root : $@"{root.TrimEnd('\\')}\{rest}";
		}

		/// <summary>Free path for a copy of <paramref name="path"/> with the suffix, in the same folder.</summary>
		public static string DuplicatePath(string path, DuplicateSuffix suffix, DateTime today, bool isFolder = false, string copyWord = "copie")
		{
			var folder = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path))!;
			var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
			var extension = isFolder ? string.Empty : Path.GetExtension(name);
			var stem = name[..^extension.Length];

			string Candidate(int n) => suffix switch
			{
				DuplicateSuffix.Version => VersionRegex().Match(stem) is { Success: true } match
					? $"{match.Groups["stem"].Value}_v{int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture) + n}{extension}"
					: $"{stem}_v{n + 1}{extension}",
				DuplicateSuffix.Date => n == 1
					? $"{stem}_{today:yyyy-MM-dd}{extension}"
					: $"{stem}_{today:yyyy-MM-dd} ({n}){extension}",
				_ => n == 1
					? $"{stem} - {copyWord}{extension}"
					: $"{stem} - {copyWord} ({n}){extension}",
			};

			for (var n = 1; ; n++)
			{
				var candidate = Path.Combine(folder, Candidate(n));
				if (!File.Exists(candidate) && !Directory.Exists(candidate))
					return candidate;
			}
		}

		/// <summary>Free path of a folder named after the date, "2026-12-20", then "2026-12-20 (2)".</summary>
		public static string DatedFolderPath(string parent, DateTime today, string format = "yyyy-MM-dd")
		{
			var name = today.ToString(format, CultureInfo.InvariantCulture);
			var path = Path.Combine(parent, name);
			for (var i = 2; File.Exists(path) || Directory.Exists(path); i++)
				path = Path.Combine(parent, $"{name} ({i})");

			return path;
		}
	}
}
