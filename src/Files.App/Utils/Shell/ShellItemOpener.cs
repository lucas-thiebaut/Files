// Copyright (c) Files Community
// Licensed under the MIT License.

using System.IO;
using Windows.Win32.UI.Shell;

namespace Files.App.Utils.Shell
{
	/// <summary>
	/// Opens many files. Those that share a folder are opened from it, which is much faster than from their full path.
	/// </summary>
	public sealed class ShellItemOpener
	{
		private readonly Dictionary<string, (bool IsChecked, ShellFolder? Folder)> itemFolders = [];

		public ShellItem OpenItem(string path)
		{
			// Alternate streams aren't items of the folder
			var name = Path.GetFileName(path);
			if (name.Length == 0 || name.Contains(':') || Path.GetDirectoryName(path) is not { Length: > 0 } folderPath)
				return new(path);

			var isListed = itemFolders.TryGetValue(folderPath, out var parent);
			if (parent.Folder is not null)
			{
				var folderItem = new ShellItem(parent.Folder, name);
				if (!folderItem.IsFolder)
					return folderItem;
			}

			// Subfolders always use their full path, since Windows opens some of them as a special location
			var item = new ShellItem(path);
			if (!isListed)
				itemFolders[folderPath] = default;
			else if (!parent.IsChecked && !item.IsFolder)
				itemFolders[folderPath] = (true, SafetyExtensions.IgnoreExceptions(() => GetFolderIfSameItem(item, name)));

			return item;
		}

		// A special folder can open its items differently, these are then always opened from their full path
		private static ShellFolder? GetFolderIfSameItem(ShellItem item, string name)
		{
			if (item.Parent is not ShellFolder folder)
				return null;

			using var folderItem = new ShellItem(folder, name);
			return folderItem.IShellItem.Compare(item.IShellItem, (uint)_SICHINTF.SICHINT_CANONICAL, out int order).Succeeded && order is 0 ? folder : null;
		}
	}
}
