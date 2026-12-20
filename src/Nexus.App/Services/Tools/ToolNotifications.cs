// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace Files.App.Services.Tools
{
	internal static class ToolNotifications
	{
		public static void Show(string title, string body)
		{
			try
			{
				var notification = new AppNotificationBuilder()
					.AddText(title)
					.AddText(body)
					.BuildNotification();
				AppNotificationManager.Default.Show(notification);
			}
			catch (Exception ex)
			{
				App.Logger.LogWarning(ex, "Could not show a notification");
			}
		}
	}
}
