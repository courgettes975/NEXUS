// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Nexus.Cloud.Remote;

public static class RemoteFileSystemFactory
{
	/// <summary>Creates a client for the connection; call <see cref="IRemoteFileSystem.ConnectAsync"/> before using it.</summary>
	/// <param name="log">Receives the FTP client's trace, for diagnostics.</param>
	public static IRemoteFileSystem Create(RemoteConnection connection, string? password, RemoteTrustPrompt? trustPrompt, Action<string>? log = null)
		=> connection.Protocol switch
		{
			RemoteProtocol.Ftp or RemoteProtocol.Ftps => new FtpRemoteFileSystem(connection, password, trustPrompt, log),
			RemoteProtocol.Sftp => new SftpRemoteFileSystem(connection, password, trustPrompt),
			_ => new WebDavRemoteFileSystem(connection, password, trustPrompt),
		};
}
