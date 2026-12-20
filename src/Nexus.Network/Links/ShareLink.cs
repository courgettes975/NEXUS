// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Network.Links;

/// <summary>A temporary link to download one file from another computer of the local network.</summary>
public sealed record ShareLink
{
	/// <summary>Random part of the address, 128 bits in base64url.</summary>
	public string Token { get; init; } = string.Empty;

	public string FilePath { get; init; } = string.Empty;

	public DateTime CreatedUtc { get; init; }

	public DateTime ExpiresUtc { get; init; }

	/// <summary>PBKDF2 hash and salt of the password, or null without password.</summary>
	public string? PasswordHash { get; init; }

	public string? PasswordSalt { get; init; }

	/// <summary>Downloads allowed, or 0 for no limit.</summary>
	public int MaxDownloads { get; init; }

	public int Downloads { get; init; }

	[JsonIgnore]
	public bool HasPassword
		=> PasswordHash is not null;

	public bool IsExpired(DateTime nowUtc)
		=> nowUtc >= ExpiresUtc || (MaxDownloads > 0 && Downloads >= MaxDownloads);

	public static ShareLink Create(string filePath, TimeSpan lifetime, string? password, int maxDownloads, DateTime nowUtc)
	{
		var link = new ShareLink
		{
			Token = Base64Url(RandomNumberGenerator.GetBytes(16)),
			FilePath = filePath,
			CreatedUtc = nowUtc,
			ExpiresUtc = nowUtc + lifetime,
			MaxDownloads = Math.Max(0, maxDownloads),
		};

		if (string.IsNullOrEmpty(password))
			return link;

		var salt = RandomNumberGenerator.GetBytes(16);
		return link with { PasswordSalt = Convert.ToBase64String(salt), PasswordHash = Convert.ToBase64String(Hash(password, salt)) };
	}

	public bool CheckPassword(string? password)
	{
		if (PasswordHash is null || PasswordSalt is null)
			return true;

		if (string.IsNullOrEmpty(password))
			return false;

		try
		{
			var expected = Convert.FromBase64String(PasswordHash);
			return CryptographicOperations.FixedTimeEquals(expected, Hash(password, Convert.FromBase64String(PasswordSalt)));
		}
		catch (FormatException)
		{
			return false;
		}
	}

	private static byte[] Hash(string password, byte[] salt)
		=> Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, 100_000, HashAlgorithmName.SHA256, 32);

	private static string Base64Url(byte[] bytes)
		=> Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Saves the links in links.json so that they survive a restart.</summary>
public sealed class ShareLinkStore(string folder)
{
	private readonly string _path = Path.Combine(folder, "links.json");
	private readonly Lock _lock = new();

	public List<ShareLink> Load()
	{
		lock (_lock)
		{
			try
			{
				if (!File.Exists(_path))
					return [];

				using var stream = File.OpenRead(_path);
				return JsonSerializer.Deserialize(stream, ShareLinkJsonContext.Default.ListShareLink) ?? [];
			}
			catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
			{
				return [];
			}
		}
	}

	public void Save(IEnumerable<ShareLink> links)
	{
		lock (_lock)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
			var temp = _path + ".tmp";
			using (var stream = File.Create(temp))
				JsonSerializer.Serialize(stream, links.ToList(), ShareLinkJsonContext.Default.ListShareLink);

			File.Move(temp, _path, true);
		}
	}
}

[JsonSerializable(typeof(List<ShareLink>))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal sealed partial class ShareLinkJsonContext : JsonSerializerContext
{
}
