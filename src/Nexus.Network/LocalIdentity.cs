// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Nexus.Network;

/// <summary>
/// Identity this computer announces to the other NEXUS instances.
/// </summary>
/// <param name="Id">Stable identifier, persisted by the app.</param>
/// <param name="DisplayName">Name shown to other users, usually the Windows user name.</param>
/// <param name="MachineName">Computer name.</param>
public sealed record LocalIdentity(Guid Id, string DisplayName, string MachineName)
{
	public static LocalIdentity CreateDefault(Guid id)
		=> new(id, Environment.UserName, Environment.MachineName);
}
