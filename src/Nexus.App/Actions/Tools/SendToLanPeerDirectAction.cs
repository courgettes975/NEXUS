// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Network;
using Files.App.Services.Tools;
using Files.App.Views.Network;
using Microsoft.Extensions.Logging;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class SendToLanPeerDirectAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.SendToLanPeer.GetLocalizedResource();

		public string Description
			=> Strings.SendToLanPeerDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.FileSystem;

		// Needs a parameter given by the context menu.
		public bool IsAccessibleGlobally
			=> false;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE7F4");

		public bool IsExecutable
			=> ToolContext.Page.HasSelection;

		public SendToLanPeerDirectAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.HasSelection))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		/// <param name="parameter">The id of a paired computer.</param>
		public async Task ExecuteAsync(object? parameter = null)
		{
			var paths = ToolContext.SelectedPaths();
			var lan = Ioc.Default.GetRequiredService<LanNetworkService>();
			var peer = Guid.TryParse(parameter as string, out var id) ? lan.Peers.FirstOrDefault(p => p.Id == id) : null;
			if (paths.Count == 0)
				return;

			if (peer is null || !peer.IsOnline || !peer.IsPaired)
			{
				LanNetworkWindow.Show(paths);
				return;
			}

			try
			{
				var result = await lan.SendFilesAsync(peer, paths, null, CancellationToken.None);
				ToolNotifications.Show(peer.Title, string.Format(Strings.LanFilesSent.GetLocalizedResource(), result.Files.Count));
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not send files to a computer of the network");
				ToolNotifications.Show(peer.Title, ex.Message);
			}
		}
	}
}
