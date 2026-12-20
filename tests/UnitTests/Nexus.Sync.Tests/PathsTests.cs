// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nexus.Sync.Paths;

namespace Nexus.Sync.Tests;

[TestClass]
public sealed class PathsTests
{
	private string _root = string.Empty;

	[TestInitialize]
	public void Setup()
	{
		_root = Path.Combine(Path.GetTempPath(), "nexus-paths-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_root);
	}

	[TestCleanup]
	public void Cleanup()
		=> Directory.Delete(_root, true);

	[TestMethod]
	public void FindsBadNamesAndProposesFixes()
	{
		var folder = Path.Combine("C:", "Docs");
		Assert.AreEqual(PathIssueKind.ReservedName, PathIssueScanner.Check(Path.Combine(folder, "con.txt"), false).Single().Kind);
		Assert.AreEqual("con_.txt", PathIssueScanner.Check(Path.Combine(folder, "con.txt"), false).Single().ProposedName);
		Assert.AreEqual("rapport", PathIssueScanner.Check(Path.Combine(folder, "rapport. "), true).First().ProposedName);
		Assert.AreEqual("a_b.txt", PathIssueScanner.ProposeName(Path.Combine(folder, "a?b.txt"), false));
		Assert.IsTrue(PathIssueScanner.Check(Path.Combine(folder, "~$doc.docx"), false).Any(issue => issue.Kind == PathIssueKind.CloudUnsupported));
		Assert.IsFalse(PathIssueScanner.Check(Path.Combine(folder, "normal.txt"), false).Any());

		var longName = new string('x', 300) + ".pdf";
		var issues = PathIssueScanner.Check(Path.Combine(folder, longName), false).ToList();
		Assert.IsTrue(issues.Any(issue => issue.Kind == PathIssueKind.NameTooLong));
		Assert.IsTrue(issues.Any(issue => issue.Kind == PathIssueKind.PathTooLong));
		var proposed = issues[0].ProposedName!;
		Assert.IsTrue(proposed.EndsWith(".pdf"));
		Assert.IsTrue(Path.Combine(folder, proposed).Length <= PathIssueScanner.DefaultMaxPath);
	}

	[TestMethod]
	public void ScansAndRenamesWithoutOverwriting()
	{
		File.WriteAllText(Path.Combine(_root, "nul.txt"), "a");
		File.WriteAllText(Path.Combine(_root, "nul_.txt"), "b");
		var issues = PathIssueScanner.Scan(_root);
		Assert.AreEqual(1, issues.Count);
		var result = PathIssueScanner.Fix(issues);
		Assert.AreEqual(1, result.Renamed);
		Assert.IsTrue(File.Exists(Path.Combine(_root, "nul_ (2).txt")));
		Assert.AreEqual(0, PathIssueScanner.Scan(_root).Count);
	}

	[TestMethod]
	public void FormatsPaths()
	{
		const string path = @"C:\Users\Richard\Mes docs\é.txt";
		Assert.AreEqual("\"" + path + "\"", PathNames.Format(path, PathFormat.Quoted, "PC"));
		Assert.AreEqual("/mnt/c/Users/Richard/Mes docs/é.txt", PathNames.Format(path, PathFormat.Wsl, "PC"));
		Assert.AreEqual("/mnt/d", PathNames.ToWsl(@"D:\"));
		Assert.AreEqual("file:///C:/Users/Richard/Mes%20docs/%C3%A9.txt", PathNames.Format(path, PathFormat.FileUrl, "PC"));
		Assert.AreEqual(@"\\PC\C$\Users\Richard\Mes docs\é.txt", PathNames.Format(path, PathFormat.Unc, "PC"));
		Assert.AreEqual(@"\\nas\partage\x", PathNames.ToUnc(@"Z:\x", "PC", drive => drive == "Z:" ? @"\\nas\partage" : null));
		Assert.AreEqual("file://nas/partage/a%20b", PathNames.ToFileUrl(@"\\nas\partage\a b"));
	}

	[TestMethod]
	public void DuplicatesAndDatedFolders()
	{
		var file = Path.Combine(_root, "rapport.docx");
		File.WriteAllText(file, "x");
		var today = new DateTime(2026, 12, 20);
		Assert.AreEqual(Path.Combine(_root, "rapport - copie.docx"), PathNames.DuplicatePath(file, DuplicateSuffix.Copy, today));
		Assert.AreEqual(Path.Combine(_root, "rapport_v2.docx"), PathNames.DuplicatePath(file, DuplicateSuffix.Version, today));
		File.WriteAllText(Path.Combine(_root, "plan_v3.dwg"), "x");
		File.WriteAllText(Path.Combine(_root, "plan_v4.dwg"), "x");
		Assert.AreEqual(Path.Combine(_root, "plan_v5.dwg"), PathNames.DuplicatePath(Path.Combine(_root, "plan_v3.dwg"), DuplicateSuffix.Version, today));
		Assert.AreEqual(Path.Combine(_root, "rapport_2026-12-20.docx"), PathNames.DuplicatePath(file, DuplicateSuffix.Date, today));

		Assert.AreEqual(Path.Combine(_root, "2026-12-20"), PathNames.DatedFolderPath(_root, today));
		Directory.CreateDirectory(Path.Combine(_root, "2026-12-20"));
		Assert.AreEqual(Path.Combine(_root, "2026-12-20 (2)"), PathNames.DatedFolderPath(_root, today));
	}
}
