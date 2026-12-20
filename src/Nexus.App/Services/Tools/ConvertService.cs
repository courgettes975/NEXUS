// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Nexus.Automation.Convert;
using Nexus.Operations.Images;
using System.IO;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Files.App.Services.Tools
{
	/// <summary>
	/// Converts images (Windows imaging codecs), PDF pages to images (Windows PDF renderer)
	/// and audio or video files (Windows media transcoder). The originals are never changed.
	/// </summary>
	internal static class ConvertService
	{
		/// <summary>Converts one file. Returns the files written.</summary>
		public static async Task<IReadOnlyList<string>> ConvertAsync(string source, string target, IProgress<double>? progress, CancellationToken cancellationToken)
		{
			switch (ConvertCatalog.KindOf(SystemIO.Path.GetExtension(source)))
			{
				case ConvertKind.Image:
					return await ConvertImageAsync(source, target, cancellationToken);
				case ConvertKind.Pdf:
					return await ConvertPdfAsync(source, target, progress, cancellationToken);
				case ConvertKind.Audio:
				case ConvertKind.Video:
					return [await TranscodeAsync(source, target, progress, cancellationToken)];
				default:
					throw new NotSupportedException("This file cannot be converted.");
			}
		}

		/// <summary>Converts every selected file that supports the target, with a status card and a notification at the end.</summary>
		public static async Task ConvertSelectionAsync(IReadOnlyList<string> paths, string target)
		{
			var files = paths.Where(path => SystemIO.File.Exists(path) && ConvertCatalog.TargetsFor(SystemIO.Path.GetExtension(path)).Contains(target)).ToList();
			if (files.Count == 0)
				return;

			var written = 0;
			var failed = 0;
			foreach (var file in files)
			{
				try
				{
					written += (await Task.Run(() => ConvertAsync(file, target, null, CancellationToken.None))).Count;
				}
				catch (Exception ex)
				{
					failed++;
					App.Logger.LogWarning(ex, "Could not convert '{Path}'", LogPathHelper.RedactPath(file));
				}
			}

			ToolNotifications.Show(Strings.ConvertTo.GetLocalizedResource(), Strings.ConvertDone.GetLocalizedFormatResource(written, failed));
			_ = Ioc.Default.GetRequiredService<IContentPageContext>().ShellPage?.Refresh_Click();
		}

		private static async Task<IReadOnlyList<string>> ConvertImageAsync(string source, string target, CancellationToken cancellationToken)
		{
			var format = target switch
			{
				"png" => ImageFormat.Png,
				"bmp" => ImageFormat.Bmp,
				"gif" => ImageFormat.Gif,
				"tiff" => ImageFormat.Tiff,
				_ => ImageFormat.Jpeg,
			};

			var result = await ImageBatch.RunAsync([source], new ImageBatchOptions
			{
				Format = format,
				Quality = 92,
				OutputFolder = SystemIO.Path.GetDirectoryName(source)!,
			}, cancellationToken: cancellationToken);

			if (result.Failures.Count > 0)
				throw new SystemIO.IOException(result.Failures[0].Error);

			return result.Written;
		}

		private static async Task<IReadOnlyList<string>> ConvertPdfAsync(string source, string target, IProgress<double>? progress, CancellationToken cancellationToken)
		{
			await using var file = SystemIO.File.OpenRead(source);
			using var stream = file.AsRandomAccessStream();
			var pdf = await PdfDocument.LoadFromStreamAsync(stream).AsTask(cancellationToken);
			var folder = ConvertCatalog.PagesFolder(source);
			SystemIO.Directory.CreateDirectory(folder);
			var written = new List<string>();
			var encoderId = target == "jpg" ? BitmapEncoder.JpegEncoderId : BitmapEncoder.PngEncoderId;
			for (uint i = 0; i < pdf.PageCount; i++)
			{
				cancellationToken.ThrowIfCancellationRequested();
				using var page = pdf.GetPage(i);
				using var rendered = new InMemoryRandomAccessStream();

				// 150 dpi.
				await page.RenderToStreamAsync(rendered, new PdfPageRenderOptions { DestinationWidth = (uint)Math.Max(1, page.Size.Width * 150 / 72) }).AsTask(cancellationToken);
				var output = SystemIO.Path.Combine(folder, ConvertCatalog.PageFileName((int)i + 1, (int)pdf.PageCount, target));
				await using (var outputFile = new SystemIO.FileStream(output, SystemIO.FileMode.CreateNew, SystemIO.FileAccess.ReadWrite))
				{
					using var outputStream = outputFile.AsRandomAccessStream();
					var decoder = await BitmapDecoder.CreateAsync(rendered).AsTask(cancellationToken);
					var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(cancellationToken);
					var encoder = await BitmapEncoder.CreateAsync(encoderId, outputStream).AsTask(cancellationToken);
					encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, decoder.PixelWidth, decoder.PixelHeight, decoder.DpiX, decoder.DpiY, pixels.DetachPixelData());
					await encoder.FlushAsync().AsTask(cancellationToken);
				}

				written.Add(output);
				progress?.Report((i + 1) * 100.0 / pdf.PageCount);
			}

			return written;
		}

		private static async Task<string> TranscodeAsync(string source, string target, IProgress<double>? progress, CancellationToken cancellationToken)
		{
			var profile = target switch
			{
				"mp3" => MediaEncodingProfile.CreateMp3(AudioEncodingQuality.High),
				"m4a" => MediaEncodingProfile.CreateM4a(AudioEncodingQuality.High),
				"wav" => MediaEncodingProfile.CreateWav(AudioEncodingQuality.High),
				"wma" => MediaEncodingProfile.CreateWma(AudioEncodingQuality.High),
				"flac" => MediaEncodingProfile.CreateFlac(AudioEncodingQuality.High),
				"wmv" => MediaEncodingProfile.CreateWmv(VideoEncodingQuality.Auto),
				_ => MediaEncodingProfile.CreateMp4(VideoEncodingQuality.Auto),
			};

			var output = ConvertCatalog.OutputPath(source, target);
			var sourceFile = await StorageFile.GetFileFromPathAsync(source).AsTask(cancellationToken);
			var folder = await StorageFolder.GetFolderFromPathAsync(SystemIO.Path.GetDirectoryName(output)!).AsTask(cancellationToken);
			var outputFile = await folder.CreateFileAsync(SystemIO.Path.GetFileName(output), CreationCollisionOption.FailIfExists).AsTask(cancellationToken);
			try
			{
				var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = true };
				var prepared = await transcoder.PrepareFileTranscodeAsync(sourceFile, outputFile, profile).AsTask(cancellationToken);
				if (!prepared.CanTranscode)
					throw new NotSupportedException(prepared.FailureReason.ToString());

				var operation = prepared.TranscodeAsync();
				operation.Progress = (_, percent) => progress?.Report(percent);
				await operation.AsTask(cancellationToken);
				return output;
			}
			catch
			{
				await outputFile.DeleteAsync().AsTask(CancellationToken.None);
				throw;
			}
		}
	}
}
