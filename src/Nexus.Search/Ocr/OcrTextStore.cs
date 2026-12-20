// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Search.Ocr;

/// <summary>Where the recognized text of a file is kept, and the state of the file when it was read.</summary>
public sealed record OcrEntry(string TextFile, long Size, DateTime ModifiedUtc);

/// <summary>
/// Keeps the text recognized in images and scanned PDF files, so that the content search finds them.
/// Text of a file that changed since it was read is ignored.
/// </summary>
public sealed class OcrTextStore
{
	private readonly string _folder;
	private readonly string _indexPath;
	private readonly Lock _lock = new();
	private Dictionary<string, OcrEntry> _entries;

	public OcrTextStore(string folder)
	{
		_folder = folder;
		_indexPath = Path.Combine(folder, "index.json");
		_entries = LoadIndex();
	}

	public int Count
	{
		get
		{
			lock (_lock)
				return _entries.Count;
		}
	}

	/// <summary>True when the file has text that is still current. Cheap: checks the size and date only.</summary>
	public bool Has(string path, long size, DateTime modifiedUtc)
	{
		lock (_lock)
			return _entries.TryGetValue(path, out var entry) && IsCurrent(entry, size, modifiedUtc);
	}

	public string? TryGet(string path, long size, DateTime modifiedUtc)
	{
		OcrEntry? entry;
		lock (_lock)
		{
			if (!_entries.TryGetValue(path, out entry) || !IsCurrent(entry, size, modifiedUtc))
				return null;
		}

		try
		{
			return File.ReadAllText(Path.Combine(_folder, entry.TextFile), Encoding.UTF8);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	/// <summary>Reads the current state of the file and returns its text if it is still current.</summary>
	public string? TryGet(string path)
	{
		var info = new FileInfo(path);
		return info.Exists ? TryGet(path, info.Length, info.LastWriteTimeUtc) : null;
	}

	public void Save(string path, string text)
	{
		var info = new FileInfo(path);
		var textFile = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..32] + ".txt";
		Directory.CreateDirectory(_folder);
		File.WriteAllText(Path.Combine(_folder, textFile), text, new UTF8Encoding(false));
		lock (_lock)
		{
			_entries[path] = new OcrEntry(textFile, info.Length, info.LastWriteTimeUtc);
			WriteIndex();
		}
	}

	public void Remove(string path)
	{
		lock (_lock)
		{
			if (!_entries.Remove(path, out var entry))
				return;

			WriteIndex();
			try
			{
				File.Delete(Path.Combine(_folder, entry.TextFile));
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
			}
		}
	}

	private static bool IsCurrent(OcrEntry entry, long size, DateTime modifiedUtc)
		=> entry.Size == size && Math.Abs((entry.ModifiedUtc - modifiedUtc).TotalSeconds) < 2;

	private Dictionary<string, OcrEntry> LoadIndex()
	{
		try
		{
			if (File.Exists(_indexPath))
			{
				using var stream = File.OpenRead(_indexPath);
				var loaded = JsonSerializer.Deserialize(stream, OcrJsonContext.Default.DictionaryStringOcrEntry);
				if (loaded is not null)
					return new Dictionary<string, OcrEntry>(loaded, StringComparer.OrdinalIgnoreCase);
			}
		}
		catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
		{
		}

		return new Dictionary<string, OcrEntry>(StringComparer.OrdinalIgnoreCase);
	}

	private void WriteIndex()
	{
		Directory.CreateDirectory(_folder);
		var temp = _indexPath + ".tmp";
		using (var stream = File.Create(temp))
			JsonSerializer.Serialize(stream, _entries, OcrJsonContext.Default.DictionaryStringOcrEntry);

		File.Move(temp, _indexPath, true);
	}
}

[JsonSerializable(typeof(Dictionary<string, OcrEntry>))]
internal sealed partial class OcrJsonContext : JsonSerializerContext
{
}
