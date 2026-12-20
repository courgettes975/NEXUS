// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Tools;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class OpenSmartTrashAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.SmartTrash.GetLocalizedResource();

		public string Description
			=> Strings.SmartTrashDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Open;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE74D");

		public bool IsExecutable
			=> true;

		public Task ExecuteAsync(object? parameter = null)
		{
			SmartTrashWindow.Show();
			return Task.CompletedTask;
		}
	}
}
