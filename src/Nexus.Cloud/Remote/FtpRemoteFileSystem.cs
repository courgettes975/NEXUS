// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using FluentFTP;
using System.Net;
using System.Net.Security;

namespace Nexus.Cloud.Remote;

/// <summary>
/// FTP and FTPS (explicit TLS) through FluentFTP.
/// </summary>
/// <remarks>
/// Uses the blocking client on worker threads: inside the packaged app, the asynchronous client never
/// received the server's welcome message and timed out, while blocking socket reads (as SSH.NET does) work.
/// </remarks>
public sealed class FtpRemoteFileSystem : IRemoteFileSystem
{
	private readonly FtpClient _client;
	private readonly RemoteTrustGate _trust;

	/// <param name="log">Receives FluentFTP's trace (passwords are masked), for diagnostics.</param>
	public FtpRemoteFileSystem(RemoteConnection connection, string? password, RemoteTrustPrompt? trustPrompt, Action<string>? log = null)
	{
		Connection = connection;
		_trust = new RemoteTrustGate(connection, trustPrompt);

		var userName = string.IsNullOrEmpty(connection.UserName) ? "anonymous" : connection.UserName;
		_client = new FtpClient(connection.Host, new NetworkCredential(userName, password ?? string.Empty), connection.EffectivePort);
		_client.Config.EncryptionMode = connection.Protocol == RemoteProtocol.Ftps ? FtpEncryptionMode.Explicit : FtpEncryptionMode.None;
		_client.Config.ValidateAnyCertificate = false;
		_client.ValidateCertificate += (_, e) =>
			e.Accept = _trust.Check(RemoteTrustGate.CertificateFingerprint(e.Certificate), e.PolicyErrors == SslPolicyErrors.None);

		if (log is not null)
			_client.LegacyLogger = (level, message) => log($"{level}: {message}");
	}

	public RemoteConnection Connection { get; }

	public string? NewTrustedFingerprint
		=> _trust.NewTrustedFingerprint;

	public Task ConnectAsync(CancellationToken cancellationToken = default)
		=> Task.Run(() =>
		{
			// Closing the socket is the only way to stop a blocking connect.
			using var registration = cancellationToken.Register(_client.Dispose);
			try
			{
				_client.Connect();
			}
			catch (Exception) when (cancellationToken.IsCancellationRequested)
			{
				throw new OperationCanceledException(cancellationToken);
			}
		}, cancellationToken);

	public Task<IReadOnlyList<RemoteEntry>> ListAsync(string path, CancellationToken cancellationToken = default)
		=> Task.Run(() =>
		{
			var folder = RemotePath.Normalize(path);
			return RemoteStreams.Sort(_client.GetListing(folder)
				.Where(item => item.Name is not "." and not ".." && item.Type is FtpObjectType.File or FtpObjectType.Directory or FtpObjectType.Link)
				.Select(item => new RemoteEntry(
					item.Name,
					RemotePath.Combine(folder, item.Name),
					item.Type == FtpObjectType.Directory || (item.Type == FtpObjectType.Link && item.LinkObject?.Type == FtpObjectType.Directory),
					item.Type == FtpObjectType.Directory ? -1 : item.Size,
					item.Modified == DateTime.MinValue ? null : new DateTimeOffset(DateTime.SpecifyKind(item.Modified, DateTimeKind.Utc)))));
		}, cancellationToken);

	public Task DownloadAsync(string remotePath, Stream destination, IProgress<long>? progress = null, CancellationToken cancellationToken = default)
		=> RunTransferAsync(report =>
		{
			if (!_client.DownloadStream(destination, RemotePath.Normalize(remotePath), 0, report))
				throw new IOException($"Download failed: {remotePath}");
		}, progress, cancellationToken);

	public Task UploadAsync(Stream source, string remotePath, IProgress<long>? progress = null, CancellationToken cancellationToken = default)
		=> RunTransferAsync(report =>
		{
			if (_client.UploadStream(source, RemotePath.Normalize(remotePath), FtpRemoteExists.Overwrite, false, report) == FtpStatus.Failed)
				throw new IOException($"Upload failed: {remotePath}");
		}, progress, cancellationToken);

	public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken = default)
		=> Task.Run(() => _client.CreateDirectory(RemotePath.Normalize(path)), cancellationToken);

	public Task DeleteAsync(RemoteEntry entry, CancellationToken cancellationToken = default)
		=> Task.Run(() =>
		{
			if (entry.IsDirectory)
				_client.DeleteDirectory(entry.Path);
			else
				_client.DeleteFile(entry.Path);
		}, cancellationToken);

	public Task RenameAsync(string path, string newPath, CancellationToken cancellationToken = default)
		=> Task.Run(() => _client.Rename(RemotePath.Normalize(path), RemotePath.Normalize(newPath)), cancellationToken);

	public ValueTask DisposeAsync()
	{
		try
		{
			if (_client.IsConnected)
				_client.Disconnect();
		}
		catch (Exception)
		{
			// The server may already have closed the connection.
		}

		_client.Dispose();
		return ValueTask.CompletedTask;
	}

	/// <summary>Runs a blocking transfer; cancellation is checked at each progress report.</summary>
	private static Task RunTransferAsync(Action<Action<FtpProgress>> transfer, IProgress<long>? progress, CancellationToken cancellationToken)
		=> Task.Run(() =>
		{
			try
			{
				transfer(value =>
				{
					cancellationToken.ThrowIfCancellationRequested();
					progress?.Report(value.TransferredBytes);
				});
			}
			catch (Exception ex) when (ex is not OperationCanceledException && cancellationToken.IsCancellationRequested)
			{
				// FluentFTP wraps the exception thrown by the progress callback.
				throw new OperationCanceledException(cancellationToken);
			}
		}, cancellationToken);
}
