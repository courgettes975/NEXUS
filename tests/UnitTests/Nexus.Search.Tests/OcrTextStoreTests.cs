// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Nexus.Search.Ocr;

namespace Nexus.Search.Tests;

[TestClass]
public sealed class OcrTextStoreTests
{
	[TestMethod]
	public void StoredTextIsSearchedUntilTheFileChanges()
	{
		using var folder = new TempFolder();
		var image = folder.File("scan.png", "binary\0data");
		var store = new OcrTextStore(Path.Combine(folder.Path, "ocr"));
		store.Save(image, "Facture numero 4521\nMontant total");
		Assert.AreEqual(1, new OcrTextStore(Path.Combine(folder.Path, "ocr")).Count);

		var info = new FileInfo(image);
		var item = new IndexedItem(image, "scan.png", false, info.Length, info.LastWriteTimeUtc);
		try
		{
			ContentSearch.OcrStore = null;
			Assert.IsFalse(ContentSearch.CanSearch(item));

			ContentSearch.OcrStore = store;
			Assert.IsTrue(ContentSearch.CanSearch(item));
			Assert.IsNotNull(ContentSearch.Find(item, "numero 4521 montant"));
			Assert.IsNull(ContentSearch.Find(item, "introuvable"));

			File.WriteAllText(image, "changed content");
			File.SetLastWriteTimeUtc(image, DateTime.UtcNow.AddMinutes(5));
			info.Refresh();
			var changed = item with { Size = info.Length, ModifiedUtc = info.LastWriteTimeUtc };
			Assert.IsFalse(ContentSearch.CanSearch(changed));
			Assert.IsNull(store.TryGet(image));

			store.Remove(image);
			Assert.AreEqual(0, store.Count);
		}
		finally
		{
			ContentSearch.OcrStore = null;
		}
	}
}
