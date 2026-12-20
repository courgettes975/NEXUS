// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.ViewModels.Network;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace Files.App.Views.Network
{
	/// <summary>
	/// Content of the NEXUS local network window.
	/// </summary>
	public sealed partial class LanNetworkPage : Page
	{
		public LanNetworkViewModel ViewModel { get; }

		public FrameworkElement TitleBarElement
			=> WindowTitleBar;

		/// <summary>Handle of the window, for the file and folder pickers.</summary>
		public nint WindowHandle { get; set; }

		public LanNetworkPage()
		{
			ViewModel = new LanNetworkViewModel(Ioc.Default.GetRequiredService<Services.Network.LanNetworkService>());
			InitializeComponent();
		}

		private void MessageTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
		{
			if (e.Key != VirtualKey.Enter)
				return;

			e.Handled = true;
			if (ViewModel.SendMessageCommand.CanExecute(null))
				ViewModel.SendMessageCommand.Execute(null);
		}

		private void AddFiles_Click(object sender, RoutedEventArgs e)
			=> Pick(false);

		private void AddFolder_Click(object sender, RoutedEventArgs e)
			=> Pick(true);

		private void Pick(bool folders)
		{
			var dialogs = Ioc.Default.GetRequiredService<ICommonDialogService>();
			if (dialogs.Open_FileOpenDialogMultiple(WindowHandle, folders, Environment.SpecialFolder.UserProfile, out var paths))
				ViewModel.AddFilesToSend(paths);
		}

		private void SendArea_DragOver(object sender, DragEventArgs e)
		{
			if (!ViewModel.CanEditFiles || !FilesystemHelpers.HasDraggedStorageItems(e.DataView))
				return;

			e.Handled = true;
			e.AcceptedOperation = DataPackageOperation.Copy;
			e.DragUIOverride.Caption = Strings.LanAddToSend.GetLocalizedResource();
		}

		private async void SendArea_Drop(object sender, DragEventArgs e)
		{
			var deferral = e.GetDeferral();
			try
			{
				var items = await FilesystemHelpers.GetDraggedStorageItems(e.DataView);
				ViewModel.AddFilesToSend(items.Select(item => item.Path).Where(path => !string.IsNullOrEmpty(path) && !FtpHelpers.IsFtpPath(path)));
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not read the items dropped on the local network window");
			}
			finally
			{
				deferral.Complete();
			}
		}

		private void CodeTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
		{
			if (e.Key != VirtualKey.Enter)
				return;

			e.Handled = true;
			ViewModel.SubmitCodeCommand.Execute(null);
		}
	}
}
