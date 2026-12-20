// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Nexus.Cloud.Remote;

/// <summary>
/// A file or folder on a remote server.
/// </summary>
/// <param name="Path">Absolute path, with "/" separators.</param>
/// <param name="Size">Size in bytes, or -1 when unknown.</param>
public sealed record RemoteEntry(string Name, string Path, bool IsDirectory, long Size, DateTimeOffset? Modified);
