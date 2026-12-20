// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Temporary download links: creation dialog and list of the links.
	/// </summary>
	internal static class ShareLinksWindow
	{
		private static readonly (TimeSpan Lifetime, Func<string> Label)[] Lifetimes =
		[
			(TimeSpan.FromHours(1), () => Strings.ShareLinkOneHour.GetLocalizedResource()),
			(TimeSpan.FromDays(1), () => Strings.ShareLinkOneDay.GetLocalizedResource()),
			(TimeSpan.FromDays(7), () => Strings.ShareLinkOneWeek.GetLocalizedResource()),
			(TimeSpan.FromDays(30), () => Strings.ShareLinkOneMonth.GetLocalizedResource()),
		];

		public static void Show()
			=> ToolWindow.Show("ShareLinks", Strings.ShareLinks.GetLocalizedResource(), Build, 860, 520);

		/// <summary>Asks the options of a new link, creates it and copies its address.</summary>
		public static async Task CreateAsync(string file)
		{
			var lifetime = new ComboBox { Header = Strings.ShareLinkLifetime.GetLocalizedResource(), MinWidth = 200 };
			foreach (var (_, label) in Lifetimes)
				lifetime.Items.Add(label());

			lifetime.SelectedIndex = 1;
			var password = new PasswordBox { Header = Strings.ShareLinkPassword.GetLocalizedResource(), Width = 260 };
			var maxDownloads = new NumberBox { Header = Strings.ShareLinkMaxDownloads.GetLocalizedResource(), Minimum = 0, Maximum = 10000, Value = 0, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
			var content = new StackPanel { Spacing = 10 };
			content.Children.Add(ToolUi.Text(SystemIO.Path.GetFileName(file), secondary: true));
			content.Children.Add(lifetime);
			content.Children.Add(password);
			content.Children.Add(maxDownloads);
			content.Children.Add(ToolUi.Text(Strings.ShareLinkLanOnly.GetLocalizedResource(), secondary: true));

			var dialog = new ContentDialog
			{
				Title = Strings.CreateShareLink.GetLocalizedResource(),
				Content = content,
				PrimaryButtonText = Strings.CreateShareLink.GetLocalizedResource(),
				CloseButtonText = Strings.Cancel.GetLocalizedResource(),
				DefaultButton = ContentDialogButton.Primary,
				XamlRoot = ToolUi.MainRoot,
			};
			if (await dialog.TryShowAsync() != ContentDialogResult.Primary)
				return;

			try
			{
				var service = Ioc.Default.GetRequiredService<ShareLinkService>();
				var url = service.Create(file, Lifetimes[Math.Max(0, lifetime.SelectedIndex)].Lifetime, string.IsNullOrEmpty(password.Password) ? null : password.Password, double.IsNaN(maxDownloads.Value) ? 0 : (int)maxDownloads.Value);
				ToolUi.CopyText(url);
				var box = new TextBox { Text = url, IsReadOnly = true, MinWidth = 360 };
				var done = new StackPanel { Spacing = 8 };
				done.Children.Add(ToolUi.Text(Strings.ShareLinkCopied.GetLocalizedResource()));
				done.Children.Add(box);
				await ToolUi.MessageAsync(ToolUi.MainRoot, Strings.CreateShareLink.GetLocalizedResource(), done);
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not create a share link");
				await ToolUi.MessageAsync(ToolUi.MainRoot, Strings.CreateShareLink.GetLocalizedResource(), ToolUi.Text(ex.Message));
			}
		}

		private static UIElement Build(WindowEx window)
		{
			var service = Ioc.Default.GetRequiredService<ShareLinkService>();
			var list = ToolUi.List();

			void Load()
			{
				service.Refresh();
				list.Items.Clear();
				foreach (var link in service.Links)
				{
					var detail = $"{link.ExpiresText}  -  {link.DownloadsText}{(link.HasPassword ? "  -  " + Strings.ShareLinkPassword.GetLocalizedResource() : string.Empty)}  -  {link.Url}";
					list.Items.Add(ToolUi.Line(link.IsExpired ? "\uE823" : "\uE71B", link.FileName, detail,
						ToolUi.Button(Strings.CopyLink.GetLocalizedResource(), "\uE8C8", () => ToolUi.CopyText(link.Url)),
						ToolUi.Button(Strings.Delete.GetLocalizedResource(), "\uE74D", () =>
						{
							service.Remove(link.Token);
							Load();
						})));
				}
			}

			Load();
			return ToolUi.Layout(
			[
				ToolUi.Text(Strings.ShareLinksDescription.GetLocalizedResource() + " " + Strings.ShareLinkLanOnly.GetLocalizedResource(), secondary: true),
				ToolUi.Row(
					ToolUi.Button(Strings.Refresh.GetLocalizedResource(), "\uE72C", Load),
					ToolUi.Button(Strings.ShareLinkRemoveExpired.GetLocalizedResource(), "\uE74D", () =>
					{
						service.RemoveExpired();
						Load();
					})),
			], list);
		}
	}
}
