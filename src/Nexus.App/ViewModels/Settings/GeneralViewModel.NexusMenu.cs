// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Data.Factories;
using System.Collections.Specialized;

namespace Files.App.ViewModels.Settings
{
	/// <summary>One NEXUS item of the right click in the settings: shown or not, and its place.</summary>
	public sealed partial class NexusMenuItemSetting : ObservableObject
	{
		private readonly Action<NexusMenuItemSetting> _changed;

		internal NexusMenuItemSetting(string id, string label, string glyph, bool isShown, Action<NexusMenuItemSetting> changed, Action<NexusMenuItemSetting, int> move)
		{
			Id = id;
			Label = label;
			Glyph = glyph;
			_isShown = isShown;
			_changed = changed;
			MoveUpCommand = new RelayCommand(() => move(this, -1));
			MoveDownCommand = new RelayCommand(() => move(this, 1));
		}

		public string Id { get; }

		public string Label { get; }

		public string Glyph { get; }

		public RelayCommand MoveUpCommand { get; }

		public RelayCommand MoveDownCommand { get; }

		private bool _isShown;
		public bool IsShown
		{
			get => _isShown;
			set
			{
				if (SetProperty(ref _isShown, value))
					_changed(this);
			}
		}
	}

	public sealed partial class GeneralViewModel
	{
		private ObservableCollection<NexusMenuItemSetting>? nexusMenuItems;
		private RelayCommand? resetNexusMenuCommand;

		/// <summary>NEXUS items of the right click, in their order. Dragging an item or using its arrows saves the new order.</summary>
		public ObservableCollection<NexusMenuItemSetting> NexusMenuItems
			=> nexusMenuItems ??= LoadNexusMenuItems();

		public RelayCommand ResetNexusMenuCommand
			=> resetNexusMenuCommand ??= new RelayCommand(ResetNexusMenu);

		public bool NexusCompactContextMenu
		{
			get => UserSettingsService.GeneralSettingsService.NexusCompactContextMenu;
			set
			{
				if (value != UserSettingsService.GeneralSettingsService.NexusCompactContextMenu)
				{
					UserSettingsService.GeneralSettingsService.NexusCompactContextMenu = value;
					OnPropertyChanged();
				}
			}
		}

		private ObservableCollection<NexusMenuItemSetting> LoadNexusMenuItems()
		{
			var items = new ObservableCollection<NexusMenuItemSetting>(
				NexusContextMenu.OrderedEntries().Select(entry => new NexusMenuItemSetting(entry.Id, entry.Label, entry.Glyph, !NexusContextMenu.IsHidden(entry.Id), SaveNexusMenuHidden, MoveNexusMenuItem)));
			items.CollectionChanged += NexusMenuItems_CollectionChanged;
			return items;
		}

		private void NexusMenuItems_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			// A drag and drop removes then adds the item: the order is saved once it is back in the list.
			if (e.Action != NotifyCollectionChangedAction.Remove)
				UserSettingsService.GeneralSettingsService.NexusContextMenuOrder = NexusMenuItems.Select(item => item.Id).ToList();
		}

		private void SaveNexusMenuHidden(NexusMenuItemSetting item)
			=> UserSettingsService.GeneralSettingsService.NexusContextMenuHidden = NexusMenuItems.Where(menuItem => !menuItem.IsShown).Select(menuItem => menuItem.Id).ToList();

		private void MoveNexusMenuItem(NexusMenuItemSetting item, int offset)
		{
			var index = NexusMenuItems.IndexOf(item);
			var target = index + offset;
			if (index < 0 || target < 0 || target >= NexusMenuItems.Count)
				return;

			NexusMenuItems.Move(index, target);
		}

		private void ResetNexusMenu()
		{
			UserSettingsService.GeneralSettingsService.NexusContextMenuOrder = null;
			UserSettingsService.GeneralSettingsService.NexusContextMenuHidden = null;
			NexusCompactContextMenu = false;
			var items = NexusMenuItems;
			items.CollectionChanged -= NexusMenuItems_CollectionChanged;
			items.Clear();
			foreach (var entry in NexusContextMenu.Entries)
				items.Add(new NexusMenuItemSetting(entry.Id, entry.Label, entry.Glyph, true, SaveNexusMenuHidden, MoveNexusMenuItem));

			items.CollectionChanged += NexusMenuItems_CollectionChanged;
		}
	}
}
