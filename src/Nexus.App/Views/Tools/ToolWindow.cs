// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace Files.App.Views.Tools
{
	/// <summary>
	/// Small window for a NEXUS tool, one per key, with its content built in code.
	/// </summary>
	internal static class ToolWindow
	{
		private static readonly Dictionary<string, WindowEx> windows = [];

		/// <summary>Shows the window of <paramref name="key"/>, creating it with <paramref name="build"/> if needed.</summary>
		public static WindowEx? Show(string key, string title, Func<WindowEx, UIElement> build, int width = 760, int height = 560)
		{
			if (App.AppModel.IsMainWindowClosed)
				return null;

			var themeService = Ioc.Default.GetRequiredService<IAppThemeModeService>();
			if (!windows.TryGetValue(key, out var window))
			{
				window = Create(key, title, build, width, height, themeService);
				windows[key] = window;
			}

			if (window.Content is FrameworkElement root)
				root.RequestedTheme = themeService.AppThemeMode;

			themeService.SetAppThemeMode(window, window.AppWindow.TitleBar, themeService.AppThemeMode, callThemeModeChangedEvent: false);
			window.AppWindow.Show();
			window.Activate();
			return window;
		}

		/// <summary>Closes the window of <paramref name="key"/> so that the next Show builds it again.</summary>
		public static void Close(string key)
		{
			if (windows.TryGetValue(key, out var window))
				window.Close();
		}

		public static nint HandleOf(Window window)
			=> WinRT.Interop.WindowNative.GetWindowHandle(window);

		private static WindowEx Create(string key, string title, Func<WindowEx, UIElement> build, int width, int height, IAppThemeModeService themeService)
		{
			var root = new Grid { RequestedTheme = themeService.AppThemeMode };
			root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
			root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

			var titleBar = new Grid { Height = 36, Padding = new Thickness(12, 0, 160, 0), Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent) };
			titleBar.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, Style = (Style)Application.Current.Resources["App.Theme.CaptionTextBlockStyle"] });
			root.Children.Add(titleBar);

			var window = new WindowEx(480, 320)
			{
				ExtendsContentIntoTitleBar = true,
				Content = root,
				SystemBackdrop = new AppSystemBackdrop(true),
			};

			var body = build(window);
			Grid.SetRow((FrameworkElement)body, 1);
			root.Children.Add(body);

			var appWindow = window.AppWindow;
			appWindow.Title = title;
			appWindow.TitleBar.ExtendsContentIntoTitleBar = true;
			appWindow.SetIcon(AppLifecycleHelper.AppIconPath);
			window.SetTitleBar(titleBar);
			window.Closed += (_, _) =>
			{
				windows.Remove(key);
				if (body is IDisposable disposable)
					disposable.Dispose();
			};
			appWindow.Resize(new SizeInt32(
				Math.Max(1, Convert.ToInt32(width * App.AppModel.AppWindowDPI)),
				Math.Max(1, Convert.ToInt32(height * App.AppModel.AppWindowDPI))));

			return window;
		}
	}
}
