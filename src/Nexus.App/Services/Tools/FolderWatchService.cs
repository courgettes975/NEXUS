// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Extensions.Logging;
using Nexus.Automation.Watch;

namespace Files.App.Services.Tools
{
	/// <summary>
	/// Watches folders while NEXUS is open and raises alerts when files appear, change, disappear or grow abnormally.
	/// </summary>
	public sealed class FolderWatchService : IDisposable
	{
		private const int MaxAlerts = 300;
		private static readonly TimeSpan ToastDelay = TimeSpan.FromSeconds(10);
		private static readonly TimeSpan FolderSizeDelay = TimeSpan.FromSeconds(30);

		private readonly object _gate = new();
		private readonly WatchStore _store = new(SystemIO.Path.Combine(AppStorage.LocalFolderPath, "Watches"));
		private readonly Dictionary<string, SystemIO.FileSystemWatcher> _watchers = [];
		private readonly Dictionary<string, (DateTime Last, int Pending)> _toasts = [];
		private readonly Dictionary<string, DateTime> _sizeChecks = [];
		private readonly GrowthTracker _growth = new();
		private readonly List<WatchAlert> _alerts = [];
		private List<FolderWatch> _watches = [];

		/// <summary>Raised on a worker thread.</summary>
		public event EventHandler<WatchAlert>? AlertRaised;

		public IReadOnlyList<FolderWatch> Watches
		{
			get
			{
				lock (_gate)
					return _watches.ToList();
			}
		}

		public IReadOnlyList<WatchAlert> Alerts
		{
			get
			{
				lock (_gate)
					return _alerts.ToList();
			}
		}

		public void Start()
		{
			lock (_gate)
			{
				_watches = _store.Load();
				Restart();
			}
		}

		public void AddOrUpdate(FolderWatch watch)
		{
			lock (_gate)
			{
				_watches.RemoveAll(w => w.Id == watch.Id);
				_watches.Add(watch);
				_store.Save(_watches);
				Restart();
			}
		}

		public void Remove(string id)
		{
			lock (_gate)
			{
				_watches.RemoveAll(w => w.Id == id);
				_store.Save(_watches);
				Restart();
			}
		}

		public void ClearAlerts()
		{
			lock (_gate)
				_alerts.Clear();
		}

		public void Dispose()
		{
			lock (_gate)
				StopAll();
		}

		private void Restart()
		{
			StopAll();
			foreach (var watch in _watches.Where(w => w.Enabled && SystemIO.Directory.Exists(w.Folder)))
			{
				try
				{
					var watcher = new SystemIO.FileSystemWatcher(watch.Folder)
					{
						IncludeSubdirectories = watch.IncludeSubfolders,
						NotifyFilter = SystemIO.NotifyFilters.FileName | SystemIO.NotifyFilters.DirectoryName | SystemIO.NotifyFilters.Size | SystemIO.NotifyFilters.LastWrite,
						InternalBufferSize = 64 * 1024,
					};
					var id = watch.Id;
					watcher.Created += (_, e) => OnEvent(id, WatchChange.Created, e.FullPath);
					watcher.Changed += (_, e) => OnEvent(id, WatchChange.Changed, e.FullPath);
					watcher.Deleted += (_, e) => OnEvent(id, WatchChange.Deleted, e.FullPath);
					watcher.Renamed += (_, e) => OnEvent(id, WatchChange.Renamed, e.FullPath);
					watcher.Error += (_, e) => App.Logger.LogWarning(e.GetException(), "Folder watch error");
					watcher.EnableRaisingEvents = true;
					_watchers[id] = watcher;
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "Could not watch '{Folder}'", LogPathHelper.RedactPath(watch.Folder));
				}
			}
		}

		private void StopAll()
		{
			foreach (var watcher in _watchers.Values)
			{
				watcher.EnableRaisingEvents = false;
				watcher.Dispose();
			}

			_watchers.Clear();
		}

		private void OnEvent(string id, WatchChange change, string path)
		{
			try
			{
				FolderWatch? watch;
				lock (_gate)
					watch = _watches.FirstOrDefault(w => w.Id == id);

				if (watch is null || !WatchFilter.IsInScope(watch, path))
					return;

				var size = 0L;
				if (change is WatchChange.Created or WatchChange.Changed or WatchChange.Renamed && SystemIO.File.Exists(path))
				{
					size = new SystemIO.FileInfo(path).Length;
					bool grew;
					lock (_gate)
						grew = _growth.ObserveFile(watch, path, size);

					if (grew)
						Raise(new WatchAlert(DateTime.UtcNow, id, WatchChange.Grew, path, size));
				}
				else if (change is WatchChange.Deleted)
				{
					lock (_gate)
						_growth.Forget(path);
				}

				if (WatchFilter.Accepts(watch, change, path))
					Raise(new WatchAlert(DateTime.UtcNow, id, change, path, size));

				if (watch.MaxFolderBytes > 0)
					CheckFolderSize(watch);
			}
			catch (Exception ex)
			{
				// A file can vanish between the event and the size read.
				App.Logger.LogDebug(ex, "Folder watch event skipped");
			}
		}

		private void CheckFolderSize(FolderWatch watch)
		{
			lock (_gate)
			{
				if (_sizeChecks.TryGetValue(watch.Id, out var last) && DateTime.UtcNow - last < FolderSizeDelay)
					return;

				_sizeChecks[watch.Id] = DateTime.UtcNow;
			}

			_ = Task.Run(() =>
			{
				try
				{
					var total = new SystemIO.DirectoryInfo(watch.Folder).EnumerateFiles("*", new SystemIO.EnumerationOptions { RecurseSubdirectories = watch.IncludeSubfolders, IgnoreInaccessible = true }).Sum(f => f.Length);
					bool over;
					lock (_gate)
						over = _growth.ObserveFolder(watch, total);

					if (over)
						Raise(new WatchAlert(DateTime.UtcNow, watch.Id, WatchChange.FolderTooBig, watch.Folder, total));
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "Could not measure a watched folder");
				}
			});
		}

		private void Raise(WatchAlert alert)
		{
			bool toast;
			int pending;
			lock (_gate)
			{
				_alerts.Insert(0, alert);
				if (_alerts.Count > MaxAlerts)
					_alerts.RemoveRange(MaxAlerts, _alerts.Count - MaxAlerts);

				// One notification per watch every few seconds, counting the others.
				var state = _toasts.GetValueOrDefault(alert.WatchId);
				toast = DateTime.UtcNow - state.Last >= ToastDelay;
				pending = state.Pending;
				_toasts[alert.WatchId] = toast ? (DateTime.UtcNow, 0) : (state.Last, state.Pending + 1);
			}

			AlertRaised?.Invoke(this, alert);
			if (toast)
			{
				var body = $"{DescribeChange(alert.Change)} : {SystemIO.Path.GetFileName(alert.Path)}";
				if (pending > 0)
					body += " " + Strings.WatchMoreAlerts.GetLocalizedFormatResource(pending);

				ToolNotifications.Show(Strings.WatchFolder.GetLocalizedResource(), body);
			}
		}

		public static string DescribeChange(WatchChange change)
			=> change switch
			{
				WatchChange.Created => Strings.WatchCreated.GetLocalizedResource(),
				WatchChange.Changed => Strings.WatchChanged.GetLocalizedResource(),
				WatchChange.Deleted => Strings.WatchDeleted.GetLocalizedResource(),
				WatchChange.Renamed => Strings.WatchRenamed.GetLocalizedResource(),
				WatchChange.Grew => Strings.WatchGrew.GetLocalizedResource(),
				_ => Strings.WatchFolderTooBig.GetLocalizedResource(),
			};
	}
}
