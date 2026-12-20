// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Nexus.Sync.Paths;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class DuplicateWithSuffixAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.DuplicateWithSuffix.GetLocalizedResource();

		public string Description
			=> Strings.DuplicateWithSuffixDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE8C8");

		public bool IsExecutable
			=> ToolContext.Page.HasSelection && ToolContext.InRealFolder;

		public DuplicateWithSuffixAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.HasSelection) or nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		/// <param name="parameter">"Copy", "Version" or "Date".</param>
		public async Task ExecuteAsync(object? parameter = null)
		{
			var suffix = Enum.TryParse<DuplicateSuffix>(parameter as string, out var parsed) ? parsed : DuplicateSuffix.Copy;
			var paths = ToolContext.SelectedPaths();
			var copyWord = Strings.DuplicateCopyWord.GetLocalizedResource();
			await Task.Run(() =>
			{
				foreach (var path in paths)
				{
					try
					{
						var isFolder = SystemIO.Directory.Exists(path);
						var target = PathNames.DuplicatePath(path, suffix, DateTime.Today, isFolder, copyWord);
						if (isFolder)
							CopyFolder(path, target);
						else
							SystemIO.File.Copy(path, target);
					}
					catch (Exception ex)
					{
						App.Logger.LogWarning(ex, "Could not duplicate '{Path}'", LogPathHelper.RedactPath(path));
					}
				}
			});

			ToolContext.Refresh();
		}

		private static void CopyFolder(string source, string target)
		{
			SystemIO.Directory.CreateDirectory(target);
			foreach (var file in SystemIO.Directory.EnumerateFiles(source))
				SystemIO.File.Copy(file, SystemIO.Path.Combine(target, SystemIO.Path.GetFileName(file)));

			foreach (var folder in SystemIO.Directory.EnumerateDirectories(source))
			{
				// Links would make the copy loop or leave the folder.
				if (new SystemIO.DirectoryInfo(folder).LinkTarget is null)
					CopyFolder(folder, SystemIO.Path.Combine(target, SystemIO.Path.GetFileName(folder)));
			}
		}
	}
}
