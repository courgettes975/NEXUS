// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Nexus.Automation.Rules;

namespace Nexus.Automation.Sorting
{
	/// <summary>How the files of the folder are grouped.</summary>
	public enum SortMode
	{
		/// <summary>Images, PDF, Videos...</summary>
		ByType,

		/// <summary>Images\2026-12, PDF\2026-11...</summary>
		ByTypeThenMonth,

		/// <summary>2026-12, 2026-11...</summary>
		ByMonth,

		/// <summary>Web site the file was downloaded from, read from the Mark of the Web.</summary>
		BySource,
	}

	public sealed record SortOptions
	{
		public SortMode Mode { get; init; } = SortMode.ByType;

		/// <summary>Leaves files changed less than this many days ago, or 0.</summary>
		public int OlderThanDays { get; init; }
	}

	/// <summary>One planned move, shown before anything is changed.</summary>
	public sealed record SortMove(string Source, string Target, string Group);

	public sealed record SortResult(int Moved, IReadOnlyList<(string Path, string Error)> Failures);

	/// <summary>
	/// Plans and applies the sort of a downloads folder: only the files directly in it are moved.
	/// </summary>
	public static class DownloadsSorter
	{
		public const string UnknownSource = "Source inconnue";

		private static readonly string[] PartialExtensions = [".crdownload", ".part", ".partial", ".download", ".tmp", ".nexuspart", ".opdownload"];

		/// <param name="sourceOf">Returns the site of a file, or null. Used by <see cref="SortMode.BySource"/>.</param>
		public static IReadOnlyList<SortMove> Plan(string folder, SortOptions options, DateTime nowUtc, Func<string, string?>? sourceOf = null)
		{
			var moves = new List<SortMove>();
			var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var file in new DirectoryInfo(folder).EnumerateFiles().OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase))
			{
				if (!IsSortable(file, options, nowUtc))
					continue;

				var group = GroupOf(file, options.Mode, sourceOf);
				var target = Unique(Path.Combine(folder, group, file.Name), taken);
				taken.Add(target);
				moves.Add(new SortMove(file.FullName, target, group));
			}

			return moves;
		}

		public static SortResult Apply(IEnumerable<SortMove> moves)
		{
			var moved = 0;
			var failures = new List<(string, string)>();
			foreach (var move in moves)
			{
				try
				{
					if (!File.Exists(move.Source))
						continue;

					Directory.CreateDirectory(Path.GetDirectoryName(move.Target)!);
					File.Move(move.Source, RuleMatcher.UniquePath(move.Target));
					moved++;
				}
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
				{
					failures.Add((move.Source, ex.Message));
				}
			}

			return new SortResult(moved, failures);
		}

		/// <summary>Reads the host of HostUrl (or ReferrerUrl) in the content of a Zone.Identifier stream.</summary>
		public static string? HostOf(string? zoneIdentifier)
		{
			if (string.IsNullOrEmpty(zoneIdentifier))
				return null;

			string? referrer = null;
			foreach (var line in zoneIdentifier.Split('\n', StringSplitOptions.TrimEntries))
			{
				if (line.StartsWith("HostUrl=", StringComparison.OrdinalIgnoreCase))
				{
					var host = HostOfUrl(line["HostUrl=".Length..]);
					if (host is not null)
						return host;
				}
				else if (line.StartsWith("ReferrerUrl=", StringComparison.OrdinalIgnoreCase))
				{
					referrer = HostOfUrl(line["ReferrerUrl=".Length..]);
				}
			}

			return referrer;
		}

		private static string? HostOfUrl(string url)
		{
			if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "ftp") || uri.Host.Length == 0)
				return null;

			var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
			return string.Concat(host.Split(Path.GetInvalidFileNameChars()));
		}

		private static bool IsSortable(FileInfo file, SortOptions options, DateTime nowUtc)
			=> !PartialExtensions.Contains(file.Extension, StringComparer.OrdinalIgnoreCase) &&
				!file.Name.StartsWith("~$", StringComparison.Ordinal) &&
				!file.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) &&
				(file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 &&
				(options.OlderThanDays <= 0 || nowUtc - file.LastWriteTimeUtc >= TimeSpan.FromDays(options.OlderThanDays));

		private static string GroupOf(FileInfo file, SortMode mode, Func<string, string?>? sourceOf)
		{
			var month = file.LastWriteTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);
			return mode switch
			{
				SortMode.ByTypeThenMonth => Path.Combine(RuleMatcher.TypeFolderOf(file.Extension), month),
				SortMode.ByMonth => month,
				SortMode.BySource => sourceOf?.Invoke(file.FullName) is { Length: > 0 } source ? source : UnknownSource,
				_ => RuleMatcher.TypeFolderOf(file.Extension),
			};
		}

		private static string Unique(string path, HashSet<string> taken)
		{
			var candidate = RuleMatcher.UniquePath(path);
			if (!taken.Contains(candidate))
				return candidate;

			var folder = Path.GetDirectoryName(path)!;
			var name = Path.GetFileNameWithoutExtension(path);
			var extension = Path.GetExtension(path);
			for (var i = 2; ; i++)
			{
				candidate = RuleMatcher.UniquePath(Path.Combine(folder, $"{name} ({i}){extension}"));
				if (!taken.Contains(candidate))
					return candidate;
			}
		}
	}
}
