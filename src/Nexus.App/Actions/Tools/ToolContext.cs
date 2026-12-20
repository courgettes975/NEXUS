// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Files.App.Actions
{
	/// <summary>
	/// What the NEXUS tools act on: the selection or the folder shown.
	/// </summary>
	internal static class ToolContext
	{
		public static IContentPageContext Page { get; } = Ioc.Default.GetRequiredService<IContentPageContext>();

		/// <summary>Real files and folders of the selection.</summary>
		public static List<string> SelectedPaths()
			=> Page.SelectedItems.Select(item => item.ItemPath).OfType<string>().Where(path => path.Length > 0 && SystemIO.Path.Exists(path)).ToList();

		/// <summary>The folder shown, if it is a real folder.</summary>
		public static string? CurrentFolder()
			=> Page.ShellPage?.ShellViewModel?.WorkingDirectory is { Length: > 0 } folder && SystemIO.Directory.Exists(folder) ? folder : null;

		/// <summary>The one selected folder, or else the folder shown.</summary>
		public static string? TargetFolder()
			=> SelectedPaths() is [var single] && SystemIO.Directory.Exists(single) ? single : CurrentFolder();

		public static bool InRealFolder
			=> Page.PageType is ContentPageTypes.Folder or ContentPageTypes.Library or ContentPageTypes.SearchResults or ContentPageTypes.CloudDrive;

		public static void Refresh()
			=> _ = Page.ShellPage?.Refresh_Click();
	}
}
