// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class OpenFavoriteAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.Favorites.GetLocalizedResource();

		public string Description
			=> Strings.FavoritesDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Navigation;

		// Needs a parameter given by the context menu.
		public bool IsAccessibleGlobally
			=> false;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE734");

		/// <param name="parameter">The path of a pinned folder.</param>
		public Task ExecuteAsync(object? parameter = null)
		{
			if (parameter is string { Length: > 0 } path && ToolContext.Page.ShellPage is { } shell)
				shell.NavigateToPath(path);

			return Task.CompletedTask;
		}
	}
}
