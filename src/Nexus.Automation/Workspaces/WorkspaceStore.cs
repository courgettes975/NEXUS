// Copyright (c) NEXUS
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Automation.Workspaces
{
	/// <summary>A saved set of tabs.</summary>
	public sealed record Workspace
	{
		public string Name { get; init; } = string.Empty;

		/// <summary>Folder of each tab, in order.</summary>
		public List<string> Tabs { get; init; } = [];

		public DateTimeOffset SavedAt { get; init; }
	}

	/// <summary>
	/// Saves the workspaces in workspaces.json. Names are unique, case ignored.
	/// </summary>
	public sealed class WorkspaceStore(string folder)
	{
		private readonly string _path = Path.Combine(folder, "workspaces.json");

		public List<Workspace> Load()
		{
			try
			{
				if (!File.Exists(_path))
					return [];

				using var stream = File.OpenRead(_path);
				return (JsonSerializer.Deserialize(stream, WorkspaceJsonContext.Default.ListWorkspace) ?? [])
					.Where(workspace => !string.IsNullOrWhiteSpace(workspace.Name))
					.OrderBy(workspace => workspace.Name, StringComparer.CurrentCultureIgnoreCase)
					.ToList();
			}
			catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
			{
				return [];
			}
		}

		/// <summary>Adds the workspace, or replaces the one with the same name.</summary>
		public Workspace Save(string name, IEnumerable<string> tabs, DateTimeOffset now)
		{
			name = name.Trim();
			if (name.Length == 0)
				throw new ArgumentException("A workspace needs a name.", nameof(name));

			var workspace = new Workspace
			{
				Name = name,
				Tabs = tabs.Where(tab => !string.IsNullOrWhiteSpace(tab)).ToList(),
				SavedAt = now,
			};

			var all = Load();
			all.RemoveAll(item => string.Equals(item.Name, name, StringComparison.CurrentCultureIgnoreCase));
			all.Add(workspace);
			Write(all);
			return workspace;
		}

		public bool Remove(string name)
		{
			var all = Load();
			if (all.RemoveAll(item => string.Equals(item.Name, name, StringComparison.CurrentCultureIgnoreCase)) == 0)
				return false;

			Write(all);
			return true;
		}

		public Workspace? Find(string name)
			=> Load().FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.CurrentCultureIgnoreCase));

		private void Write(List<Workspace> all)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
			var temp = _path + ".tmp";
			using (var stream = File.Create(temp))
				JsonSerializer.Serialize(stream, all, WorkspaceJsonContext.Default.ListWorkspace);

			File.Move(temp, _path, true);
		}
	}

	[JsonSerializable(typeof(List<Workspace>))]
	[JsonSourceGenerationOptions(WriteIndented = true)]
	internal sealed partial class WorkspaceJsonContext : JsonSerializerContext
	{
	}
}
