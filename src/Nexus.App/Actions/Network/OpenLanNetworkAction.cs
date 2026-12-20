// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Views.Network;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class OpenLanNetworkAction : IAction
	{
		public string Label
			=> Strings.LanNetwork.GetLocalizedResource();

		public string Description
			=> Strings.OpenLanNetworkDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Open;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE968");

		public Task ExecuteAsync(object? parameter = null)
		{
			LanNetworkWindow.Show();
			return Task.CompletedTask;
		}
	}
}
