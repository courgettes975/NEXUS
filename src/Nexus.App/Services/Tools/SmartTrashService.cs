// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Nexus.Automation.Trash;

namespace Files.App.Services.Tools
{
	/// <summary>
	/// Recycle bin with search, restore by date and automatic purge.
	/// </summary>
	internal static class SmartTrashService
	{
		/// <summary>Items of every recycle bin; Id is the path of the deleted item in the bin.</summary>
		public static async Task<List<TrashEntry>> ListAsync()
		{
			var items = await Ioc.Default.GetRequiredService<IStorageTrashBinService>().GetAllRecycleBinFoldersAsync();
			return items
				.Where(item => !string.IsNullOrEmpty(item.RecyclePath) && !string.IsNullOrEmpty(item.FilePath))
				.Select(item => new TrashEntry(
					item.RecyclePath!,
					item.FileName ?? SystemIO.Path.GetFileName(item.FilePath!),
					item.FilePath!,
					new DateTimeOffset(DateTime.SpecifyKind(item.RecycleDate, DateTimeKind.Local)),
					(long)item.FileSizeBytes,
					item.IsFolder))
				.ToList();
		}

		/// <summary>Puts the items back where they were; returns the number restored.</summary>
		public static Task<int> RestoreAsync(IReadOnlyList<TrashEntry> entries)
			=> Task.Run(() =>
			{
				var count = 0;
				foreach (var entry in entries)
				{
					try
					{
						var target = entry.OriginalPath;
						if (SystemIO.Path.Exists(target))
							target = FreePath(target, entry.IsFolder);

						SystemIO.Directory.CreateDirectory(SystemIO.Path.GetDirectoryName(target)!);
						if (entry.IsFolder)
							SystemIO.Directory.Move(entry.Id, target);
						else
							SystemIO.File.Move(entry.Id, target);

						DeleteInfoFile(entry.Id);
						count++;
					}
					catch (Exception ex)
					{
						App.Logger.LogWarning(ex, "Could not restore '{Path}' from the recycle bin", LogPathHelper.RedactPath(entry.OriginalPath));
					}
				}

				return count;
			});

		/// <summary>Deletes the items for good; returns the number deleted.</summary>
		public static Task<int> PurgeAsync(IReadOnlyList<TrashEntry> entries)
			=> Task.Run(() =>
			{
				var count = 0;
				foreach (var entry in entries)
				{
					try
					{
						if (entry.IsFolder && SystemIO.Directory.Exists(entry.Id))
							SystemIO.Directory.Delete(entry.Id, true);
						else if (SystemIO.File.Exists(entry.Id))
							SystemIO.File.Delete(entry.Id);

						DeleteInfoFile(entry.Id);
						count++;
					}
					catch (Exception ex)
					{
						App.Logger.LogWarning(ex, "Could not purge '{Path}' from the recycle bin", LogPathHelper.RedactPath(entry.OriginalPath));
					}
				}

				return count;
			});

		public static TrashPolicy Policy
		{
			get
			{
				var settings = Ioc.Default.GetRequiredService<IGeneralSettingsService>();
				return new TrashPolicy(Math.Max(0, settings.SmartTrashMaxAgeDays), Math.Max(0, settings.SmartTrashMaxSizeGB) * 1024L * 1024 * 1024);
			}
		}

		/// <summary>Applies the purge policy, if any; returns the number deleted.</summary>
		public static async Task<int> AutoPurgeAsync()
		{
			var policy = Policy;
			if (!policy.IsEnabled)
				return 0;

			var selected = TrashPlanner.SelectForPurge(await ListAsync(), policy, DateTimeOffset.Now);
			return selected.Count == 0 ? 0 : await PurgeAsync(selected);
		}

		// Windows keeps the original name and date in a $I file next to the $R item.
		private static void DeleteInfoFile(string recyclePath)
		{
			var name = SystemIO.Path.GetFileName(recyclePath);
			if (!name.StartsWith("$R", StringComparison.OrdinalIgnoreCase))
				return;

			var info = SystemIO.Path.Combine(SystemIO.Path.GetDirectoryName(recyclePath)!, "$I" + name[2..]);
			if (SystemIO.File.Exists(info))
				SystemIO.File.Delete(info);
		}

		private static string FreePath(string path, bool isFolder)
		{
			var folder = SystemIO.Path.GetDirectoryName(path)!;
			var name = isFolder ? SystemIO.Path.GetFileName(path) : SystemIO.Path.GetFileNameWithoutExtension(path);
			var extension = isFolder ? string.Empty : SystemIO.Path.GetExtension(path);
			for (var i = 2; ; i++)
			{
				var candidate = SystemIO.Path.Combine(folder, $"{name} ({i}){extension}");
				if (!SystemIO.Path.Exists(candidate))
					return candidate;
			}
		}
	}
}
