// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace Nexus.Security.Metadata;

/// <summary>Kinds of personal information found in a file.</summary>
[Flags]
public enum MetadataKind
{
	None = 0,
	Gps = 1,
	Camera = 2,
	Date = 4,
	Author = 8,
	Comment = 16,
	Software = 32,
	Other = 64,
}

/// <summary>
/// Finds and removes metadata before a file is shared: EXIF, GPS, XMP and IPTC of JPEG photos,
/// text and EXIF chunks of PNG images, and author fields of Office documents (docx, xlsx, pptx).
/// The orientation of photos is kept so that they still display upright, and so are color profiles.
/// </summary>
public static class MetadataCleaner
{
	private static readonly string[] JpegExtensions = [".jpg", ".jpeg", ".jfif"];
	private static readonly string[] OfficeExtensions = [".docx", ".xlsx", ".pptx", ".docm", ".xlsm", ".pptm"];
	private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
	private static readonly string[] PngMetadataChunks = ["tEXt", "zTXt", "iTXt", "eXIf", "tIME"];

	private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
	private static readonly XNamespace Cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
	private static readonly XNamespace AppProperties = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";

	public static bool CanClean(string path)
	{
		var extension = Path.GetExtension(path);
		return JpegExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
			|| string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
			|| OfficeExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase);
	}

	/// <summary>What the file contains, without changing it.</summary>
	public static MetadataKind Inspect(string path)
	{
		var extension = Path.GetExtension(path);
		if (OfficeExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
			return InspectOffice(path);

		var bytes = File.ReadAllBytes(path);
		if (IsPng(bytes))
			return InspectPng(bytes);

		return IsJpeg(bytes) ? InspectJpeg(bytes) : MetadataKind.None;
	}

	/// <summary>
	/// Writes a copy without metadata to <paramref name="destination"/>, which may be the source itself.
	/// Returns what was removed.
	/// </summary>
	public static MetadataKind Clean(string source, string destination)
	{
		var extension = Path.GetExtension(source);
		var found = Inspect(source);
		var temp = destination + ".nexus-clean.tmp";
		try
		{
			if (OfficeExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
			{
				File.Copy(source, temp, true);
				CleanOffice(temp);
			}
			else
			{
				var bytes = File.ReadAllBytes(source);
				var cleaned = IsPng(bytes) ? CleanPng(bytes) : IsJpeg(bytes) ? CleanJpeg(bytes) : throw new InvalidDataException("Unsupported file type.");
				File.WriteAllBytes(temp, cleaned);
			}

			File.Move(temp, destination, true);
			return found;
		}
		finally
		{
			if (File.Exists(temp))
				File.Delete(temp);
		}
	}

	/// <summary>"photo (sans metadonnees).jpg", or with a number if taken.</summary>
	public static string CleanCopyPath(string source)
	{
		var folder = Path.GetDirectoryName(source)!;
		var name = Path.GetFileNameWithoutExtension(source);
		var extension = Path.GetExtension(source);
		var path = Path.Combine(folder, $"{name} (sans metadonnees){extension}");
		for (var i = 2; File.Exists(path); i++)
			path = Path.Combine(folder, $"{name} (sans metadonnees {i}){extension}");

		return path;
	}

	// JPEG

	private static bool IsJpeg(byte[] bytes)
		=> bytes.Length > 4 && bytes[0] == 0xFF && bytes[1] == 0xD8;

	private static IEnumerable<(byte Marker, int Start, int Length)> JpegSegments(byte[] bytes)
	{
		var position = 2;
		while (position + 4 <= bytes.Length)
		{
			if (bytes[position] != 0xFF)
				throw new InvalidDataException("Invalid JPEG segment.");

			var marker = bytes[position + 1];
			if (marker == 0xFF)
			{
				position++;
				continue;
			}

			if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
			{
				yield return (marker, position, 2);
				position += 2;
				continue;
			}

			var length = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(position + 2));
			if (length < 2 || position + 2 + length > bytes.Length)
				throw new InvalidDataException("Truncated JPEG segment.");

			// The compressed image follows the start of scan: it is returned as one block.
			if (marker == 0xDA)
			{
				yield return (marker, position, bytes.Length - position);
				yield break;
			}

			yield return (marker, position, 2 + length);
			position += 2 + length;
		}
	}

	private static MetadataKind InspectJpeg(byte[] bytes)
	{
		var found = MetadataKind.None;
		foreach (var (marker, start, length) in JpegSegments(bytes))
		{
			var data = bytes.AsSpan(start + 4, Math.Max(0, length - 4));
			switch (marker)
			{
				case 0xE1 when data.StartsWith("Exif\0\0"u8):
					found |= InspectExif(data[6..]);
					break;
				case 0xE1:
				case 0xED:
					found |= MetadataKind.Other;
					break;
				case 0xFE:
					found |= MetadataKind.Comment;
					break;
			}
		}

		return found;
	}

	private static byte[] CleanJpeg(byte[] bytes)
	{
		using var output = new MemoryStream(bytes.Length);
		output.Write(bytes, 0, 2);
		var orientationWritten = false;
		foreach (var (marker, start, length) in JpegSegments(bytes))
		{
			// APP1 (EXIF, XMP), APP12, APP13 (IPTC) and comments are dropped; JFIF, ICC profiles and Adobe markers stay.
			if (marker is 0xE1 or 0xEC or 0xED or 0xFE)
			{
				if (marker == 0xE1 && !orientationWritten)
				{
					var data = bytes.AsSpan(start + 4, Math.Max(0, length - 4));
					if (data.StartsWith("Exif\0\0"u8) && ReadOrientation(data[6..]) is { } orientation and not 1)
					{
						output.Write(OrientationOnlyExif(orientation));
						orientationWritten = true;
					}
				}

				continue;
			}

			output.Write(bytes, start, length);
		}

		return output.ToArray();
	}

	private static byte[] OrientationOnlyExif(ushort orientation)
	{
		byte[] tiff =
		[
			(byte)'I', (byte)'I', 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00,
			0x01, 0x00,
			0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, (byte)orientation, (byte)(orientation >> 8), 0x00, 0x00,
			0x00, 0x00, 0x00, 0x00,
		];
		var length = 2 + 6 + tiff.Length;
		var segment = new byte[2 + length];
		segment[0] = 0xFF;
		segment[1] = 0xE1;
		BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)length);
		"Exif\0\0"u8.CopyTo(segment.AsSpan(4));
		tiff.CopyTo(segment.AsSpan(10));
		return segment;
	}

	// EXIF (TIFF structure)

	private static MetadataKind InspectExif(ReadOnlySpan<byte> tiff)
	{
		var found = MetadataKind.None;
		foreach (var (tag, _) in Ifd0(tiff))
		{
			found |= tag switch
			{
				0x8825 => MetadataKind.Gps,
				0x010F or 0x0110 or 0xA430 or 0xA431 or 0xA433 or 0xA434 => MetadataKind.Camera,
				0x0132 or 0x8769 => MetadataKind.Date,
				0x013B or 0x8298 or 0x9C9D => MetadataKind.Author,
				0x9286 or 0x9C9C or 0x010E => MetadataKind.Comment,
				0x0131 => MetadataKind.Software,
				0x0112 or 0x011A or 0x011B or 0x0128 or 0x0213 => MetadataKind.None,
				_ => MetadataKind.Other,
			};
		}

		return found;
	}

	private static ushort? ReadOrientation(ReadOnlySpan<byte> tiff)
	{
		foreach (var (tag, value) in Ifd0(tiff))
		{
			if (tag == 0x0112)
				return value;
		}

		return null;
	}

	/// <summary>Tags of the first IFD, with the first 16-bit value of each.</summary>
	private static List<(ushort Tag, ushort Value)> Ifd0(ReadOnlySpan<byte> tiff)
	{
		var tags = new List<(ushort, ushort)>();
		if (tiff.Length < 8)
			return tags;

		var little = tiff[0] == (byte)'I';
		ushort U16(ReadOnlySpan<byte> span) => little ? BinaryPrimitives.ReadUInt16LittleEndian(span) : BinaryPrimitives.ReadUInt16BigEndian(span);
		uint U32(ReadOnlySpan<byte> span) => little ? BinaryPrimitives.ReadUInt32LittleEndian(span) : BinaryPrimitives.ReadUInt32BigEndian(span);

		var offset = U32(tiff[4..]);
		if (offset + 2 > tiff.Length)
			return tags;

		var count = U16(tiff[(int)offset..]);
		for (var i = 0; i < count; i++)
		{
			var entry = (int)offset + 2 + (i * 12);
			if (entry + 12 > tiff.Length)
				break;

			tags.Add((U16(tiff[entry..]), U16(tiff[(entry + 8)..])));
		}

		return tags;
	}

	// PNG

	private static bool IsPng(byte[] bytes)
		=> bytes.AsSpan().StartsWith(PngSignature);

	private static IEnumerable<(string Type, int Start, int Length)> PngChunks(byte[] bytes)
	{
		var position = PngSignature.Length;
		while (position + 12 <= bytes.Length)
		{
			var length = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(position));
			if (length > int.MaxValue || position + 12 + (long)length > bytes.Length)
				throw new InvalidDataException("Truncated PNG chunk.");

			var type = System.Text.Encoding.ASCII.GetString(bytes, position + 4, 4);
			yield return (type, position, 12 + (int)length);
			position += 12 + (int)length;
			if (type == "IEND")
				yield break;
		}
	}

	private static MetadataKind InspectPng(byte[] bytes)
	{
		var found = MetadataKind.None;
		foreach (var (type, start, length) in PngChunks(bytes))
		{
			if (type == "eXIf")
				found |= InspectExif(bytes.AsSpan(start + 8, length - 12));
			else if (type == "tIME")
				found |= MetadataKind.Date;
			else if (type is "tEXt" or "zTXt" or "iTXt")
				found |= PngTextKind(bytes.AsSpan(start + 8, length - 12));
		}

		return found;
	}

	private static MetadataKind PngTextKind(ReadOnlySpan<byte> data)
	{
		var end = data.IndexOf((byte)0);
		var keyword = System.Text.Encoding.Latin1.GetString(end < 0 ? data : data[..end]);
		return keyword switch
		{
			"Author" or "Copyright" => MetadataKind.Author,
			"Comment" or "Description" or "Title" => MetadataKind.Comment,
			"Software" => MetadataKind.Software,
			"Creation Time" => MetadataKind.Date,
			_ => MetadataKind.Other,
		};
	}

	private static byte[] CleanPng(byte[] bytes)
	{
		using var output = new MemoryStream(bytes.Length);
		output.Write(PngSignature);
		foreach (var (type, start, length) in PngChunks(bytes))
		{
			if (!PngMetadataChunks.Contains(type, StringComparer.Ordinal))
				output.Write(bytes, start, length);
		}

		return output.ToArray();
	}

	// Office Open XML

	private static MetadataKind InspectOffice(string path)
	{
		var found = MetadataKind.None;
		using var archive = ZipFile.OpenRead(path);
		var core = ReadXml(archive.GetEntry("docProps/core.xml"));
		if (core is not null)
		{
			if (HasText(core, Dc + "creator") || HasText(core, Cp + "lastModifiedBy"))
				found |= MetadataKind.Author;
			if (HasText(core, Dc + "description") || HasText(core, Cp + "keywords") || HasText(core, Dc + "subject"))
				found |= MetadataKind.Comment;
			if (HasText(core, Cp + "lastPrinted"))
				found |= MetadataKind.Date;
		}

		var app = ReadXml(archive.GetEntry("docProps/app.xml"));
		if (app is not null && (HasText(app, AppProperties + "Company") || HasText(app, AppProperties + "Manager")))
			found |= MetadataKind.Author;

		var custom = ReadXml(archive.GetEntry("docProps/custom.xml"));
		if (custom?.Root?.HasElements == true)
			found |= MetadataKind.Other;

		return found;
	}

	private static void CleanOffice(string path)
	{
		using var archive = ZipFile.Open(path, ZipArchiveMode.Update);
		Rewrite(archive, "docProps/core.xml", document =>
		{
			foreach (var name in new[] { Dc + "creator", Cp + "lastModifiedBy", Dc + "description", Cp + "keywords", Dc + "subject", Cp + "category", Cp + "contentStatus" })
			{
				foreach (var element in document.Descendants(name))
					element.Value = string.Empty;
			}

			document.Descendants(Cp + "lastPrinted").Remove();
		});
		Rewrite(archive, "docProps/app.xml", document =>
		{
			foreach (var name in new[] { AppProperties + "Company", AppProperties + "Manager", AppProperties + "HyperlinkBase" })
			{
				foreach (var element in document.Descendants(name))
					element.Value = string.Empty;
			}
		});
		Rewrite(archive, "docProps/custom.xml", document => document.Root?.RemoveNodes());
	}

	private static void Rewrite(ZipArchive archive, string entryName, Action<XDocument> change)
	{
		var entry = archive.GetEntry(entryName);
		var document = ReadXml(entry);
		if (entry is null || document is null)
			return;

		change(document);
		entry.Delete();
		using var stream = archive.CreateEntry(entryName, CompressionLevel.Optimal).Open();
		document.Save(stream, SaveOptions.DisableFormatting);
	}

	private static XDocument? ReadXml(ZipArchiveEntry? entry)
	{
		if (entry is null)
			return null;

		using var stream = entry.Open();
		return XDocument.Load(stream);
	}

	private static bool HasText(XDocument document, XName name)
		=> document.Descendants(name).Any(element => !string.IsNullOrWhiteSpace(element.Value));
}
