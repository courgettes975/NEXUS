// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Net.Http;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexus.Network.Links;

namespace Nexus.Network.Tests;

[TestClass]
public sealed class ShareLinkTests
{
	private string _root = string.Empty;
	private DateTime _now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

	[TestInitialize]
	public void Setup()
	{
		_root = Path.Combine(Path.GetTempPath(), "nexus-links-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
	}

	[TestCleanup]
	public void Cleanup()
		=> Directory.Delete(_root, true);

	private ShareLinkServer StartServer(ShareLinkStore? store = null)
	{
		var server = new ShareLinkServer(store, () => _now);
		server.Start(0);
		return server;
	}

	[TestMethod]
	public void PasswordIsHashedAndChecked()
	{
		var link = ShareLink.Create("x", TimeSpan.FromHours(1), "secret", 0, _now);
		Assert.IsTrue(link.HasPassword);
		Assert.IsFalse(link.PasswordHash!.Contains("secret"));
		Assert.IsTrue(link.CheckPassword("secret"));
		Assert.IsFalse(link.CheckPassword("Secret"));
		Assert.IsFalse(link.CheckPassword(null));
		Assert.IsTrue(ShareLink.Create("x", TimeSpan.FromHours(1), null, 0, _now).CheckPassword(null));
		Assert.AreNotEqual(link.Token, ShareLink.Create("x", TimeSpan.FromHours(1), null, 0, _now).Token);
	}

	[TestMethod]
	public void LocalNetworkAddresses()
	{
		Assert.IsTrue(ShareLinkServer.IsLocalNetwork(IPAddress.Parse("192.168.1.20")));
		Assert.IsTrue(ShareLinkServer.IsLocalNetwork(IPAddress.Parse("10.0.0.1")));
		Assert.IsTrue(ShareLinkServer.IsLocalNetwork(IPAddress.Parse("172.20.1.1")));
		Assert.IsTrue(ShareLinkServer.IsLocalNetwork(IPAddress.Parse("::ffff:192.168.0.2")));
		Assert.IsFalse(ShareLinkServer.IsLocalNetwork(IPAddress.Parse("8.8.8.8")));
		Assert.IsFalse(ShareLinkServer.IsLocalNetwork(IPAddress.Parse("172.32.0.1")));
	}

	[TestMethod]
	public async Task DownloadsWithLimitAndExpiry()
	{
		var file = Path.Combine(_root, "plan é.txt");
		await File.WriteAllTextAsync(file, "contenu");
		using var server = StartServer();
		var link = server.Add(file, TimeSpan.FromHours(1), null, 1);
		using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
		var url = server.UrlOf(link, "127.0.0.1");

		using (var response = await http.GetAsync(url))
		{
			Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
			Assert.AreEqual("contenu", await response.Content.ReadAsStringAsync());
			Assert.AreEqual("plan é.txt", response.Content.Headers.ContentDisposition!.FileNameStar);
		}

		using (var response = await http.GetAsync(url))
			Assert.AreEqual(HttpStatusCode.Gone, response.StatusCode);

		var timed = server.Add(file, TimeSpan.FromMinutes(5), null, 0);
		_now = _now.AddMinutes(6);
		using (var response = await http.GetAsync(server.UrlOf(timed, "127.0.0.1")))
			Assert.AreEqual(HttpStatusCode.Gone, response.StatusCode);

		using (var response = await http.GetAsync($"http://127.0.0.1:{server.Port}/s/unknown"))
			Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);

		Assert.AreEqual(2, server.RemoveExpired());
	}

	[TestMethod]
	public async Task PasswordFormThenBlockAfterFailures()
	{
		var file = Path.Combine(_root, "a.bin");
		await File.WriteAllBytesAsync(file, [1, 2, 3]);
		using var server = StartServer();
		var link = server.Add(file, TimeSpan.FromHours(1), "pa ss&", 0);
		using var http = new HttpClient(new HttpClientHandler { UseProxy = false });
		var url = server.UrlOf(link, "127.0.0.1");

		using (var response = await http.GetAsync(url))
		{
			Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
			Assert.AreEqual("text/html", response.Content.Headers.ContentType!.MediaType);
		}

		using (var response = await http.PostAsync(url, new FormUrlEncodedContent([new("password", "pa ss&")])))
			CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, await response.Content.ReadAsByteArrayAsync());

		for (var i = 0; i < 5; i++)
		{
			using var response = await http.PostAsync(url, new FormUrlEncodedContent([new("password", "bad")]));
			Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
		}

		using (var response = await http.PostAsync(url, new FormUrlEncodedContent([new("password", "pa ss&")])))
			Assert.AreEqual((HttpStatusCode)429, response.StatusCode);
	}

	[TestMethod]
	public void LinksSurviveRestart()
	{
		var store = new ShareLinkStore(_root);
		string token;
		using (var server = new ShareLinkServer(store, () => _now))
			token = server.Add(Path.Combine(_root, "x"), TimeSpan.FromDays(1), "p", 3).Token;

		using var again = new ShareLinkServer(store, () => _now);
		var link = again.Links.Single();
		Assert.AreEqual(token, link.Token);
		Assert.IsTrue(link.CheckPassword("p"));
		Assert.IsTrue(again.Remove(token));
		Assert.AreEqual(0, new ShareLinkStore(_root).Load().Count);
	}
}
