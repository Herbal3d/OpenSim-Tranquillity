using System.Text;
using System.Text.Json;
using Nini.Config;

// Generates golden files describing how the legacy Nini pipeline resolves configuration.
// usage: NiniBaseline <repoRoot>
string repoRoot = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
string testsDir = Path.Combine(repoRoot, "Tests", "OpenSim.Configuration.Tests");
string appData = Path.Combine(repoRoot, "Source", "OpenSim.Server.RegionServer", "AppData");

var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

WriteParserGolden();
WriteConfigSetGolden();
return 0;

void WriteParserGolden()
{
    using JsonDocument cases = JsonDocument.Parse(File.ReadAllText(Path.Combine(testsDir, "Fixtures", "parser-cases.json")));
    var results = new List<object>();
    foreach (JsonElement c in cases.RootElement.EnumerateArray())
    {
        string name = c.GetProperty("name").GetString();
        string text = c.GetProperty("text").GetString();
        try
        {
            var source = new IniConfigSource(new StringReader(text));
            results.Add(new { name, error = false, sections = Dump(source) });
        }
        catch (Exception)
        {
            results.Add(new { name, error = true, sections = new List<object>() });
        }
    }
    File.WriteAllText(Path.Combine(testsDir, "Golden", "parser-cases.golden.json"), JsonSerializer.Serialize(results, jsonOptions));
}

void WriteConfigSetGolden()
{
    // Work in a scratch copy so that the "*.ini.example" Common files can be activated.
    string work = Path.Combine(Path.GetTempPath(), "nini-baseline-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(work);
    CopyConfigTree(appData, work);

    var sets = new Dictionary<string, object>();
    foreach (string arch in new[] { "Standalone", "StandaloneHypergrid", "Grid", "GridHypergrid" })
    {
        string archFile = Path.Combine(testsDir, "Fixtures", "Arch" + arch + ".ini");
        IConfigSource merged = LoadLegacy(work, new[] { Path.Combine(work, "RegionServerDefaults.ini"),
            Path.Combine(testsDir, "Fixtures", "Const.ini"), archFile });
        merged.ReplaceKeyValues();
        sets[arch] = Dump(merged);
    }
    File.WriteAllText(Path.Combine(testsDir, "Golden", "config-sets.golden.json"), JsonSerializer.Serialize(sets, jsonOptions));
    Directory.Delete(work, true);
}

static void CopyConfigTree(string appData, string work)
{
    File.Copy(Path.Combine(appData, "RegionServerDefaults.ini"), Path.Combine(work, "RegionServerDefaults.ini"));
    CopyDir(Path.Combine(appData, "config-include"), Path.Combine(work, "config-include"));
}

static void CopyDir(string from, string to)
{
    Directory.CreateDirectory(to);
    foreach (string f in Directory.GetFiles(from))
    {
        string name = Path.GetFileName(f);
        File.Copy(f, Path.Combine(to, name));
        if (name.EndsWith(".ini.example"))
        {
            string active = Path.Combine(to, name[..^".example".Length]);
            if (!File.Exists(active))
                File.Copy(f, active);
        }
    }
    foreach (string d in Directory.GetDirectories(from))
        CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
}

// Mirrors RegionServer/ConfigurationLoader.LoadConfigSettings (without the Environment.Exit paths).
static IConfigSource LoadLegacy(string baseDir, string[] sources0)
{
    var sources = new List<string>(sources0);
    var config = new IniConfigSource();
    for (int i = 0; i < sources.Count; i++)
    {
        config.Merge(new IniConfigSource(sources[i]));
        AddIncludes(config, sources, baseDir);
    }
    return config;
}

static void AddIncludes(IConfigSource configSource, List<string> sources, string baseDir)
{
    foreach (IConfig config in configSource.Configs)
    {
        foreach (string k in config.GetKeys())
        {
            if (!k.StartsWith("Include-"))
                continue;
            string file = config.GetString(k);
            int wildcard = file.IndexOfAny(new[] { '*', '?' });
            string without = wildcard == -1 ? file : file.Substring(0, wildcard);
            string with = wildcard == -1 ? string.Empty : file.Substring(wildcard);
            string path = Path.GetFullPath(Path.Combine(baseDir, without)) + with;
            string[] paths;
            if (wildcard == -1)
                paths = File.Exists(path) ? new[] { path } : Array.Empty<string>();
            else
            {
                string dir = Path.GetDirectoryName(path);
                paths = Directory.Exists(dir)
                    ? Directory.GetFiles(dir, Path.GetFileName(path)).OrderBy(p => p, StringComparer.Ordinal).ToArray()
                    : Array.Empty<string>();
            }
            foreach (string p in paths)
                if (!sources.Contains(p))
                    sources.Add(p);
        }
    }
}

static List<object> Dump(IConfigSource source)
{
    var sections = new List<object>();
    foreach (IConfig c in source.Configs)
    {
        var keys = new List<object>();
        foreach (string k in c.GetKeys())
            keys.Add(new { k, v = c.Get(k) });
        sections.Add(new { name = c.Name, keys });
    }
    return sections;
}
