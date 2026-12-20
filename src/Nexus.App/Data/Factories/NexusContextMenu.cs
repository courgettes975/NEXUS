// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Files.App.Services.Network;
using Files.App.Services.Tools;
using Microsoft.Extensions.Logging;
using Nexus.Automation.Convert;
using Nexus.Automation.Workspaces;
using Nexus.Security.Metadata;
using Windows.Storage;

namespace Files.App.Data.Factories
{
	/// <summary>State of the right click used to decide which NEXUS items show.</summary>
	internal sealed record NexusMenuContext(bool ItemsSelected, IReadOnlyList<ListedItem> SelectedItems, bool AreAllItemsFolders, bool CanDecompress)
	{
		public bool SingleFolder
			=> SelectedItems.Count == 1 && AreAllItemsFolders;

		public bool SingleFile
			=> SelectedItems.Count == 1 && SelectedItems[0].PrimaryItemAttribute == StorageItemTypes.File;

		public IEnumerable<string> Paths
			=> SelectedItems.Select(item => item.ItemPath).OfType<string>().Where(path => path.Length > 0);
	}

	/// <summary>One NEXUS item of the right click, that the user can hide and move in the settings.</summary>
	internal sealed class NexusMenuEntry(string id, Func<string> label, Func<string> glyph, Func<NexusMenuContext, ContextMenuFlyoutItemViewModel> build)
	{
		public string Id { get; } = id;

		public string Label
			=> label();

		public string Glyph
			=> glyph();

		public ContextMenuFlyoutItemViewModel Build(NexusMenuContext context)
			=> build(context);
	}

	/// <summary>
	/// Builds the NEXUS part of the right click from the order, the hidden items and the compact mode chosen in the settings.
	/// </summary>
	internal static class NexusContextMenu
	{
		public const string PlaceholderId = "NexusContextMenuPlaceholder";

		private const string DefaultGlyph = "\uE8A5";

		private static readonly ICommandManager Commands = Ioc.Default.GetRequiredService<ICommandManager>();
		private static readonly IUserSettingsService UserSettingsService = Ioc.Default.GetRequiredService<IUserSettingsService>();

		private static IReadOnlyList<NexusMenuEntry>? entries;

		/// <summary>Every configurable item, in the default order.</summary>
		public static IReadOnlyList<NexusMenuEntry> Entries
			=> entries ??= CreateEntries();

		/// <summary>The entries in the order saved by the user; new entries keep their default place.</summary>
		public static IReadOnlyList<NexusMenuEntry> OrderedEntries()
		{
			var saved = UserSettingsService.GeneralSettingsService.NexusContextMenuOrder ?? [];
			var byId = Entries.ToDictionary(entry => entry.Id, StringComparer.Ordinal);
			var ordered = saved.Where(byId.ContainsKey).Distinct(StringComparer.Ordinal).Select(id => byId[id]).ToList();
			for (var i = 0; i < Entries.Count; i++)
			{
				var entry = Entries[i];
				if (ordered.Contains(entry))
					continue;

				// Inserted after the entry that precedes it by default.
				var previous = i > 0 ? ordered.IndexOf(Entries[i - 1]) : -1;
				ordered.Insert(previous + 1, entry);
			}

			return ordered;
		}

		public static bool IsHidden(string id)
			=> UserSettingsService.GeneralSettingsService.NexusContextMenuHidden?.Contains(id, StringComparer.Ordinal) == true;

		/// <summary>The visible NEXUS items, or one NEXUS sub-menu holding them in compact mode.</summary>
		public static IEnumerable<ContextMenuFlyoutItemViewModel> Build(NexusMenuContext context)
		{
			var items = new List<ContextMenuFlyoutItemViewModel>();
			foreach (var entry in OrderedEntries())
			{
				if (IsHidden(entry.Id))
					continue;

				try
				{
					var item = entry.Build(context);
					if (item.ShowItem)
						items.Add(item);
				}
				catch (Exception ex)
				{
					App.Logger.LogWarning(ex, "Could not build the context menu item {Id}", entry.Id);
				}
			}

			if (!UserSettingsService.GeneralSettingsService.NexusCompactContextMenu || items.Count == 0)
				return items;

			return
			[
				new ContextMenuFlyoutItemViewModel
				{
					Text = "NEXUS",
					Glyph = "\uE71D",
					ShowInRecycleBin = true,
					ShowInSearchPage = true,
					ShowInFtpPage = true,
					ShowInZipPage = true,
					Items = items,
					ID = "NexusCompactMenu",
				}
			];
		}

		private static List<NexusMenuEntry> CreateEntries()
			=>
			[
				// Existing NEXUS tools
				Command(CommandCodes.OpenBulkRename, context => context.ItemsSelected),
				SendToPeerEntry(),
				Command(CommandCodes.OpenLanNetwork, context => !context.ItemsSelected),
				Command(CommandCodes.CreateShareLink, context => context.ItemsSelected && context.SingleFile),
				Command(CommandCodes.OpenShareLinks, context => !context.ItemsSelected),
				Command(CommandCodes.SendToRemote, context => context.ItemsSelected && Commands.SendToRemote.IsExecutable),
				Command(CommandCodes.OpenRemoteConnections, context => !context.ItemsSelected),
				Command(CommandCodes.OpenDashboard, context => !context.ItemsSelected),
				Command(CommandCodes.OpenInstantSearch, context => !context.ItemsSelected),
				WorkspacesEntry(),
				FavoritesEntry(),
				Command(CommandCodes.SaveFileVersion, context => context.ItemsSelected && Commands.SaveFileVersion.IsExecutable),
				Command(CommandCodes.OpenHistory, context => !context.ItemsSelected),
				Command(CommandCodes.OpenDiskSpace, context => !context.ItemsSelected),
				Command(CommandCodes.ShowFolderSize, context => context.ItemsSelected && context.AreAllItemsFolders),
				Command(CommandCodes.OpenAutomation, context => !context.ItemsSelected),
				Command(CommandCodes.SortDownloads, context => !context.ItemsSelected),
				Command(CommandCodes.WatchFolder, context => !context.ItemsSelected || context.SingleFolder),
				Command(CommandCodes.OpenIntegratedTerminal, context => !context.ItemsSelected || context.SingleFolder),
				TerminalEntry(),
				Command(CommandCodes.ShareFolderOnLan, context => context.ItemsSelected && Commands.ShareFolderOnLan.IsExecutable),
				Command(CommandCodes.OpenSharedFolders, context => !context.ItemsSelected),
				Command(CommandCodes.AddToVault, context => context.ItemsSelected),
				Command(CommandCodes.OpenVault, context => !context.ItemsSelected),
				Command(CommandCodes.CompareItems, context => context.ItemsSelected && Commands.CompareItems.IsExecutable),
				Command(CommandCodes.SyncFolders, _ => Commands.SyncFolders.IsExecutable),
				Command(CommandCodes.BackupFolder, _ => Commands.BackupFolder.IsExecutable),
				Command(CommandCodes.FileVersions, context => context.ItemsSelected && Commands.FileVersions.IsExecutable),
				Command(CommandCodes.VerifyIntegrity, context => !context.ItemsSelected || context.SingleFolder),
				Command(CommandCodes.FixPathIssues, context => !context.ItemsSelected || context.SingleFolder),
				Command(CommandCodes.EditNote, context => context.ItemsSelected && Commands.EditNote.IsExecutable),
				Command(CommandCodes.OpenTagsNotes, context => !context.ItemsSelected),
				Command(CommandCodes.ImageTools, context => context.ItemsSelected && Commands.ImageTools.IsExecutable),
				ConvertEntry(),
				Command(CommandCodes.ExtractTextOcr, context => context.ItemsSelected && context.Paths.Any() && context.Paths.All(OcrService.CanRead)),
				Command(CommandCodes.CleanMetadata, context => context.ItemsSelected && context.Paths.Any(MetadataCleaner.CanClean)),

				// Path and file options
				CopyPathEntry(),
				Command(CommandCodes.NewDatedFolder, context => !context.ItemsSelected),
				Command(CommandCodes.CreateFolderWithSelection, context => context.ItemsSelected),
				DuplicateEntry(),
				Command(CommandCodes.CompressIntoArchive, context => context.ItemsSelected && Commands.CompressIntoArchive.IsExecutable),
				Command(CommandCodes.CompressIntoTar, context => context.ItemsSelected && Commands.CompressIntoTar.IsExecutable),
				Command(CommandCodes.DecompressArchive, context => context.ItemsSelected && context.CanDecompress && Commands.DecompressArchive.IsExecutable),
				Command(CommandCodes.ShowOwnership, context => context.ItemsSelected && context.SelectedItems.Count == 1),
				Command(CommandCodes.OpenSmartTrash, context => !context.ItemsSelected),
				Command(CommandCodes.SecureDelete, context => context.ItemsSelected && Commands.SecureDelete.IsExecutable),
			];

		private static NexusMenuEntry Command(CommandCodes code, Func<NexusMenuContext, bool> isVisible)
			=> new(
				code.ToString(),
				() => Commands[code].Label,
				() => GlyphOf(Commands[code]),
				context => new ContextMenuFlyoutItemViewModelBuilder(Commands[code]) { IsVisible = isVisible(context) }.Build());

		private static string GlyphOf(IRichCommand command)
			=> string.IsNullOrEmpty(command.Glyph.BaseGlyph) ? DefaultGlyph : command.Glyph.BaseGlyph;

		private static ContextMenuFlyoutItemViewModel SubMenu(string text, string glyph, bool show, List<ContextMenuFlyoutItemViewModel> items)
			=> new()
			{
				Text = text,
				Glyph = glyph,
				ShowItem = show && items.Count > 0,
				ShowInRecycleBin = false,
				ShowInSearchPage = true,
				ShowInFtpPage = false,
				ShowInZipPage = false,
				Items = items,
			};

		private static ContextMenuFlyoutItemViewModel Item(string text, string glyph, IRichCommand command, object? parameter)
			=> new()
			{
				Text = text,
				Glyph = glyph,
				Command = command,
				CommandParameter = parameter,
				ShowItem = true,
				ShowInRecycleBin = false,
				ShowInSearchPage = true,
				ShowInFtpPage = false,
				ShowInZipPage = false,
			};

		private static NexusMenuEntry CopyPathEntry()
			=> new("CopyPathAs", () => Strings.CopyPathAs.GetLocalizedResource(), () => "\uE8C8", context => SubMenu(
				Strings.CopyPathAs.GetLocalizedResource(),
				"\uE8C8",
				context.ItemsSelected,
				[
					Item(Strings.CopyPathWindows.GetLocalizedResource(), "\uE8C8", Commands.CopyPathAs, "Windows"),
					Item(Strings.CopyPathQuoted.GetLocalizedResource(), "\uE8C8", Commands.CopyPathAs, "Quoted"),
					Item(Strings.CopyPathUnc.GetLocalizedResource(), "\uE8CE", Commands.CopyPathAs, "Unc"),
					Item(Strings.CopyPathWsl.GetLocalizedResource(), "\uE756", Commands.CopyPathAs, "Wsl"),
					Item(Strings.CopyPathUnix.GetLocalizedResource(), "\uE756", Commands.CopyPathAs, "Unix"),
					Item(Strings.CopyPathUrl.GetLocalizedResource(), "\uE71B", Commands.CopyPathAs, "FileUrl"),
				]));

		private static NexusMenuEntry TerminalEntry()
			=> new("OpenTerminalHere", () => Strings.OpenTerminalHere.GetLocalizedResource(), () => "\uE756", context => SubMenu(
				Strings.OpenTerminalHere.GetLocalizedResource(),
				"\uE756",
				!context.ItemsSelected || context.SingleFolder,
				[
					Item("PowerShell", "\uE756", Commands.OpenTerminalHere, "powershell"),
					Item(Strings.TerminalAsAdmin.GetLocalizedFormatResource("PowerShell"), "\uE7EF", Commands.OpenTerminalHere, "powershell|admin"),
					Item("cmd", "\uE756", Commands.OpenTerminalHere, "cmd"),
					Item(Strings.TerminalAsAdmin.GetLocalizedFormatResource("cmd"), "\uE7EF", Commands.OpenTerminalHere, "cmd|admin"),
					Item("WSL", "\uE756", Commands.OpenTerminalHere, "wsl"),
				]));

		private static NexusMenuEntry DuplicateEntry()
			=> new("DuplicateWithSuffix", () => Strings.DuplicateWithSuffix.GetLocalizedResource(), () => "\uE8C8", context => SubMenu(
				Strings.DuplicateWithSuffix.GetLocalizedResource(),
				"\uE8C8",
				context.ItemsSelected,
				[
					Item(Strings.DuplicateCopy.GetLocalizedResource(), "\uE8C8", Commands.DuplicateWithSuffix, "Copy"),
					Item(Strings.DuplicateVersion.GetLocalizedResource(), "\uE81C", Commands.DuplicateWithSuffix, "Version"),
					Item(Strings.DuplicateDate.GetLocalizedResource(), "\uE787", Commands.DuplicateWithSuffix, "Date"),
				]));

		private static NexusMenuEntry ConvertEntry()
			=> new("ConvertTo", () => Strings.ConvertTo.GetLocalizedResource(), () => "\uE8AB", context =>
			{
				var targets = context.ItemsSelected && !context.AreAllItemsFolders ? ConvertCatalog.CommonTargets(context.Paths) : [];
				return SubMenu(
					Strings.ConvertTo.GetLocalizedResource(),
					"\uE8AB",
					targets.Count > 0,
					targets.Select(target => Item(target.ToUpperInvariant(), "\uE8AB", Commands.ConvertTo, target)).ToList());
			});

		private static NexusMenuEntry SendToPeerEntry()
			=> new("SendToLanPeer", () => Commands.SendToLanPeer.Label, () => GlyphOf(Commands.SendToLanPeer), context =>
			{
				if (!context.ItemsSelected || !Commands.SendToLanPeer.IsExecutable)
					return SubMenu(Commands.SendToLanPeer.Label, GlyphOf(Commands.SendToLanPeer), false, []);

				var lan = Ioc.Default.GetRequiredService<LanNetworkService>();
				var items = lan.Peers
					.Where(peer => peer.IsOnline && peer.IsPaired)
					.Select(peer => Item(peer.Title, "\uE7F4", Commands.SendToLanPeerDirect, peer.Id.ToString()))
					.ToList();

				items.Add(new ContextMenuFlyoutItemViewModelBuilder(Commands.SendToLanPeer).Build());
				return SubMenu(Commands.SendToLanPeer.Label, GlyphOf(Commands.SendToLanPeer), true, items);
			});

		private static NexusMenuEntry WorkspacesEntry()
			=> new("Workspaces", () => Strings.Workspaces.GetLocalizedResource(), () => "\uE737", context =>
			{
				var items = new List<ContextMenuFlyoutItemViewModel>();
				if (!context.ItemsSelected)
				{
					items.AddRange(WorkspaceService.Store.Load().Select(workspace => Item(workspace.Name, "\uE737", Commands.RestoreWorkspace, workspace.Name)));
					if (items.Count > 0)
						items.Add(new ContextMenuFlyoutItemViewModel { ItemType = ContextMenuFlyoutItemType.Separator, ShowItem = true, ShowInSearchPage = true });

					items.Add(new ContextMenuFlyoutItemViewModelBuilder(Commands.SaveWorkspace).Build());
					items.Add(new ContextMenuFlyoutItemViewModelBuilder(Commands.OpenWorkspaces).Build());
				}

				return SubMenu(Strings.Workspaces.GetLocalizedResource(), "\uE737", !context.ItemsSelected, items);
			});

		private static NexusMenuEntry FavoritesEntry()
			=> new("Favorites", () => Strings.Favorites.GetLocalizedResource(), () => "\uE734", context =>
			{
				var items = new List<ContextMenuFlyoutItemViewModel>
				{
					new ContextMenuFlyoutItemViewModelBuilder(Commands.PinFolderToSidebar) { IsVisible = Commands.PinFolderToSidebar.IsExecutable }.Build(),
					new ContextMenuFlyoutItemViewModelBuilder(Commands.UnpinFolderFromSidebar) { IsVisible = Commands.UnpinFolderFromSidebar.IsExecutable }.Build(),
				};

				var pinned = App.QuickAccessManager.Model.PinnedFolders
					.Where(path => !string.IsNullOrEmpty(path) && path.Contains('\\'))
					.Select(path => Item(SystemIO.Path.GetFileName(SystemIO.Path.TrimEndingDirectorySeparator(path)) is { Length: > 0 } name ? name : path, "\uE8B7", Commands.OpenFavorite, path))
					.ToList();

				items = items.Where(item => item.ShowItem).ToList();
				if (items.Count > 0 && pinned.Count > 0)
					items.Add(new ContextMenuFlyoutItemViewModel { ItemType = ContextMenuFlyoutItemType.Separator, ShowItem = true, ShowInSearchPage = true });

				items.AddRange(pinned);
				return SubMenu(Strings.Favorites.GetLocalizedResource(), "\uE734", true, items);
			});
	}
}
