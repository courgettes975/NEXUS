// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Nexus.Network.Links;
using System.Net.Sockets;

namespace Files.App.Services.Tools
{
	/// <summary>One link in the share links window.</summary>
	public sealed record ShareLinkItem(string Token, string FileName, string FilePath, string Url, string ExpiresText, string DownloadsText, bool HasPassword, bool IsExpired);

	/// <summary>
	/// Temporary download links for the computers of the local network, served by NEXUS while it is open.
	/// </summary>
	public sealed class ShareLinkService : IDisposable
	{
		private readonly ShareLinkServer _server;

		public ShareLinkService()
		{
			_server = new ShareLinkServer(new ShareLinkStore(SystemIO.Path.Combine(AppStorage.LocalFolderPath, "ShareLinks")))
			{
				Texts = new ShareLinkTexts(
					Strings.ShareLinkPagePasswordTitle.GetLocalizedResource(),
					Strings.Password.GetLocalizedResource(),
					Strings.Download.GetLocalizedResource(),
					Strings.ShareLinkPageWrongPassword.GetLocalizedResource(),
					Strings.ShareLinkPageNotFound.GetLocalizedResource(),
					Strings.ShareLinkPageExpired.GetLocalizedResource(),
					Strings.ShareLinkPageTooManyAttempts.GetLocalizedResource()),
			};
			_server.Downloaded += Server_Downloaded;
		}

		/// <summary>Changed on the UI thread only.</summary>
		public ObservableCollection<ShareLinkItem> Links { get; } = [];

		public string Host
			=> ShareLinkServer.LocalAddresses().FirstOrDefault()?.ToString() ?? Environment.MachineName;

		/// <summary>Forgets expired links and starts serving the others. Call on the UI thread.</summary>
		public void StartIfNeeded()
		{
			_server.RemoveExpired();
			if (_server.Links.Count > 0)
				EnsureStarted();

			Refresh();
		}

		/// <summary>Creates a link and returns its address.</summary>
		public string Create(string filePath, TimeSpan lifetime, string? password, int maxDownloads)
		{
			EnsureStarted();
			var link = _server.Add(filePath, lifetime, password, maxDownloads);
			Refresh();
			return _server.UrlOf(link, Host);
		}

		public void Remove(string token)
		{
			_server.Remove(token);
			Refresh();
		}

		public void RemoveExpired()
		{
			_server.RemoveExpired();
			Refresh();
		}

		public void Refresh()
		{
			var now = DateTime.UtcNow;
			Links.Clear();
			foreach (var link in _server.Links.OrderByDescending(link => link.CreatedUtc))
			{
				var expired = link.IsExpired(now);
				Links.Add(new ShareLinkItem(
					link.Token,
					SystemIO.Path.GetFileName(link.FilePath),
					link.FilePath,
					_server.IsRunning ? _server.UrlOf(link, Host) : string.Empty,
					expired ? Strings.ShareLinkExpired.GetLocalizedResource() : Strings.ShareLinkExpiresOn.GetLocalizedFormatResource(link.ExpiresUtc.ToLocalTime().ToString("g")),
					link.MaxDownloads > 0 ? $"{link.Downloads} / {link.MaxDownloads}" : link.Downloads.ToString(),
					link.HasPassword,
					expired));
			}
		}

		public void Dispose()
			=> _server.Dispose();

		private void EnsureStarted()
		{
			if (_server.IsRunning)
				return;

			try
			{
				_server.Start(ShareLinkServer.DefaultPort);
			}
			catch (SocketException ex)
			{
				// Port taken: links still work on another port, only older addresses change.
				App.Logger.LogWarning(ex, "Share link port is in use, using another one");
				_server.Start(0);
			}
		}

		private void Server_Downloaded(object? sender, ShareLink link)
		{
			MainWindow.Instance.DispatcherQueue.TryEnqueue(Refresh);
			ToolNotifications.Show(Strings.ShareLinks.GetLocalizedResource(), Strings.ShareLinkDownloaded.GetLocalizedFormatResource(SystemIO.Path.GetFileName(link.FilePath)));
		}
	}
}
