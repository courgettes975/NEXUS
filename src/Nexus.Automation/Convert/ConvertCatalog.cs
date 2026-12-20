// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nexus.Automation.Convert
{
	public enum ConvertKind
	{
		Image,
		Pdf,
		Audio,
		Video,
	}

	/// <summary>
	/// Formats NEXUS can convert with the codecs of Windows, and the names of the converted files.
	/// </summary>
	public static class ConvertCatalog
	{
		private static readonly string[] ImageInputs = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif", ".ico", ".jxr"];
		private static readonly string[] AudioInputs = [".mp3", ".wav", ".wma", ".m4a", ".aac", ".flac", ".ogg"];
		private static readonly string[] VideoInputs = [".mp4", ".mov", ".wmv", ".avi", ".mkv", ".m4v", ".webm", ".3gp"];

		private static readonly string[] ImageTargets = ["jpg", "png", "bmp", "gif", "tiff"];
		private static readonly string[] PdfTargets = ["png", "jpg"];
		private static readonly string[] AudioTargets = ["mp3", "m4a", "wav", "wma", "flac"];
		private static readonly string[] VideoTargets = ["mp4", "wmv", "mp3", "m4a"];

		public static ConvertKind? KindOf(string extension)
		{
			if (ImageInputs.Contains(extension, StringComparer.OrdinalIgnoreCase))
				return ConvertKind.Image;
			if (string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase))
				return ConvertKind.Pdf;
			if (AudioInputs.Contains(extension, StringComparer.OrdinalIgnoreCase))
				return ConvertKind.Audio;
			if (VideoInputs.Contains(extension, StringComparer.OrdinalIgnoreCase))
				return ConvertKind.Video;

			return null;
		}

		/// <summary>Target formats (without dot) offered for a file, its own format left out.</summary>
		public static IReadOnlyList<string> TargetsFor(string extension)
		{
			var own = extension.TrimStart('.').ToLowerInvariant() switch
			{
				"jpeg" => "jpg",
				"tif" => "tiff",
				var other => other,
			};

			var targets = KindOf(extension) switch
			{
				ConvertKind.Image => ImageTargets,
				ConvertKind.Pdf => PdfTargets,
				ConvertKind.Audio => AudioTargets,
				ConvertKind.Video => VideoTargets,
				_ => [],
			};

			return targets.Where(target => target != own).ToList();
		}

		/// <summary>Targets offered for every file of the selection.</summary>
		public static IReadOnlyList<string> CommonTargets(IEnumerable<string> paths)
		{
			IEnumerable<string>? common = null;
			foreach (var path in paths)
			{
				var targets = TargetsFor(Path.GetExtension(path));
				common = common is null ? targets : common.Intersect(targets);
			}

			return common?.ToList() ?? [];
		}

		/// <summary>"photo.png" for "photo.jpg" to png, or "photo (2).png" if taken.</summary>
		public static string OutputPath(string source, string target)
		{
			var folder = Path.GetDirectoryName(source)!;
			var name = Path.GetFileNameWithoutExtension(source);
			var path = Path.Combine(folder, $"{name}.{target}");
			for (var i = 2; File.Exists(path) || Directory.Exists(path); i++)
				path = Path.Combine(folder, $"{name} ({i}).{target}");

			return path;
		}

		/// <summary>Folder that receives the pages of a PDF: "document (pages)".</summary>
		public static string PagesFolder(string pdf)
		{
			var folder = Path.GetDirectoryName(pdf)!;
			var name = Path.GetFileNameWithoutExtension(pdf);
			var path = Path.Combine(folder, $"{name} (pages)");
			for (var i = 2; File.Exists(path) || Directory.Exists(path); i++)
				path = Path.Combine(folder, $"{name} (pages {i})");

			return path;
		}

		public static string PageFileName(int pageNumber, int pageCount, string target)
			=> $"page-{pageNumber.ToString().PadLeft(Math.Max(3, pageCount.ToString().Length), '0')}.{target}";
	}
}
