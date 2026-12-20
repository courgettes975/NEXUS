// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace Files.App.Actions
{
	[GeneratedRichCommand]
	internal sealed partial class OpenTerminalHereAction : ObservableObject, IAction
	{
		public string Label
			=> Strings.OpenTerminalHere.GetLocalizedResource();

		public string Description
			=> Strings.OpenTerminalHereDescription.GetLocalizedResource();

		public ActionCategory Category
			=> ActionCategory.Open;

		public RichGlyph Glyph
			=> new(baseGlyph: "\uE756");

		public bool IsExecutable
			=> ToolContext.InRealFolder;

		public OpenTerminalHereAction()
		{
			ToolContext.Page.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName is nameof(IContentPageContext.PageType))
					OnPropertyChanged(nameof(IsExecutable));
			};
		}

		/// <param name="parameter">"powershell", "cmd" or "wsl", with "|admin" to run elevated.</param>
		public Task ExecuteAsync(object? parameter = null)
		{
			if (ToolContext.TargetFolder() is not { } folder)
				return Task.CompletedTask;

			var parts = (parameter as string ?? "powershell").Split('|');
			var admin = parts.Contains("admin");
			var info = parts[0] switch
			{
				"cmd" => new ProcessStartInfo("cmd.exe", $"/k cd /d \"{folder}\""),
				"wsl" => new ProcessStartInfo("wsl.exe", $"--cd \"{folder}\""),
				_ => new ProcessStartInfo("powershell.exe", $"-NoExit -Command \"Set-Location -LiteralPath '{folder.Replace("'", "''")}'\""),
			};

			// An elevated process starts in System32 whatever WorkingDirectory says, hence the folder in the arguments.
			info.UseShellExecute = true;
			info.WorkingDirectory = folder;
			if (admin)
				info.Verb = "runas";

			try
			{
				Process.Start(info)?.Dispose();
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not open a terminal");
			}

			return Task.CompletedTask;
		}
	}
}
