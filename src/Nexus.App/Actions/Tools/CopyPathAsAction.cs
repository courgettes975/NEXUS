// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;
using Nexus.Sync.Paths;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class CopyPathAsAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.CopyPathAs.GetLocalizedResource();

		public string Description
			=> Strings.CopyPathAsDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE8C8");

		public bool IsExecutable
			=> ToolContext.InRealFolder;

		public CopyPathAsAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		public Task ExecuteAsync(object? parameter = null)
		{
			var format = Enum.TryParse<PathFormat>(parameter as string, out var parsed) ? parsed : PathFormat.Windows;
			var paths = ToolContext.SelectedPaths();
			if (paths.Count == 0 && ToolContext.CurrentFolder() is { } folder)
				paths.Add(folder);

			if (paths.Count > 0)
				ToolUi.CopyText(string.Join(Environment.NewLine, paths.Select(path => PathNames.Format(path, format, Environment.MachineName))));

			return Task.CompletedTask;
		}
	}
}
