using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Run from the repository root. Download only public game data. Cache in ignored bin/.
var cache = Path.Combine(AppContext.BaseDirectory, "cache");
Directory.CreateDirectory(cache);
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("TyriaCompanion-WeaponIndex/1.0");
async Task<byte[]> Fetch(string file, string url)
{
    var path = Path.Combine(cache, file);
    if (File.Exists(path)) return await File.ReadAllBytesAsync(path);
    for (var n = 0; ; n++)
    {
        try
        {
            var bytes = await http.GetByteArrayAsync(new Uri(url));
            await File.WriteAllBytesAsync(path, bytes);
            return bytes;
        }
        catch (Exception ex) when (n < 2 && ex is HttpRequestException or TaskCanceledException)
        {
            await Task.Delay((n + 1) * 1500);
        }
    }
}

var opts = new ParallelOptions { MaxDegreeOfParallelism = 6 };
const string api = "https://api.guildwars2.com/v2/";
var all = JsonSerializer.Deserialize<int[]>(await Fetch("ids.json", api + "skills"))!;
var lists = all.Chunk(175).ToArray();
var result = new JsonElement[lists.Length];
await Parallel.ForEachAsync(Enumerable.Range(0, lists.Length), opts, async (i, _) =>
{
    var batch = lists[i];
    result[i] = JsonSerializer.Deserialize<JsonElement>(await Fetch($"skills-{batch[0]}-{batch[^1]}.json",
        api + "skills?lang=en&ids=" + string.Join(',', batch)));
});
static string Field(JsonElement s, string key) => s.TryGetProperty(key, out var val) ? val.ToString() : "";
var records = result.SelectMany(a => a.EnumerateArray()).ToArray();
var kits = new Dictionary<int, string>();
foreach (var skill in records.Where(s => s.TryGetProperty("bundle_skills", out _) &&
    s.GetProperty("professions").GetArrayLength() == 1 && s.GetProperty("professions")[0].GetString() == "Engineer"))
    foreach (var id in skill.GetProperty("bundle_skills").EnumerateArray()) kits[id.GetInt32()] = Field(skill,"name");
var skills = records.Where(s =>
    Field(s,"slot").StartsWith("Weapon_", StringComparison.Ordinal) &&
    (Field(s,"weapon_type") is not ("" or "None" or "LargeBundle" or "Nothing") || kits.ContainsKey(s.GetProperty("id").GetInt32())) &&
    Field(s,"icon").StartsWith("https://render.guildwars2.com/file/", StringComparison.Ordinal)).ToArray();
Console.WriteLine($"{skills.Length} weapon skills");
// Firebrand chapters are absent from v2/skills. Public wiki icon paths from Tome_of_Justice.
var tome = new (int Id, string Path)[]
{
    (41258,"d/d3/Chapter_1-_Searing_Spell.png"), (40635,"5/53/Chapter_2-_Igniting_Burst.png"),
    (42449,"e/e7/Chapter_3-_Heated_Rebuke.png"), (40015,"c/c9/Chapter_4-_Scorched_Aftermath.png"),
    (42898,"6/6d/Epilogue-_Ashes_of_the_Just.png")
};
const string wiki = "https://wiki.guildwars2.com/images/";
var icons = skills.Select(s => Field(s,"icon")).Concat(tome.Select(t => wiki + t.Path)).Distinct().ToArray();
var patterns = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
await Parallel.ForEachAsync(icons, opts, async (uri, _) =>
{
    var bytes = await Fetch(Path.GetFileName(new Uri(uri).LocalPath), uri);
    using var stream = new MemoryStream(bytes);
    var raw = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    var bitmap = new FormatConvertedBitmap(raw, PixelFormats.Bgra32, null, 0);
    var w = bitmap.PixelWidth;
    var h = bitmap.PixelHeight;
    var pixels = new byte[4 * w * h];
    bitmap.CopyPixels(pixels, 4 * w, 0);
    var sums = new int[8 * 8 * 3];
    var counts = new int[64];
    // The 128px render files have a decorative margin around the 96px skill.
    var margin = w == 128 ? 16 : 0;
    for (var y = margin; y < h - margin; y++)
    for (var x = margin; x < w - margin; x++)
    {
        var bin = (y-margin) * 8 / (h-2*margin) * 8 + (x-margin) * 8 / (w-2*margin);
        counts[bin]++;
        for (var c = 0; c < 3; c++) sums[bin*3+c] += pixels[(y*w+x)*4+c];
    }
    patterns[uri] = Convert.ToBase64String(sums.Select((s,i) => (byte)(s/counts[i/3])).ToArray());
});
var lines = new List<string>();
foreach (var s in skills.OrderBy(s => s.GetProperty("id").GetInt32()))
foreach (var profession in s.GetProperty("professions").EnumerateArray())
{
    var type = kits.GetValueOrDefault(s.GetProperty("id").GetInt32(), Field(s,"weapon_type"));
    if (kits.ContainsKey(s.GetProperty("id").GetInt32()) && profession.GetString() != "Engineer") continue;
    var off = profession.GetString() == "Thief" ? Field(s,"dual_wield") : "";
    lines.Add(string.Join('\t', profession.ToString(), type, Field(s,"slot")[^1].ToString(),
        Field(s,"id"), patterns[Field(s,"icon")], off is "" or "None" ? "-" : off,
        Field(s,"name").Replace('\t',' ').Replace('\n',' ').Replace('\r',' ')));
}
string[] chapters = ["Chapter 1: Searing Spell", "Chapter 2: Igniting Burst", "Chapter 3: Heated Rebuke",
    "Chapter 4: Scorched Aftermath", "Epilogue: Ashes of the Just"];
for (var i = 0; i < tome.Length; i++)
    lines.Add($"Guardian\tTome of Justice\t{i + 1}\t{tome[i].Id}\t{patterns[wiki + tome[i].Path]}\t-\t{chapters[i]}");
Console.WriteLine($"{lines.Count} references from {icons.Length} icons");
await File.WriteAllLinesAsync("src/Gw2LegendaryTracker.Core/Combat/WeaponIndex.tsv", lines);
