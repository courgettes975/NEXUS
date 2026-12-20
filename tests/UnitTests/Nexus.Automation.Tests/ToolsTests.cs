// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Nexus.Automation.Convert;
using Nexus.Automation.Sorting;
using Nexus.Automation.Trash;
using Nexus.Automation.Watch;
using Nexus.Automation.Workspaces;

namespace Nexus.Automation.Tests;

[TestClass]
public sealed class ToolsTests
{
	private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

	private static TrashEntry Entry(string name, int daysAgo, long size, string folder = @"C:\Docs")
		=> new(name, name, Path.Combine(folder, name), Now.AddDays(-daysAgo), size, false);

	[TestMethod]
	public void PurgeRemovesOldItemsThenOldestUntilUnderSize()
	{
		var entries = new[] { Entry("a", 40, 10), Entry("b", 20, 50), Entry("c", 10, 50), Entry("d", 1, 50) };
		var purge = TrashPlanner.SelectForPurge(entries, new TrashPolicy(30, 100), Now);
		CollectionAssert.AreEqual(new[] { "a", "b" }, purge.Select(entry => entry.Name).ToArray());
		Assert.AreEqual(0, TrashPlanner.SelectForPurge(entries, new TrashPolicy(0, 0), Now).Count);
	}

	[TestMethod]
	public void TrashFilterMatchesNameFolderAndDates()
	{
		var entries = new[] { Entry("facture mars.pdf", 5, 1, @"C:\Compta"), Entry("photo.jpg", 2, 1), Entry("facture avril.pdf", 1, 1) };
		Assert.AreEqual(2, TrashPlanner.Filter(entries, "facture", null, null).Count());
		Assert.AreEqual(1, TrashPlanner.Filter(entries, "compta", null, null).Count());
		Assert.AreEqual(2, TrashPlanner.Filter(entries, null, Now.AddDays(-3), null).Count());
		Assert.AreEqual(1, TrashPlanner.DeletedSince(entries, Now.AddDays(-1.5)).Count());
	}

	[TestMethod]
	public void WorkspacesAreSavedReplacedAndRemoved()
	{
		using var folder = new TempFolder();
		var store = new WorkspaceStore(folder.Path);
		store.Save("Chantier", [@"C:\A", @"D:\B", " "], Now);
		store.Save("chantier", [@"C:\C"], Now);
		store.Save("Compta", [@"C:\D"], Now);
		var all = store.Load();
		Assert.AreEqual(2, all.Count);
		CollectionAssert.AreEqual(new[] { @"C:\C" }, store.Find("CHANTIER")!.Tabs);
		Assert.IsTrue(store.Remove("Compta"));
		Assert.IsFalse(store.Remove("Compta"));
		Assert.AreEqual(1, store.Load().Count);
	}

	[TestMethod]
	public void SorterPlansByTypeAndAppliesWithoutOverwriting()
	{
		using var folder = new TempFolder();
		folder.File("photo.jpg");
		folder.File("doc.pdf");
		folder.File("film.mp4.crdownload");
		folder.File("PDF/doc.pdf", "old");
		var plan = DownloadsSorter.Plan(folder.Path, new SortOptions(), DateTime.UtcNow);
		Assert.AreEqual(2, plan.Count);
		Assert.IsTrue(plan.Any(move => move.Group == "Images" && move.Target.EndsWith(Path.Combine("Images", "photo.jpg"))));
		Assert.IsTrue(plan.Any(move => move.Target.EndsWith(Path.Combine("PDF", "doc (2).pdf"))));

		var result = DownloadsSorter.Apply(plan);
		Assert.AreEqual(2, result.Moved);
		Assert.IsTrue(folder.Exists("Images/photo.jpg"));
		Assert.IsTrue(folder.Exists("PDF/doc (2).pdf"));
		Assert.IsTrue(folder.Exists("film.mp4.crdownload"));
	}

	[TestMethod]
	public void SorterGroupsByMonthAndSource()
	{
		using var folder = new TempFolder();
		folder.File("a.zip", modified: new DateTime(2026, 3, 5));
		folder.File("b.zip", modified: DateTime.Now);
		var byMonth = DownloadsSorter.Plan(folder.Path, new SortOptions { Mode = SortMode.ByMonth, OlderThanDays = 7 }, DateTime.UtcNow);
		Assert.AreEqual(1, byMonth.Count);
		Assert.AreEqual("2026-03", byMonth[0].Group);

		var bySource = DownloadsSorter.Plan(folder.Path, new SortOptions { Mode = SortMode.BySource }, DateTime.UtcNow, path => path.EndsWith("a.zip") ? "github.com" : null);
		CollectionAssert.AreEquivalent(new[] { "github.com", DownloadsSorter.UnknownSource }, bySource.Select(move => move.Group).ToArray());
	}

	[TestMethod]
	public void ZoneIdentifierGivesHost()
	{
		Assert.AreEqual("github.com", DownloadsSorter.HostOf("[ZoneTransfer]\r\nZoneId=3\r\nReferrerUrl=https://example.org/\r\nHostUrl=https://www.github.com/x.zip\r\n"));
		Assert.AreEqual("example.org", DownloadsSorter.HostOf("[ZoneTransfer]\nZoneId=3\nReferrerUrl=https://example.org/page\nHostUrl=about:internet\n"));
		Assert.IsNull(DownloadsSorter.HostOf(null));
	}

	[TestMethod]
	public void WatchFilterAndGrowthTracker()
	{
		var root = Path.Combine(Path.GetTempPath(), "watch");
		var watch = new FolderWatch { Folder = root, Patterns = "*.log", OnCreated = true, GrowthAlertBytes = 100, MaxFolderBytes = 1000 };
		Assert.IsTrue(WatchFilter.Accepts(watch, WatchChange.Created, Path.Combine(root, "a.log")));
		Assert.IsFalse(WatchFilter.Accepts(watch, WatchChange.Created, Path.Combine(root, "a.txt")));
		Assert.IsFalse(WatchFilter.Accepts(watch, WatchChange.Changed, Path.Combine(root, "a.log")));
		Assert.IsFalse(WatchFilter.Accepts(watch, WatchChange.Created, Path.Combine(root, "sub", "a.log")));
		Assert.IsTrue(WatchFilter.Accepts(watch with { IncludeSubfolders = true }, WatchChange.Created, Path.Combine(root, "sub", "a.log")));

		var tracker = new GrowthTracker();
		var file = Path.Combine(root, "a.log");
		Assert.IsFalse(tracker.ObserveFile(watch, file, 10));
		Assert.IsFalse(tracker.ObserveFile(watch, file, 50));
		Assert.IsTrue(tracker.ObserveFile(watch, file, 200));
		Assert.IsFalse(tracker.ObserveFile(watch, file, 400));
		Assert.IsTrue(tracker.ObserveFolder(watch, 2000));
		Assert.IsFalse(tracker.ObserveFolder(watch, 3000));
		Assert.IsFalse(tracker.ObserveFolder(watch, 10));
		Assert.IsTrue(tracker.ObserveFolder(watch, 2000));
	}

	[TestMethod]
	public void WatchStoreRoundTrips()
	{
		using var folder = new TempFolder();
		var store = new WatchStore(folder.Path);
		store.Save([new FolderWatch { Folder = @"C:\X", GrowthAlertBytes = 5 }]);
		var loaded = store.Load();
		Assert.AreEqual(1, loaded.Count);
		Assert.AreEqual(5, loaded[0].GrowthAlertBytes);
	}

	[TestMethod]
	public void ConvertCatalogOffersTargetsAndFreeNames()
	{
		Assert.AreEqual(ConvertKind.Image, ConvertCatalog.KindOf(".JPEG"));
		Assert.IsFalse(ConvertCatalog.TargetsFor(".jpeg").Contains("jpg"));
		Assert.IsTrue(ConvertCatalog.TargetsFor(".pdf").Contains("png"));
		Assert.AreEqual(0, ConvertCatalog.TargetsFor(".exe").Count);
		CollectionAssert.AreEquivalent(new[] { "mp3", "m4a" }, ConvertCatalog.CommonTargets([@"a.wav", @"b.mp4"]).ToArray());
		Assert.AreEqual("page-007.png", ConvertCatalog.PageFileName(7, 12, "png"));

		using var folder = new TempFolder();
		var source = folder.File("photo.jpg");
		folder.File("photo.png");
		Assert.AreEqual(Path.Combine(folder.Path, "photo (2).png"), ConvertCatalog.OutputPath(source, "png"));
	}
}
