// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using System.Text;

namespace Nexus.Network.Links;

/// <summary>Texts of the pages shown in the browser of the other computer.</summary>
public sealed record ShareLinkTexts(string PasswordTitle, string PasswordLabel, string DownloadButton, string WrongPassword, string NotFound, string Expired, string TooManyAttempts);

/// <summary>
/// Small HTTP server that serves temporary links to computers of the local network only.
/// One request per connection; the file is sent once the link and its password are checked.
/// </summary>
public sealed class ShareLinkServer : IDisposable
{
	public const int DefaultPort = 47802;

	private const int MaxHeaderBytes = 16 * 1024;
	private const int MaxBodyBytes = 4 * 1024;
	private const int MaxFailures = 5;
	private static readonly TimeSpan BlockTime = TimeSpan.FromMinutes(1);

	private readonly ConcurrentDictionary<string, ShareLink> _links = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<IPAddress, (int Count, DateTime Since)> _failures = new();
	private readonly ShareLinkStore? _store;
	private readonly Func<DateTime> _clock;
	private TcpListener? _listener;
	private CancellationTokenSource? _stop;

	public ShareLinkServer(ShareLinkStore? store = null, Func<DateTime>? clock = null)
	{
		_store = store;
		_clock = clock ?? (() => DateTime.UtcNow);
		foreach (var link in store?.Load() ?? [])
			_links[link.Token] = link;
	}

	public ShareLinkTexts Texts { get; set; } = new("Protected file", "Password", "Download", "Wrong password.", "This link does not exist.", "This link has expired.", "Too many attempts, try again in a minute.");

	/// <summary>Also accepts public addresses. Only for tests.</summary>
	internal bool AllowAnyClient { get; init; }

	public int Port { get; private set; }

	public bool IsRunning
		=> _listener is not null;

	public event EventHandler<ShareLink>? Downloaded;

	public IReadOnlyList<ShareLink> Links
		=> _links.Values.OrderBy(link => link.CreatedUtc).ToList();

	public void Start(int port = DefaultPort)
	{
		if (_listener is not null)
			return;

		TcpListener listener;
		if (Socket.OSSupportsIPv6)
		{
			listener = new TcpListener(IPAddress.IPv6Any, port);
			listener.Server.DualMode = true;
		}
		else
		{
			listener = new TcpListener(IPAddress.Any, port);
		}

		listener.Start();
		_listener = listener;
		Port = ((IPEndPoint)listener.LocalEndpoint).Port;
		_stop = new CancellationTokenSource();
		_ = AcceptLoopAsync(listener, _stop.Token);
	}

	public void Stop()
	{
		_stop?.Cancel();
		_listener?.Stop();
		_listener = null;
		_stop?.Dispose();
		_stop = null;
	}

	public ShareLink Add(string filePath, TimeSpan lifetime, string? password, int maxDownloads)
	{
		var link = ShareLink.Create(filePath, lifetime, password, maxDownloads, _clock());
		_links[link.Token] = link;
		Persist();
		return link;
	}

	public bool Remove(string token)
	{
		var removed = _links.TryRemove(token, out _);
		if (removed)
			Persist();

		return removed;
	}

	/// <summary>Forgets the expired links. Returns how many were removed.</summary>
	public int RemoveExpired()
	{
		var now = _clock();
		var count = 0;
		foreach (var link in _links.Values.Where(link => link.IsExpired(now)).ToList())
		{
			if (_links.TryRemove(link.Token, out _))
				count++;
		}

		if (count > 0)
			Persist();

		return count;
	}

	public string UrlOf(ShareLink link, string host)
		=> $"http://{(host.Contains(':') ? $"[{host}]" : host)}:{Port}/s/{link.Token}";

	/// <summary>IPv4 addresses of the active network adapters that are on a private network.</summary>
	public static IReadOnlyList<IPAddress> LocalAddresses()
		=> NetworkInterface.GetAllNetworkInterfaces()
			.Where(adapter => adapter.OperationalStatus == OperationalStatus.Up && adapter.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
			.SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
			.Select(address => address.Address)
			.Where(address => address.AddressFamily == AddressFamily.InterNetwork && IsLocalNetwork(address) && !IPAddress.IsLoopback(address))
			.ToList();

	/// <summary>Loopback, private, link-local and unique local addresses.</summary>
	public static bool IsLocalNetwork(IPAddress address)
	{
		if (address.IsIPv4MappedToIPv6)
			address = address.MapToIPv4();

		if (IPAddress.IsLoopback(address))
			return true;

		if (address.AddressFamily == AddressFamily.InterNetwork)
		{
			var bytes = address.GetAddressBytes();
			return bytes[0] == 10 ||
				(bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
				(bytes[0] == 192 && bytes[1] == 168) ||
				(bytes[0] == 169 && bytes[1] == 254);
		}

		return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal || address.IsIPv6SiteLocal;
	}

	public void Dispose()
		=> Stop();

	private void Persist()
	{
		try
		{
			_store?.Save(_links.Values);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	private async Task AcceptLoopAsync(TcpListener listener, CancellationToken cancellationToken)
	{
		while (!cancellationToken.IsCancellationRequested)
		{
			TcpClient client;
			try
			{
				client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException or InvalidOperationException)
			{
				return;
			}

			_ = Task.Run(() => HandleClientAsync(client, cancellationToken), CancellationToken.None);
		}
	}

	private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
	{
		using (client)
		{
			try
			{
				var remote = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
				using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
				timeout.CancelAfter(TimeSpan.FromSeconds(30));
				var stream = client.GetStream();
				if (!AllowAnyClient && !IsLocalNetwork(remote))
					return;

				var request = await ReadRequestAsync(stream, timeout.Token).ConfigureAwait(false);
				if (request is null)
				{
					await WriteHtmlAsync(stream, 400, Texts.NotFound, null, timeout.Token).ConfigureAwait(false);
					return;
				}

				timeout.CancelAfter(Timeout.InfiniteTimeSpan);
				await RespondAsync(stream, remote, request.Value, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException or UnauthorizedAccessException)
			{
			}
		}
	}

	private async Task RespondAsync(NetworkStream stream, IPAddress remote, (string Method, string Path, string Body) request, CancellationToken cancellationToken)
	{
		var path = request.Path.Split('?')[0];
		if (!path.StartsWith("/s/", StringComparison.Ordinal) || !_links.TryGetValue(path[3..], out var link))
		{
			await WriteHtmlAsync(stream, 404, Texts.NotFound, null, cancellationToken).ConfigureAwait(false);
			return;
		}

		var now = _clock();
		if (link.IsExpired(now) || !File.Exists(link.FilePath))
		{
			await WriteHtmlAsync(stream, 410, link.IsExpired(now) ? Texts.Expired : Texts.NotFound, null, cancellationToken).ConfigureAwait(false);
			return;
		}

		if (link.HasPassword)
		{
			if (IsBlocked(remote, now))
			{
				await WriteHtmlAsync(stream, 429, Texts.TooManyAttempts, null, cancellationToken).ConfigureAwait(false);
				return;
			}

			if (request.Method != "POST")
			{
				await WriteHtmlAsync(stream, 200, null, PasswordForm(link, error: false), cancellationToken).ConfigureAwait(false);
				return;
			}

			if (!link.CheckPassword(FormValue(request.Body, "password")))
			{
				RecordFailure(remote, now);
				await WriteHtmlAsync(stream, 403, null, PasswordForm(link, error: true), cancellationToken).ConfigureAwait(false);
				return;
			}

			_failures.TryRemove(remote, out _);
		}
		else if (request.Method is not ("GET" or "POST"))
		{
			await WriteHtmlAsync(stream, 405, Texts.NotFound, null, cancellationToken).ConfigureAwait(false);
			return;
		}

		// Counted before sending so that a limit of one download cannot be passed by parallel requests.
		var updated = link with { Downloads = link.Downloads + 1 };
		if (!_links.TryUpdate(link.Token, updated, link))
		{
			await WriteHtmlAsync(stream, 409, Texts.Expired, null, cancellationToken).ConfigureAwait(false);
			return;
		}

		Persist();
		await SendFileAsync(stream, link.FilePath, cancellationToken).ConfigureAwait(false);
		Downloaded?.Invoke(this, updated);
	}

	private bool IsBlocked(IPAddress remote, DateTime now)
		=> _failures.TryGetValue(remote, out var state) && state.Count >= MaxFailures && now - state.Since < BlockTime;

	private void RecordFailure(IPAddress remote, DateTime now)
		=> _failures.AddOrUpdate(remote, (1, now), (_, state) => now - state.Since >= BlockTime ? (1, now) : (state.Count + 1, state.Since));

	private string PasswordForm(ShareLink link, bool error)
	{
		var name = WebUtility.HtmlEncode(Path.GetFileName(link.FilePath));
		var message = error ? $"<p style=\"color:#c42b1c\">{WebUtility.HtmlEncode(Texts.WrongPassword)}</p>" : string.Empty;
		return $"<h1>{WebUtility.HtmlEncode(Texts.PasswordTitle)}</h1><p>{name}</p>{message}" +
			$"<form method=\"post\"><label>{WebUtility.HtmlEncode(Texts.PasswordLabel)} <input type=\"password\" name=\"password\" autofocus></label> " +
			$"<button type=\"submit\">{WebUtility.HtmlEncode(Texts.DownloadButton)}</button></form>";
	}

	private static string? FormValue(string body, string name)
	{
		foreach (var pair in body.Split('&'))
		{
			var parts = pair.Split('=', 2);
			if (parts.Length == 2 && parts[0] == name)
				return WebUtility.UrlDecode(parts[1]);
		}

		return null;
	}

	private static async Task<(string Method, string Path, string Body)?> ReadRequestAsync(NetworkStream stream, CancellationToken cancellationToken)
	{
		var buffer = new byte[MaxHeaderBytes + MaxBodyBytes];
		var length = 0;
		var headerEnd = -1;
		while (headerEnd < 0)
		{
			if (length >= MaxHeaderBytes)
				return null;

			var read = await stream.ReadAsync(buffer.AsMemory(length, MaxHeaderBytes - length), cancellationToken).ConfigureAwait(false);
			if (read == 0)
				return null;

			length += read;
			headerEnd = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8);
		}

		var header = Encoding.ASCII.GetString(buffer, 0, headerEnd);
		var lines = header.Split("\r\n");
		var first = lines[0].Split(' ');
		if (first.Length < 3)
			return null;

		var contentLength = 0;
		foreach (var line in lines.Skip(1))
		{
			var colon = line.IndexOf(':');
			if (colon > 0 && line[..colon].Trim().Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && !int.TryParse(line[(colon + 1)..].Trim(), out contentLength))
				return null;
		}

		if (contentLength < 0 || contentLength > MaxBodyBytes)
			return null;

		var bodyStart = headerEnd + 4;
		while (length - bodyStart < contentLength)
		{
			var read = await stream.ReadAsync(buffer.AsMemory(length, bodyStart + contentLength - length), cancellationToken).ConfigureAwait(false);
			if (read == 0)
				return null;

			length += read;
		}

		return (first[0].ToUpperInvariant(), first[1], Encoding.UTF8.GetString(buffer, bodyStart, contentLength));
	}

	private static async Task WriteHtmlAsync(NetworkStream stream, int status, string? message, string? body, CancellationToken cancellationToken)
	{
		var content = body ?? $"<h1>{WebUtility.HtmlEncode(message ?? string.Empty)}</h1>";
		var html = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\"><title>NEXUS</title>" +
			"<style>body{font-family:'Segoe UI',sans-serif;max-width:480px;margin:48px auto;padding:0 16px}input,button{font:inherit;padding:6px}</style></head>" +
			$"<body>{content}</body></html>";
		var bytes = Encoding.UTF8.GetBytes(html);
		var head = $"HTTP/1.1 {status} {ReasonOf(status)}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
		await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
		await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
	}

	private static async Task SendFileAsync(NetworkStream stream, string path, CancellationToken cancellationToken)
	{
		await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, NetworkDefaults.BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
		var name = Path.GetFileName(path);
		var ascii = string.Concat(name.Select(c => c is >= ' ' and < (char)127 and not '"' and not '\\' ? c : '_'));
		var head = "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\n" +
			$"Content-Length: {file.Length}\r\n" +
			$"Content-Disposition: attachment; filename=\"{ascii}\"; filename*=UTF-8''{Uri.EscapeDataString(name)}\r\n" +
			"Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nConnection: close\r\n\r\n";
		await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
		await file.CopyToAsync(stream, NetworkDefaults.BufferSize, cancellationToken).ConfigureAwait(false);
	}

	private static string ReasonOf(int status)
		=> status switch
		{
			200 => "OK",
			400 => "Bad Request",
			403 => "Forbidden",
			404 => "Not Found",
			405 => "Method Not Allowed",
			409 => "Conflict",
			410 => "Gone",
			429 => "Too Many Requests",
			_ => "Error",
		};
}
