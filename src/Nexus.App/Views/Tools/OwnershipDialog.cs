// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Shows the owner and the permissions of an item, and takes ownership of it.
	/// </summary>
	internal static class OwnershipDialog
	{
		public static async Task ShowAsync(string path)
		{
			var isFolder = SystemIO.Directory.Exists(path);
			var (owner, rules, error) = await Task.Run(() => Read(path, isFolder));

			var content = new StackPanel { Spacing = 6, MinWidth = 460 };
			content.Children.Add(ToolUi.Text(path, secondary: true));
			content.Children.Add(ToolUi.Header(Strings.OwnershipOwner.GetLocalizedFormatResource(owner ?? "?")));
			if (error is not null)
				content.Children.Add(ToolUi.Text(error));

			var list = new StackPanel { Spacing = 2 };
			foreach (var rule in rules)
				list.Children.Add(ToolUi.Line(rule.Allow ? "\uE73E" : "\uE711", rule.Identity, $"{rule.Rights}{(rule.Inherited ? "  -  " + Strings.OwnershipInherited.GetLocalizedResource() : string.Empty)}"));

			content.Children.Add(new ScrollViewer { Content = list, MaxHeight = 300 });
			content.Children.Add(ToolUi.Text(Strings.OwnershipTakeHint.GetLocalizedResource(), secondary: true));

			var dialog = new ContentDialog
			{
				Title = Strings.ShowOwnership.GetLocalizedResource(),
				Content = content,
				PrimaryButtonText = Strings.OwnershipTake.GetLocalizedResource(),
				CloseButtonText = Strings.Close.GetLocalizedResource(),
				DefaultButton = ContentDialogButton.Close,
				XamlRoot = ToolUi.MainRoot,
			};
			if (await dialog.TryShowAsync() == ContentDialogResult.Primary)
				TakeOwnership(path, isFolder);
		}

		private sealed record Rule(string Identity, string Rights, bool Allow, bool Inherited);

		private static (string? Owner, List<Rule> Rules, string? Error) Read(string path, bool isFolder)
		{
			try
			{
				FileSystemSecurity security = isFolder
					? new SystemIO.DirectoryInfo(path).GetAccessControl()
					: new SystemIO.FileInfo(path).GetAccessControl();
				var owner = security.GetOwner(typeof(NTAccount))?.Value;
				var rules = security.GetAccessRules(true, true, typeof(NTAccount))
					.OfType<FileSystemAccessRule>()
					.Select(rule => new Rule(rule.IdentityReference.Value, rule.FileSystemRights.ToString(), rule.AccessControlType == AccessControlType.Allow, rule.IsInherited))
					.ToList();
				return (owner, rules, null);
			}
			catch (Exception ex)
			{
				return (null, [], ex.Message);
			}
		}

		// icacls is used with the SID so that it works whatever the language of Windows.
		private static void TakeOwnership(string path, bool isFolder)
		{
			var sid = WindowsIdentity.GetCurrent().User?.Value;
			if (sid is null)
				return;

			var recurse = isFolder ? " /t" : string.Empty;
			var grant = isFolder ? "(OI)(CI)F" : "F";
			var command = $"/c icacls \"{path}\" /setowner *{sid}{recurse} /c && icacls \"{path}\" /grant *{sid}:{grant}{recurse} /c";
			try
			{
				Process.Start(new ProcessStartInfo("cmd.exe", command)
				{
					UseShellExecute = true,
					Verb = "runas",
					WindowStyle = ProcessWindowStyle.Hidden,
				})?.Dispose();
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not take ownership");
			}
		}
	}
}
