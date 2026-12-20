// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Saved sets of tabs: save the open tabs, open or delete a workspace.
	/// </summary>
	internal static class WorkspacesWindow
	{
		public static void Show()
			=> ToolWindow.Show("Workspaces", Strings.Workspaces.GetLocalizedResource(), Build, 640, 520);

		private static UIElement Build(WindowEx window)
		{
			var name = new TextBox { PlaceholderText = Strings.WorkspaceName.GetLocalizedResource(), Width = 300 };
			var list = ToolUi.List();

			void Load()
			{
				list.Items.Clear();
				foreach (var workspace in WorkspaceService.Store.Load().OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase))
				{
					var tabs = string.Join("  |  ", workspace.Tabs.Select(WorkspaceService.DescribeTab));
					list.Items.Add(ToolUi.Line("\uE737", workspace.Name, $"{Strings.WorkspaceTabs.GetLocalizedFormatResource(workspace.Tabs.Count, workspace.SavedAt.LocalDateTime.ToString("g"))}  -  {tabs}",
						ToolUi.Button(Strings.Open.GetLocalizedResource(), "\uE8A7", () => _ = WorkspaceService.RestoreAsync(workspace.Name)),
						ToolUi.Button(Strings.Delete.GetLocalizedResource(), "\uE74D", () =>
						{
							WorkspaceService.Store.Remove(workspace.Name);
							Load();
						})));
				}
			}

			void Save()
			{
				if (string.IsNullOrWhiteSpace(name.Text))
					return;

				WorkspaceService.Store.Save(name.Text.Trim(), WorkspaceService.CurrentTabs(), DateTimeOffset.Now);
				name.Text = string.Empty;
				Load();
			}

			Load();
			return ToolUi.Layout(
			[
				ToolUi.Text(Strings.WorkspacesDescription.GetLocalizedResource(), secondary: true),
				ToolUi.Row(name, ToolUi.Button(Strings.SaveWorkspace.GetLocalizedResource(), "\uE74E", Save, accent: true)),
			], list);
		}
	}
}
