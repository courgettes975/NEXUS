// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexus.Security.Integrity;
using Nexus.Security.Metadata;

namespace Nexus.Security.Tests;

[TestClass]
public sealed class IntegrityMetadataTests
{
	private string _root = string.Empty;

	[TestInitialize]
	public void Setup()
	{
		_root = Path.Combine(Path.GetTempPath(), "nexus-integrity-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
	}

	[TestCleanup]
	public void Cleanup()
		=> Directory.Delete(_root, true);

	private string Write(string relative, string content)
	{
		var path = Path.Combine(_root, relative);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);
		return path;
	}

	[TestMethod]
	public async Task DetectsModifiedCorruptedMissingAndAddedFiles()
	{
		var edited = Write("a.txt", "hello");
		var damaged = Write("sub/b.txt", "world");
		var removed = Write("c.txt", "gone");
		Write("d.txt", "same");
		Assert.AreEqual(0, (await IntegrityChecker.CreateAsync(_root)).Count);
		Assert.IsTrue(File.Exists(Path.Combine(_root, IntegrityChecker.ChecksumName)));
		Assert.IsTrue((await IntegrityChecker.VerifyAsync(_root)).IsIntact);

		File.WriteAllText(edited, "hello!");
		File.SetLastWriteTimeUtc(edited, DateTime.UtcNow.AddHours(1));
		var stamp = File.GetLastWriteTimeUtc(damaged);
		File.WriteAllText(damaged, "wOrld");
		File.SetLastWriteTimeUtc(damaged, stamp);
		File.Delete(removed);
		Write("e.txt", "new");

		var report = await IntegrityChecker.VerifyAsync(_root);
		Assert.AreEqual(IntegrityStatus.Modified, report.Differences.Single(d => d.Path == "a.txt").Status);
		Assert.AreEqual(IntegrityStatus.Corrupted, report.Differences.Single(d => d.Path == "sub/b.txt").Status);
		Assert.AreEqual(IntegrityStatus.Missing, report.Differences.Single(d => d.Path == "c.txt").Status);
		Assert.AreEqual(IntegrityStatus.Added, report.Differences.Single(d => d.Path == "e.txt").Status);
		Assert.AreEqual(4, report.Differences.Count);
	}

	[TestMethod]
	public async Task VerifyWithoutManifestThrows()
		=> await Assert.ThrowsExactlyAsync<FileNotFoundException>(() => IntegrityChecker.VerifyAsync(_root));

	private static byte[] Segment(byte marker, byte[] data)
	{
		var segment = new byte[4 + data.Length];
		segment[0] = 0xFF;
		segment[1] = marker;
		BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(data.Length + 2));
		data.CopyTo(segment, 4);
		return segment;
	}

	private static byte[] Exif(params (ushort Tag, ushort Value)[] tags)
	{
		var tiff = new List<byte> { (byte)'I', (byte)'I', 0x2A, 0, 8, 0, 0, 0, (byte)tags.Length, 0 };
		foreach (var (tag, value) in tags)
			tiff.AddRange([(byte)tag, (byte)(tag >> 8), 3, 0, 1, 0, 0, 0, (byte)value, (byte)(value >> 8), 0, 0]);

		tiff.AddRange([0, 0, 0, 0]);
		return [.. "Exif\0\0"u8.ToArray(), .. tiff];
	}

	[TestMethod]
	public void JpegLosesExifGpsAndCommentsButKeepsOrientationAndImage()
	{
		byte[] jfif = [.. Segment(0xE0, [.. "JFIF\0"u8.ToArray(), 1, 1, 0, 0, 1, 0, 1, 0, 0])];
		byte[] exif = Segment(0xE1, Exif((0x0112, 6), (0x8825, 26), (0x010F, 1)));
		byte[] comment = Segment(0xFE, "secret"u8.ToArray());
		byte[] scan = [0xFF, 0xDA, 0x00, 0x04, 0x01, 0x02, 0x11, 0x22, 0x33, 0xFF, 0xD9];
		byte[] jpeg = [0xFF, 0xD8, .. jfif, .. exif, .. comment, .. scan];
		var path = Path.Combine(_root, "photo.jpg");
		File.WriteAllBytes(path, jpeg);

		var found = MetadataCleaner.Inspect(path);
		Assert.IsTrue(found.HasFlag(MetadataKind.Gps));
		Assert.IsTrue(found.HasFlag(MetadataKind.Camera));
		Assert.IsTrue(found.HasFlag(MetadataKind.Comment));

		var copy = MetadataCleaner.CleanCopyPath(path);
		MetadataCleaner.Clean(path, copy);
		var cleaned = File.ReadAllBytes(copy);
		Assert.IsFalse(cleaned.AsSpan().IndexOf("secret"u8) >= 0);
		Assert.IsTrue(cleaned.AsSpan().EndsWith(scan));
		Assert.IsTrue(cleaned.AsSpan().IndexOf(jfif) >= 0);
		Assert.AreEqual(MetadataKind.None, MetadataCleaner.Inspect(copy));
		Assert.IsTrue(cleaned.AsSpan().IndexOf("Exif\0\0"u8) >= 0, "Orientation must be kept.");
	}

	[TestMethod]
	public void PngTextChunksAreRemoved()
	{
		static byte[] Chunk(string type, byte[] data)
		{
			var chunk = new byte[12 + data.Length];
			BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
			System.Text.Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
			data.CopyTo(chunk, 8);
			return chunk;
		}

		byte[] header = Chunk("IHDR", new byte[13]);
		byte[] text = Chunk("tEXt", [.. "Author\0Richard"u8.ToArray()]);
		byte[] image = Chunk("IDAT", [1, 2, 3]);
		byte[] end = Chunk("IEND", []);
		byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. header, .. text, .. image, .. end];
		var path = Path.Combine(_root, "image.png");
		File.WriteAllBytes(path, png);
		Assert.AreEqual(MetadataKind.Author, MetadataCleaner.Inspect(path));
		MetadataCleaner.Clean(path, path);
		Assert.AreEqual(MetadataKind.None, MetadataCleaner.Inspect(path));
		Assert.AreEqual(png.Length - text.Length, new FileInfo(path).Length);
	}

	[TestMethod]
	public void OfficeAuthorsAreCleared()
	{
		var path = Path.Combine(_root, "rapport.docx");
		using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
		{
			using (var writer = new StreamWriter(archive.CreateEntry("docProps/core.xml").Open()))
				writer.Write("<?xml version=\"1.0\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title>Rapport</dc:title><dc:creator>Richard</dc:creator><cp:lastModifiedBy>Richard</cp:lastModifiedBy></cp:coreProperties>");
			using (var writer = new StreamWriter(archive.CreateEntry("docProps/app.xml").Open()))
				writer.Write("<?xml version=\"1.0\"?><Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><Company>RL</Company></Properties>");
			using (var writer = new StreamWriter(archive.CreateEntry("word/document.xml").Open()))
				writer.Write("<doc/>");
		}

		Assert.AreEqual(MetadataKind.Author, MetadataCleaner.Inspect(path));
		MetadataCleaner.Clean(path, path);
		Assert.AreEqual(MetadataKind.None, MetadataCleaner.Inspect(path));
		using var result = ZipFile.OpenRead(path);
		using var reader = new StreamReader(result.GetEntry("docProps/core.xml")!.Open());
		var core = reader.ReadToEnd();
		Assert.IsTrue(core.Contains("Rapport"));
		Assert.IsFalse(core.Contains("Richard"));
		Assert.IsNotNull(result.GetEntry("word/document.xml"));
	}
}
