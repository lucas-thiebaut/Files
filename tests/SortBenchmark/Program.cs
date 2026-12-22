using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

internal sealed record Item(string Name, bool IsFile);

internal sealed class KeyComparer : IComparer<object?>
{
	public int Compare(object? x, object? y) => ((byte[])x!).AsSpan().SequenceCompareTo((byte[])y!);
}

internal sealed class LogicalComparer : IComparer<object?>
{
	public int Compare(object? x, object? y) => Windows.StrCmpLogicalW((string)x!, (string)y!);
}

internal static class Program
{
	private sealed record Method(string Label, Func<Item, object?> Key, IComparer<object?> Comparer);

	private static readonly string[] TestNames =
	[
		"_x", "!x", "#x", "$x", "€x", "(1)", "[x]", "+x", "=x", "~x", "→ x", "© x", "° x", "★ x", "☀ x", "❤ x", "❤️ x", "✅ x", "⭐ x",
		"1", "2", "10", "01", "1-1", "ch.1", "ch.1.5", "ch.2", "ch.10", "v1.9", "v1.9.1", "v1.10", "file2", "File10", "file 2",
		"a", "B", "z", "ecole", "École", "été", "etf", "œuf", "coop", "co-op", "ab", "a b", "a_b", "l'eau", "™ x",
		"я", "か", "カ", "가", "漢", "龠", "😀 x", "😎 x", "👍🏽 x", "🇫🇷 x", "𠀀", "𠮷", "𝐀",
	];

	[STAThread]
	private static void Main()
	{
		Console.OutputEncoding = Encoding.UTF8;
		var output = new StringBuilder();
		void Write(string line = "")
		{
			Console.WriteLine(line);
			output.AppendLine(line);
		}

		var methods = new List<Method>
		{
			new("main", item => item.Name, MainBranch.NaturalStringComparer.GetForProcessor()),
			new("This PR", item => item.Name, Files.App.Helpers.NaturalStringComparer.GetForProcessor()),
		};
		if (OperatingSystem.IsWindows())
		{
			methods.Add(new("Sort keys", item => Windows.GetSortKey(item.Name), new KeyComparer()));
			methods.Add(new("StrCmpLogicalW", item => item.Name, new LogicalComparer()));
		}

		Write($"{RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}, {CultureInfo.CurrentCulture.Name}, {Environment.ProcessorCount} threads");
#if DEBUG
		Write("WARNING: Debug build, the times are wrong. Use: dotnet run -c Release");
#endif
		Write();

		// Sorted the same way as SortingHelper.OrderFileList: folders first, then by name
		static List<Item> Sort(IEnumerable<Item> items, Method method)
			=> items.OrderBy(item => item.IsFile).ThenBy(method.Key, method.Comparer).ToList();

		int[] counts = [1_000, 10_000, 100_000];
		Write("Median of up to 15 runs, in ms (sorting only)");
		Write();
		Write($"| Method | {string.Join(" | ", counts.Select(count => $"{count:N0} items".Replace('\u202F', ' ').Replace('\u00A0', ' ')))} |");
		Write("| --- | --- | --- | --- |");
		var data = counts.Select(CreateItems).ToArray();
		foreach (var method in methods)
		{
			for (var i = 0; i < 60; i++)
				Sort(data[0], method);
			var times = data.Select(items => Measure(() => Sort(items, method)).ToString("0.0", CultureInfo.InvariantCulture));
			Write($"| {method.Label} | {string.Join(" | ", times)} |");
		}
		if (OperatingSystem.IsWindows())
		{
			Write();
			Write($"Sort keys for 100,000 names: {data[2].Sum(item => (long)Windows.GetSortKey(item.Name).Length) / 1024 / 1024.0:0.0} MB".Replace(',', '.').Replace("100.000", "100,000"));
		}

		var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
		if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop))
			desktop = Path.GetTempPath();
		var folder = Path.Combine(desktop, "Test tri Files");
		Directory.CreateDirectory(folder);
		var fileNames = TestNames.Select(name => name + ".txt").ToArray();
		foreach (var fileName in fileNames)
		{
			if (!File.Exists(Path.Combine(folder, fileName)))
				File.WriteAllText(Path.Combine(folder, fileName), string.Empty);
		}
		foreach (var name in new[] { "Dossier 1", "Dossier 2", "Dossier 10", "☀ Dossier", "😀 Dossier", "École" })
			Directory.CreateDirectory(Path.Combine(folder, name));

		Write();
		var orders = methods.ToDictionary(method => method.Label, method => Sort(fileNames.Select(name => new Item(name, true)), method).ConvertAll(item => item.Name));
		if (OperatingSystem.IsWindows())
		{
			try
			{
				var explorer = Windows.SortLikeExplorer(folder, fileNames);
				var total = explorer.Count * (explorer.Count - 1) / 2;
				Write($"Pairs in a different order than File Explorer, out of {total}");
				Write();
				Write("| Method | Different pairs | Examples (File Explorer's order) |");
				Write("| --- | --- | --- |");
				foreach (var (label, order) in orders)
				{
					var position = order.Select((name, index) => (name, index)).ToDictionary(x => x.name, x => x.index);
					var different = new List<string>();
					for (var i = 0; i < explorer.Count; i++)
						for (var j = i + 1; j < explorer.Count; j++)
							if (position[explorer[i]] > position[explorer[j]])
								different.Add($"{explorer[i][..^4]} < {explorer[j][..^4]}");
					Write($"| {label} | {different.Count} | {string.Join(", ", different.Take(8))} |");
				}
				orders["File Explorer"] = explorer;
			}
			catch (Exception ex)
			{
				Write($"Could not read File Explorer's order: {ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message}");
			}
		}

		foreach (var (label, order) in orders)
		{
			Write();
			Write($"{label}: {string.Join("  ", order.Select(name => name[..^4]))}");
		}

		var resultPath = Path.Combine(desktop, "resultats-tri.txt");
		File.WriteAllText(resultPath, output.ToString(), new UTF8Encoding(true));
		Console.WriteLine();
		Console.WriteLine($"Résultats : {resultPath}");
		Console.WriteLine($"Fichiers de test : {folder}");
		if (OperatingSystem.IsWindows())
			Process.Start("explorer.exe", $"\"{folder}\"");
	}

	private static double Measure(Action action)
	{
		var times = new List<double>();
		// Slow methods stop after 4 seconds, with at least 3 runs
		while (times.Count < 15 && (times.Count < 3 || times.Sum() < 4_000))
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
			var start = Stopwatch.GetTimestamp();
			action();
			times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
		}
		times.Sort();
		return times[times.Count / 2];
	}

	// The same names on every computer
	private static Item[] CreateItems(int count)
	{
		var random = new Random(3);
		string[] words = ["Rapport", "photo", "IMG", "Facture", "notes", "école", "Backup", "video", "Projet", "v1", "Capture d'écran", "été", "musique", "TD", "cours", "😀", "☀", "漢字"];
		string[] extensions = [".txt", ".jpg", ".pdf", ".docx", ".png"];
		string Pick(string[] values) => values[random.Next(values.Length)];
		var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		while (names.Count < count)
			names.Add($"{Pick(words)} {Pick(words)}{" _-."[random.Next(4)]}{random.Next(1, 100_000)}{Pick(extensions)}");
		var items = names.Select(name => new Item(name, random.Next(10) > 0)).ToArray();
		random.Shuffle(items);
		return items;
	}
}
