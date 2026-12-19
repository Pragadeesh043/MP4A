using System.Diagnostics;
using Soundroom;

internal static class CatalogLoadChecks
{
    public static async Task RunAsync(string root)
    {
        foreach (int scale in new[] { 1, 3, 10 })
        {
            string profile = Path.Combine(root, $"catalog-{scale}x");
            var library = new Library(profile);
            int count = 1000 * scale;
            Track Fixture(int index) => new(Path.Combine(profile, $"fixture-{index:D5}.wav"),
                index % 2 == 0 ? $"needle {index}" : $"fixture {index}",
                "Synthetic Artist", $"Synthetic Album {index / 10}", "PCM", 48000, 2, "stereo", 16, 0, 30, []);
            library.SaveBatch(Enumerable.Range(0, count).Select(Fixture).ToArray());
            var query = new LibraryQuery("needle", new());
            var writer = Task.Run(() =>
            {
                for (int offset = 0; offset < count; offset += 100)
                    library.SaveBatch(Enumerable.Range(offset, 100).Select(Fixture).ToArray());
            });
            var elapsed = new double[60];
            for (int i = 0; i < elapsed.Length; i++)
            {
                long start = Stopwatch.GetTimestamp();
                LibraryPage page = library.Page(query, i % 4 * 25, 25);
                elapsed[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if (page.Total != count / 2 || page.Tracks.Length != 25 ||
                    page.Tracks.Any(track => !track.Title.StartsWith("needle ", StringComparison.Ordinal)))
                    throw new InvalidOperationException($"Catalog returned inconsistent results at {scale}x load.");
            }
            await writer;
            Array.Sort(elapsed);
            Console.WriteLine($"Catalog {scale}x ({count} tracks): p95 {elapsed[56]:F2} ms, max {elapsed[^1]:F2} ms, 60 correct pages.");
        }
    }
}
