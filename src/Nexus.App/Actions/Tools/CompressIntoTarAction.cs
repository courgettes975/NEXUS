// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using System.Formats.Tar;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class CompressIntoTarAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.CompressIntoTar.GetLocalizedResource();

		public string Description
			=> Strings.CompressIntoTarDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Archive;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uF012");

		public bool IsExecutable
			=> ToolContext.Page.HasSelection && ToolContext.InRealFolder;

		public CompressIntoTarAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.HasSelection) or nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public async Task ExecuteAsync(object? parameter = null)
		{
			var paths = ToolContext.SelectedPaths();
			if (paths.Count == 0)
				return;

			var folder = SystemIO.Path.GetDirectoryName(paths[0])!;
			var name = paths.Count == 1 ? SystemIO.Path.GetFileNameWithoutExtension(paths[0]) : SystemIO.Path.GetFileName(folder);
			var target = SystemIO.Path.Combine(folder, $"{name}.tar");
			for (var i = 2; SystemIO.Path.Exists(target); i++)
				target = SystemIO.Path.Combine(folder, $"{name} ({i}).tar");

			try
			{
				await Task.Run(() =>
				{
					using var stream = SystemIO.File.Create(target);
					using var writer = new TarWriter(stream, TarEntryFormat.Pax);
					foreach (var path in paths)
						Add(writer, path, SystemIO.Path.GetFileName(path));
				});
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not create the tar archive");
				SafetyExtensions.IgnoreExceptions(() => SystemIO.File.Delete(target));
			}

			ToolContext.Refresh();
		}

		private static void Add(TarWriter writer, string path, string entryName)
		{
			if (SystemIO.Directory.Exists(path))
			{
				writer.WriteEntry(new PaxTarEntry(TarEntryType.Directory, entryName + "/"));
				foreach (var child in SystemIO.Directory.EnumerateFileSystemEntries(path))
				{
					if (new SystemIO.FileInfo(child).LinkTarget is null)
						Add(writer, child, $"{entryName}/{SystemIO.Path.GetFileName(child)}");
				}
			}
			else
			{
				writer.WriteEntry(path, entryName);
			}
		}
	}
}
