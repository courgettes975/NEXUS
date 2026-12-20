// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Nexus.Search.Index;
using Nexus.Search.Ocr;
using System.Text;
using System.IO;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Files.App.Services.Tools
{
	/// <summary>
	/// Reads the text of images and scanned PDF files with the OCR of Windows, in the languages of the user profile.
	/// The text is kept so that the content search of NEXUS finds these files.
	/// </summary>
	internal static class OcrService
	{
		private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic"];

		public static OcrTextStore Store { get; } = new(SystemIO.Path.Combine(AppStorage.LocalFolderPath, "Ocr"));

		/// <summary>Lets the content search use the recognized text.</summary>
		public static void Register()
			=> ContentSearch.OcrStore = Store;

		public static bool CanRead(string path)
		{
			var extension = SystemIO.Path.GetExtension(path);
			return ImageExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) || string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase);
		}

		public static bool IsAvailable
			=> OcrEngine.TryCreateFromUserProfileLanguages() is not null;

		/// <summary>Recognizes the text of the file and keeps it for the search. Returns the text.</summary>
		public static async Task<string> ReadAsync(string path, CancellationToken cancellationToken = default)
		{
			var engine = OcrEngine.TryCreateFromUserProfileLanguages() ?? throw new InvalidOperationException("No OCR language is installed.");
			var text = string.Equals(SystemIO.Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase)
				? await ReadPdfAsync(engine, path, cancellationToken)
				: await ReadImageAsync(engine, path, cancellationToken);

			Store.Save(path, text);
			return text;
		}

		private static async Task<string> ReadImageAsync(OcrEngine engine, string path, CancellationToken cancellationToken)
		{
			await using var file = SystemIO.File.OpenRead(path);
			using var stream = file.AsRandomAccessStream();
			return await RecognizeAsync(engine, stream, cancellationToken);
		}

		private static async Task<string> ReadPdfAsync(OcrEngine engine, string path, CancellationToken cancellationToken)
		{
			await using var file = SystemIO.File.OpenRead(path);
			using var stream = file.AsRandomAccessStream();
			var pdf = await PdfDocument.LoadFromStreamAsync(stream).AsTask(cancellationToken);
			var builder = new StringBuilder();
			for (uint i = 0; i < pdf.PageCount; i++)
			{
				cancellationToken.ThrowIfCancellationRequested();
				using var page = pdf.GetPage(i);
				using var rendered = new InMemoryRandomAccessStream();

				// About 200 dpi for an A4 page: enough for OCR, under the size limit of the engine.
				var width = (uint)Math.Min(OcrEngine.MaxImageDimension, Math.Max(1, page.Size.Width * 200 / 72));
				await page.RenderToStreamAsync(rendered, new PdfPageRenderOptions { DestinationWidth = width }).AsTask(cancellationToken);
				if (builder.Length > 0)
					builder.AppendLine().AppendLine();

				builder.Append(await RecognizeAsync(engine, rendered, cancellationToken));
			}

			return builder.ToString();
		}

		private static async Task<string> RecognizeAsync(OcrEngine engine, IRandomAccessStream stream, CancellationToken cancellationToken)
		{
			var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(cancellationToken);
			var max = OcrEngine.MaxImageDimension;
			var scale = Math.Min(1.0, (double)max / Math.Max(decoder.OrientedPixelWidth, decoder.OrientedPixelHeight));
			var transform = new BitmapTransform
			{
				ScaledWidth = (uint)Math.Max(1, decoder.PixelWidth * scale),
				ScaledHeight = (uint)Math.Max(1, decoder.PixelHeight * scale),
				InterpolationMode = BitmapInterpolationMode.Fant,
			};

			using var bitmap = await decoder.GetSoftwareBitmapAsync(
				BitmapPixelFormat.Bgra8,
				BitmapAlphaMode.Premultiplied,
				transform,
				ExifOrientationMode.RespectExifOrientation,
				ColorManagementMode.DoNotColorManage).AsTask(cancellationToken);

			var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken);
			return string.Join(Environment.NewLine, result.Lines.Select(line => line.Text));
		}
	}
}
