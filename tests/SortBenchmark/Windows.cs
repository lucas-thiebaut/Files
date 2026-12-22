using System.Runtime.InteropServices;

internal static partial class Windows
{
	private const uint LCMAP_SORTKEY = 0x400, NORM_IGNORECASE = 0x1, SORT_DIGITSASNUMBERS = 0x8;

	[LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
	private static unsafe partial int LCMapStringEx(string? locale, uint flags, char* source, int sourceLength, byte* destination, int destinationLength, nint version, nint reserved, nint handle);

	[LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
	internal static partial int StrCmpLogicalW(string x, string y);

	[LibraryImport("shell32.dll")]
	private static partial int SHGetDesktopFolder(out nint folder);

	// Null is the user's default locale
	internal static unsafe byte[] GetSortKey(string name)
	{
		if (name.Length == 0)
			return [];
		const uint flags = LCMAP_SORTKEY | NORM_IGNORECASE | SORT_DIGITSASNUMBERS;
		byte* buffer = stackalloc byte[1024];
		fixed (char* source = name)
		{
			var length = LCMapStringEx(null, flags, source, name.Length, buffer, 1024, 0, 0, 0);
			if (length > 0)
				return new ReadOnlySpan<byte>(buffer, length).ToArray();

			length = LCMapStringEx(null, flags, source, name.Length, null, 0, 0, 0, 0);
			var key = new byte[length];
			fixed (byte* destination = key)
				LCMapStringEx(null, flags, source, name.Length, destination, length, 0, 0, 0);
			return key;
		}
	}

	// Asks the shell folder itself, which is what File Explorer sorts with
	internal static List<string> SortLikeExplorer(string folderPath, IEnumerable<string> names)
	{
		Marshal.ThrowExceptionForHR(SHGetDesktopFolder(out var desktopPointer));
		var desktop = (IShellFolder)Marshal.GetObjectForIUnknown(desktopPointer);
		Marshal.ThrowExceptionForHR(desktop.ParseDisplayName(0, 0, folderPath, 0, out var folderId, 0));
		var iid = typeof(IShellFolder).GUID;
		Marshal.ThrowExceptionForHR(desktop.BindToObject(folderId, 0, ref iid, out var folderPointer));
		var folder = (IShellFolder)Marshal.GetObjectForIUnknown(folderPointer);

		var items = new List<(string Name, nint Id)>();
		foreach (var name in names)
		{
			Marshal.ThrowExceptionForHR(folder.ParseDisplayName(0, 0, name, 0, out var id, 0));
			items.Add((name, id));
		}
		items.Sort((x, y) => (short)(folder.CompareIDs(0, x.Id, y.Id) & 0xFFFF));
		foreach (var item in items)
			Marshal.FreeCoTaskMem(item.Id);
		Marshal.FreeCoTaskMem(folderId);
		return items.ConvertAll(item => item.Name);
	}

	[ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IShellFolder
	{
		[PreserveSig] int ParseDisplayName(nint window, nint context, [MarshalAs(UnmanagedType.LPWStr)] string name, nint eaten, out nint id, nint attributes);
		[PreserveSig] int EnumObjects(nint window, int flags, out nint list);
		[PreserveSig] int BindToObject(nint id, nint context, ref Guid iid, out nint result);
		[PreserveSig] int BindToStorage(nint id, nint context, ref Guid iid, out nint result);
		[PreserveSig] int CompareIDs(nint column, nint x, nint y);
	}
}
