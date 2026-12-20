// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nexus.Automation.Rules;

namespace Nexus.Automation.Watch
{
	[JsonConverter(typeof(JsonStringEnumConverter<WatchChange>))]
	public enum WatchChange
	{
		Created,
		Changed,
		Deleted,
		Renamed,

		/// <summary>A file grew by more than the alert size.</summary>
		Grew,

		/// <summary>The folder went over its size limit.</summary>
		FolderTooBig,
	}

	/// <summary>A watched folder and what raises an alert.</summary>
	public sealed record FolderWatch
	{
		public string Id { get; init; } = Guid.NewGuid().ToString("N");

		public string Folder { get; init; } = string.Empty;

		public bool Enabled { get; init; } = true;

		public bool IncludeSubfolders { get; init; }

		/// <summary>Name patterns separated by ";". Empty watches every file.</summary>
		public string Patterns { get; init; } = string.Empty;

		public bool OnCreated { get; init; } = true;

		public bool OnChanged { get; init; }

		public bool OnDeleted { get; init; }

		/// <summary>Alert when one file grows by this many bytes, or 0.</summary>
		public long GrowthAlertBytes { get; init; }

		/// <summary>Alert when the whole folder goes over this size, or 0.</summary>
		public long MaxFolderBytes { get; init; }
	}

	/// <summary>One alert of a watch.</summary>
	public sealed record WatchAlert(DateTime TimeUtc, string WatchId, WatchChange Change, string Path, long Size);

	/// <summary>
	/// Decides which file system changes of a watch raise an alert.
	/// </summary>
	public static class WatchFilter
	{
		public static bool Accepts(FolderWatch watch, WatchChange change, string path)
		{
			if (!watch.Enabled || !IsInScope(watch, path))
				return false;

			var name = Path.GetFileName(path);
			if (name.StartsWith("~$", StringComparison.Ordinal) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
				return false;

			var patterns = watch.Patterns.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			if (patterns.Length > 0 && !patterns.Any(pattern => RuleMatcher.WildcardMatch(pattern, name)))
				return false;

			return change switch
			{
				WatchChange.Created or WatchChange.Renamed => watch.OnCreated,
				WatchChange.Changed => watch.OnChanged,
				WatchChange.Deleted => watch.OnDeleted,
				_ => true,
			};
		}

		public static bool IsInScope(FolderWatch watch, string path)
		{
			var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(watch.Folder));
			var parent = Path.GetDirectoryName(Path.GetFullPath(path));
			if (parent is null)
				return false;

			if (string.Equals(parent, folder, StringComparison.OrdinalIgnoreCase))
				return true;

			return watch.IncludeSubfolders && parent.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
		}
	}

	/// <summary>
	/// Remembers file sizes to tell when a file grows abnormally, and the folder size against its limit.
	/// Each file and each folder raises at most one alert until it goes back under the limit.
	/// </summary>
	public sealed class GrowthTracker
	{
		private readonly Dictionary<string, long> _baselines = new(StringComparer.OrdinalIgnoreCase);
		private readonly HashSet<string> _alerted = new(StringComparer.OrdinalIgnoreCase);
		private readonly HashSet<string> _bigFolders = new(StringComparer.OrdinalIgnoreCase);

		/// <summary>Records the size of a file. True when it grew by the alert size since it was first seen.</summary>
		public bool ObserveFile(FolderWatch watch, string path, long size)
		{
			if (!_baselines.TryGetValue(path, out var baseline) || size < baseline)
			{
				_baselines[path] = size;
				_alerted.Remove(path);
				return false;
			}

			if (watch.GrowthAlertBytes <= 0 || size - baseline < watch.GrowthAlertBytes || !_alerted.Add(path))
				return false;

			return true;
		}

		public void Forget(string path)
		{
			_baselines.Remove(path);
			_alerted.Remove(path);
		}

		/// <summary>True the first time the folder goes over its limit.</summary>
		public bool ObserveFolder(FolderWatch watch, long totalSize)
		{
			if (watch.MaxFolderBytes <= 0 || totalSize <= watch.MaxFolderBytes)
			{
				_bigFolders.Remove(watch.Id);
				return false;
			}

			return _bigFolders.Add(watch.Id);
		}
	}

	/// <summary>Saves the watches in watches.json.</summary>
	public sealed class WatchStore(string folder)
	{
		private readonly string _path = Path.Combine(folder, "watches.json");

		public List<FolderWatch> Load()
		{
			try
			{
				if (!File.Exists(_path))
					return [];

				using var stream = File.OpenRead(_path);
				return JsonSerializer.Deserialize(stream, WatchJsonContext.Default.ListFolderWatch) ?? [];
			}
			catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
			{
				return [];
			}
		}

		public void Save(IEnumerable<FolderWatch> watches)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
			var temp = _path + ".tmp";
			using (var stream = File.Create(temp))
				JsonSerializer.Serialize(stream, watches.ToList(), WatchJsonContext.Default.ListFolderWatch);

			File.Move(temp, _path, true);
		}
	}

	[JsonSerializable(typeof(List<FolderWatch>))]
	[JsonSourceGenerationOptions(WriteIndented = true)]
	internal sealed partial class WatchJsonContext : JsonSerializerContext
	{
	}
}
