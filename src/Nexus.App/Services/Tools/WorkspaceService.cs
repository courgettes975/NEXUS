// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Nexus.Automation.Workspaces;

namespace Files.App.Services.Tools
{
	/// <summary>
	/// Saves the open tabs as named workspaces and reopens them.
	/// </summary>
	internal static class WorkspaceService
	{
		public static WorkspaceStore Store { get; } = new(SystemIO.Path.Combine(AppStorage.LocalFolderPath, "Workspaces"));

		/// <summary>The open tabs, as they are saved for the next session (both panes included).</summary>
		public static List<string> CurrentTabs()
			=> MainPageViewModel.AppInstances
				.Select(tab => tab.NavigationParameter)
				.OfType<TabBarItemParameter>()
				.Select(parameter =>
				{
					try
					{
						return parameter.Serialize();
					}
					catch (JsonException)
					{
						return null;
					}
				})
				.OfType<string>()
				.ToList();

		/// <summary>Folder shown in the left pane of a saved tab, for display.</summary>
		public static string DescribeTab(string tab)
		{
			try
			{
				return TabBarItemParameter.Deserialize(tab).NavigationParameter switch
				{
					PaneNavigationArguments arguments => arguments.LeftPaneNavPathParam ?? string.Empty,
					string path => path,
					_ => string.Empty,
				};
			}
			catch (Exception ex) when (ex is JsonException or InvalidOperationException)
			{
				return string.Empty;
			}
		}

		/// <summary>Opens each tab of the workspace in a new tab, the first one selected.</summary>
		public static async Task RestoreAsync(string name)
		{
			var workspace = Store.Find(name);
			if (workspace is null)
				return;

			var first = true;
			foreach (var tab in workspace.Tabs)
			{
				try
				{
					var parameter = TabBarItemParameter.Deserialize(tab);
					await NavigationHelpers.AddNewTabByParamAsync(parameter.InitialPageType, parameter.NavigationParameter, switchToNewTab: first);
					first = false;
				}
				catch (Exception ex) when (ex is JsonException or InvalidOperationException)
				{
					App.Logger.LogWarning(ex, "Could not open a tab of the workspace");
				}
			}
		}
	}
}
