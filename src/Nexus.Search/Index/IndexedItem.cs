// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Nexus.Search.Index;

/// <summary>
/// A file or folder found by the instant search.
/// </summary>
public sealed record IndexedItem(string Path, string Name, bool IsDirectory, long Size, DateTime ModifiedUtc)
{
	public string Folder
		=> System.IO.Path.GetDirectoryName(Path) ?? string.Empty;
}
