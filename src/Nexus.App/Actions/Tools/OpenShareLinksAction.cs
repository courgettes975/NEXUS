// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class OpenShareLinksAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.ShareLinks.GetLocalizedResource();

		public string Description
			=> Strings.ShareLinksDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Open;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE71B");

		public bool IsExecutable
			=> true;

		public Task ExecuteAsync(object? parameter = null)
		{
			ShareLinksWindow.Show();
			return Task.CompletedTask;
		}
	}
}
