// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nexus.Automation.Trash
{
	/// <summary>One item of the recycle bin.</summary>
	public sealed record TrashEntry(string Id, string Name, string OriginalPath, DateTimeOffset DeletedAt, long Size, bool IsFolder);

	/// <summary>Automatic purge limits. 0 turns a limit off.</summary>
	public sealed record TrashPolicy(int MaxAgeDays, long MaxTotalBytes)
	{
		public bool IsEnabled
			=> MaxAgeDays > 0 || MaxTotalBytes > 0;
	}

	/// <summary>
	/// Chooses what the automatic purge removes, and filters the recycle bin for the smart trash window.
	/// </summary>
	public static class TrashPlanner
	{
		/// <summary>
		/// Returns the items older than the age limit, then the oldest items until the total size fits the size limit.
		/// </summary>
		public static IReadOnlyList<TrashEntry> SelectForPurge(IEnumerable<TrashEntry> entries, TrashPolicy policy, DateTimeOffset now)
		{
			var all = entries.OrderBy(entry => entry.DeletedAt).ToList();
			var purge = new List<TrashEntry>();
			if (!policy.IsEnabled)
				return purge;

			if (policy.MaxAgeDays > 0)
			{
				var limit = now - TimeSpan.FromDays(policy.MaxAgeDays);
				purge.AddRange(all.Where(entry => entry.DeletedAt < limit));
			}

			if (policy.MaxTotalBytes > 0)
			{
				var kept = all.Except(purge).ToList();
				var total = kept.Sum(entry => Math.Max(0, entry.Size));
				foreach (var entry in kept)
				{
					if (total <= policy.MaxTotalBytes)
						break;

					purge.Add(entry);
					total -= Math.Max(0, entry.Size);
				}
			}

			return purge;
		}

		/// <summary>
		/// Keeps the items whose name or original folder contains every word of the query, deleted between the two dates.
		/// </summary>
		public static IEnumerable<TrashEntry> Filter(IEnumerable<TrashEntry> entries, string? query, DateTimeOffset? from, DateTimeOffset? to)
		{
			var words = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			return entries.Where(entry =>
				(from is null || entry.DeletedAt >= from) &&
				(to is null || entry.DeletedAt <= to) &&
				words.All(word => entry.Name.Contains(word, StringComparison.OrdinalIgnoreCase) || entry.OriginalPath.Contains(word, StringComparison.OrdinalIgnoreCase)));
		}

		/// <summary>Items deleted on or after the given time, to restore everything deleted since then.</summary>
		public static IEnumerable<TrashEntry> DeletedSince(IEnumerable<TrashEntry> entries, DateTimeOffset since)
			=> entries.Where(entry => entry.DeletedAt >= since);
	}
}
