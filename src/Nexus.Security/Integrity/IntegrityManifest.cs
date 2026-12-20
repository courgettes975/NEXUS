// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace Nexus.Security.Integrity;

/// <summary>Fingerprint of one file.</summary>
public sealed record IntegrityEntry(string Path, string Sha256, long Size, DateTime ModifiedUtc);

/// <summary>Fingerprints of every file of a folder, saved in the folder itself.</summary>
public sealed record IntegrityManifest
{
	public int Version { get; init; } = 1;

	public DateTime CreatedUtc { get; init; }

	/// <summary>Paths relative to the folder, with "/" separators.</summary>
	public List<IntegrityEntry> Files { get; init; } = [];
}

[JsonConverter(typeof(JsonStringEnumConverter<IntegrityStatus>))]
public enum IntegrityStatus
{
	Unchanged,

	/// <summary>Content changed along with the modification date: an edit.</summary>
	Modified,

	/// <summary>Content changed but size and modification date did not: damaged on disk.</summary>
	Corrupted,

	Missing,

	Added,
}

public sealed record IntegrityDifference(string Path, IntegrityStatus Status);

public readonly record struct IntegrityProgress(int FilesDone, int FilesTotal, string CurrentPath);

public sealed record IntegrityReport(int Checked, IReadOnlyList<IntegrityDifference> Differences, IReadOnlyList<(string Path, string Error)> Failures)
{
	public bool IsIntact
		=> Differences.Count == 0 && Failures.Count == 0;

	public int Count(IntegrityStatus status)
		=> Differences.Count(difference => difference.Status == status);
}

/// <summary>
/// Creates and checks SHA-256 fingerprints of a folder. The manifest is the file <see cref="ManifestName"/> at the root of the folder,
/// and a sha256sum-compatible copy <see cref="ChecksumName"/> is written next to it.
/// </summary>
public static class IntegrityChecker
{
	public const string ManifestName = "nexus-integrite.json";
	public const string ChecksumName = "nexus-integrite.sha256";

	public static string ManifestPath(string folder)
		=> Path.Combine(folder, ManifestName);

	public static bool HasManifest(string folder)
		=> File.Exists(ManifestPath(folder));

	public static IntegrityManifest? LoadManifest(string folder)
	{
		try
		{
			using var stream = File.OpenRead(ManifestPath(folder));
			return JsonSerializer.Deserialize(stream, IntegrityJsonContext.Default.IntegrityManifest);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
		{
			return null;
		}
	}

	/// <summary>Fingerprints every file of the folder and saves the manifest. Returns the files that could not be read.</summary>
	public static async Task<IReadOnlyList<(string Path, string Error)>> CreateAsync(string folder, IProgress<IntegrityProgress>? progress = null, CancellationToken cancellationToken = default)
	{
		var files = ListFiles(folder);
		var entries = new List<IntegrityEntry>(files.Count);
		var failures = new List<(string, string)>();
		for (var i = 0; i < files.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var relative = files[i];
			progress?.Report(new IntegrityProgress(i, files.Count, relative));
			var full = FullPath(folder, relative);
			try
			{
				var info = new FileInfo(full);
				entries.Add(new IntegrityEntry(relative, await HashAsync(full, cancellationToken).ConfigureAwait(false), info.Length, info.LastWriteTimeUtc));
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				failures.Add((relative, ex.Message));
			}
		}

		var manifest = new IntegrityManifest { CreatedUtc = DateTime.UtcNow, Files = entries };
		var temp = ManifestPath(folder) + ".tmp";
		await using (var stream = File.Create(temp))
			await JsonSerializer.SerializeAsync(stream, manifest, IntegrityJsonContext.Default.IntegrityManifest, cancellationToken).ConfigureAwait(false);

		File.Move(temp, ManifestPath(folder), true);

		var checksums = new StringBuilder();
		foreach (var entry in entries)
			checksums.Append(entry.Sha256).Append(" *").Append(entry.Path).Append('\n');

		await File.WriteAllTextAsync(Path.Combine(folder, ChecksumName), checksums.ToString(), new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
		progress?.Report(new IntegrityProgress(files.Count, files.Count, string.Empty));
		return failures;
	}

	/// <summary>Compares the folder with its manifest.</summary>
	public static async Task<IntegrityReport> VerifyAsync(string folder, IProgress<IntegrityProgress>? progress = null, CancellationToken cancellationToken = default)
	{
		var manifest = LoadManifest(folder) ?? throw new FileNotFoundException("The folder has no integrity manifest.", ManifestPath(folder));
		var expected = manifest.Files.ToDictionary(entry => entry.Path, StringComparer.OrdinalIgnoreCase);
		var present = ListFiles(folder);
		var differences = new List<IntegrityDifference>();
		var failures = new List<(string, string)>();
		var done = 0;
		foreach (var relative in present)
		{
			cancellationToken.ThrowIfCancellationRequested();
			progress?.Report(new IntegrityProgress(done++, present.Count, relative));
			if (!expected.Remove(relative, out var entry))
			{
				differences.Add(new IntegrityDifference(relative, IntegrityStatus.Added));
				continue;
			}

			var full = FullPath(folder, relative);
			try
			{
				var info = new FileInfo(full);
				var hash = await HashAsync(full, cancellationToken).ConfigureAwait(false);
				if (string.Equals(hash, entry.Sha256, StringComparison.OrdinalIgnoreCase))
					continue;

				var sameStamp = info.Length == entry.Size && Math.Abs((info.LastWriteTimeUtc - entry.ModifiedUtc).TotalSeconds) < 2;
				differences.Add(new IntegrityDifference(relative, sameStamp ? IntegrityStatus.Corrupted : IntegrityStatus.Modified));
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				failures.Add((relative, ex.Message));
			}
		}

		differences.AddRange(expected.Keys.Select(path => new IntegrityDifference(path, IntegrityStatus.Missing)));
		progress?.Report(new IntegrityProgress(present.Count, present.Count, string.Empty));
		return new IntegrityReport(present.Count, differences.OrderBy(difference => difference.Path, StringComparer.OrdinalIgnoreCase).ToList(), failures);
	}

	public static async Task<string> HashAsync(string path, CancellationToken cancellationToken = default)
	{
		await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
		var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
		return Convert.ToHexStringLower(hash);
	}

	/// <summary>Relative paths of the files, links and the manifest files left out.</summary>
	private static List<string> ListFiles(string folder)
	{
		var root = Path.GetFullPath(folder);
		var options = new EnumerationOptions
		{
			RecurseSubdirectories = true,
			IgnoreInaccessible = true,
			AttributesToSkip = FileAttributes.ReparsePoint,
		};

		return Directory.EnumerateFiles(root, "*", options)
			.Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
			.Where(path => !path.Equals(ManifestName, StringComparison.OrdinalIgnoreCase) &&
				!path.Equals(ChecksumName, StringComparison.OrdinalIgnoreCase) &&
				!path.Equals(ManifestName + ".tmp", StringComparison.OrdinalIgnoreCase))
			.OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	private static string FullPath(string folder, string relative)
		=> Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
}

[JsonSerializable(typeof(IntegrityManifest))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal sealed partial class IntegrityJsonContext : JsonSerializerContext
{
}
