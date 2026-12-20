// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using System.Text.RegularExpressions;

namespace Nexus.Sync.Paths
{
	public enum PathIssueKind
	{
		/// <summary>The full path is longer than the limit (260 characters by default), which blocks many programs.</summary>
		PathTooLong,

		/// <summary>One name is longer than 255 characters.</summary>
		NameTooLong,

		/// <summary>CON, PRN, AUX, NUL, COM1..9, LPT1..9, with or without extension.</summary>
		ReservedName,

		/// <summary>The name ends with a dot or a space.</summary>
		TrailingDotOrSpace,

		/// <summary>The name starts with a space.</summary>
		LeadingSpace,

		/// <summary>The name contains a character Windows or cloud services refuse.</summary>
		InvalidCharacter,

		/// <summary>The name is refused by OneDrive and SharePoint (_vti_, .lock, desktop.ini...).</summary>
		CloudUnsupported,
	}

	/// <summary>One problem, and the new name proposed to fix it, or null if it cannot be fixed by renaming.</summary>
	public sealed record PathIssue(string Path, bool IsFolder, PathIssueKind Kind, string? ProposedName);

	public sealed record PathFixResult(int Renamed, IReadOnlyList<(string Path, string Error)> Failures);

	/// <summary>
	/// Finds the names and paths that block copies, backups and cloud sync, and renames them.
	/// </summary>
	public static partial class PathIssueScanner
	{
		public const int DefaultMaxPath = 260;
		public const int MaxName = 255;

		private static readonly char[] InvalidCharacters = ['<', '>', ':', '"', '|', '?', '*', '/', '\\'];
		private static readonly string[] CloudRefusedNames = [".lock", "desktop.ini", "thumbs.db", ".ds_store"];

		[GeneratedRegex(@"^(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])(\..*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
		private static partial Regex ReservedRegex();

		/// <summary>Checks every file and folder under <paramref name="folder"/>, the folder itself left out.</summary>
		public static IReadOnlyList<PathIssue> Scan(string folder, int maxPath = DefaultMaxPath, bool checkCloud = true, CancellationToken cancellationToken = default)
		{
			var issues = new List<PathIssue>();
			var options = new EnumerationOptions
			{
				RecurseSubdirectories = true,
				IgnoreInaccessible = true,
				AttributesToSkip = FileAttributes.ReparsePoint,
				ReturnSpecialDirectories = false,
			};

			foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos("*", options))
			{
				cancellationToken.ThrowIfCancellationRequested();
				issues.AddRange(Check(entry.FullName, entry is DirectoryInfo, maxPath, checkCloud));
			}

			return issues;
		}

		/// <summary>The problems of one path, the most important first.</summary>
		public static IEnumerable<PathIssue> Check(string path, bool isFolder, int maxPath = DefaultMaxPath, bool checkCloud = true)
		{
			var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(path));
			var kinds = new List<PathIssueKind>();
			if (name.IndexOfAny(InvalidCharacters) >= 0 || name.Any(char.IsControl))
				kinds.Add(PathIssueKind.InvalidCharacter);
			if (ReservedRegex().IsMatch(name.TrimEnd('.', ' ')))
				kinds.Add(PathIssueKind.ReservedName);
			if (name.Length > 0 && (name[^1] == '.' || name[^1] == ' '))
				kinds.Add(PathIssueKind.TrailingDotOrSpace);
			if (name.StartsWith(' '))
				kinds.Add(PathIssueKind.LeadingSpace);
			if (checkCloud && IsCloudRefused(name, isFolder))
				kinds.Add(PathIssueKind.CloudUnsupported);
			if (name.Length > MaxName)
				kinds.Add(PathIssueKind.NameTooLong);
			if (path.Length > maxPath)
				kinds.Add(PathIssueKind.PathTooLong);

			if (kinds.Count == 0)
				yield break;

			var proposed = ProposeName(path, isFolder, maxPath, checkCloud);
			foreach (var kind in kinds)
				yield return new PathIssue(path, isFolder, kind, proposed);
		}

		/// <summary>A name without the problems, shortened if needed to fit <paramref name="maxPath"/>. Null if no name can fit.</summary>
		public static string? ProposeName(string path, bool isFolder, int maxPath = DefaultMaxPath, bool checkCloud = true)
		{
			var parent = System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(path)) ?? string.Empty;
			var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(path));
			var builder = new StringBuilder(name.Length);
			foreach (var c in name)
				builder.Append(InvalidCharacters.Contains(c) || char.IsControl(c) ? '_' : c);

			var clean = builder.ToString().Trim().TrimEnd('.').Trim();
			if (clean.Length == 0)
				clean = "_";

			var extension = isFolder ? string.Empty : System.IO.Path.GetExtension(clean);
			var stem = clean[..^extension.Length];
			if (ReservedRegex().IsMatch(clean) || (checkCloud && IsCloudRefused(clean, isFolder)))
				stem += "_";

			if (stem.Length == 0)
				stem = "_";

			var room = Math.Min(MaxName, maxPath - parent.Length - 1) - extension.Length;
			if (room < 1)
				return null;

			if (stem.Length > room)
				stem = stem[..room].TrimEnd('.', ' ');

			var proposed = stem + extension;
			return proposed == name ? null : proposed;
		}

		/// <summary>Renames each path once, to its proposed name or a free variant of it. Deepest paths first.</summary>
		public static PathFixResult Fix(IEnumerable<PathIssue> issues)
		{
			var renamed = 0;
			var failures = new List<(string, string)>();
			var targets = issues
				.Where(issue => issue.ProposedName is not null)
				.GroupBy(issue => issue.Path, StringComparer.OrdinalIgnoreCase)
				.Select(group => group.First())
				.OrderByDescending(issue => issue.Path.Count(c => c is '\\' or '/'));

			foreach (var issue in targets)
			{
				try
				{
					var parent = System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(issue.Path))!;
					var target = FreeName(parent, issue.ProposedName!, issue.IsFolder);
					if (issue.IsFolder)
						Directory.Move(Extended(issue.Path), Extended(target));
					else
						File.Move(Extended(issue.Path), Extended(target));

					renamed++;
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
				{
					failures.Add((issue.Path, ex.Message));
				}
			}

			return new PathFixResult(renamed, failures);
		}

		/// <summary>Adds the \\?\ prefix on Windows so that names with trailing dots and long paths are used as they are.</summary>
		public static string Extended(string path)
		{
			if (!OperatingSystem.IsWindows() || path.StartsWith(@"\\?\", StringComparison.Ordinal))
				return path;

			return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
		}

		private static bool IsCloudRefused(string name, bool isFolder)
			=> name.StartsWith("~$", StringComparison.Ordinal) ||
				name.Contains("_vti_", StringComparison.OrdinalIgnoreCase) ||
				(isFolder && name.Equals("forms", StringComparison.OrdinalIgnoreCase)) ||
				CloudRefusedNames.Contains(name, StringComparer.OrdinalIgnoreCase);

		private static string FreeName(string parent, string name, bool isFolder)
		{
			var path = System.IO.Path.Combine(parent, name);
			var extension = isFolder ? string.Empty : System.IO.Path.GetExtension(name);
			var stem = name[..^extension.Length];
			for (var i = 2; File.Exists(Extended(path)) || Directory.Exists(Extended(path)); i++)
				path = System.IO.Path.Combine(parent, $"{stem} ({i}){extension}");

			return path;
		}
	}
}
