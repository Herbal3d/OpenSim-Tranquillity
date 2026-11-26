using System.Net;
using System.Text;
using OpenSim.Configuration.Legacy;
using OpenSim.Configuration.Manifest;
using OpenSim.Configuration.PostProcessing;
using OpenSim.Configuration.Providers;

namespace OpenSim.Configuration.Tests;

public class PipelineTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mec-" + Guid.NewGuid().ToString("N"));

    public PipelineTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private string Write(string name, string text)
    {
        string p = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
        return p;
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpResponseMessage> _make;
        public StubHandler(Func<HttpResponseMessage> make) => _make = make;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(_make());
    }

    private static HttpClient Stub(string body, string type) => new(new StubHandler(() =>
        new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, type) }));

    [Fact]
    public void IncludesAreLoadedOnceAndOverrideIncluder()
    {
        Write("a.ini", "[S]\nx = a\nInclude-b = \"b.ini\"\n");
        Write("b.ini", "[S]\nx = b\nInclude-a = \"a.ini\"\n");
        var o = new LegacyIniLoadOptions { BaseDirectory = _dir };
        o.IniFiles.Add(Path.Combine(_dir, "a.ini"));
        IniData d = new LegacyIniLoader(o).Load();
        Assert.Equal("b", d.Get("S", "x"));
    }

    [Fact]
    public void WildcardIncludes()
    {
        Write("main.ini", "[S]\nInclude-all = \"inc/*.ini\"\n");
        Write("inc/1.ini", "[S]\nn = 1\n");
        Write("inc/2.ini", "[S]\nn = 2\n");
        var o = new LegacyIniLoadOptions { BaseDirectory = _dir };
        o.IniFiles.Add(Path.Combine(_dir, "main.ini"));
        Assert.Equal("2", new LegacyIniLoader(o).Load().Get("S", "n"));
    }

    [Fact]
    public void IncludingFileBase()
    {
        Write("sub/main.ini", "[S]\nInclude-x = \"other.ini\"\n");
        Write("sub/other.ini", "[S]\nv = ok\n");
        var o = new LegacyIniLoadOptions { BaseDirectory = _dir, IncludeBase = IncludeBase.IncludingFile };
        o.IniFiles.Add(Path.Combine(_dir, "sub/main.ini"));
        Assert.Equal("ok", new LegacyIniLoader(o).Load().Get("S", "v"));
    }

    [Fact]
    public void ResolverNestedMissingAndCycle()
    {
        var d = new IniData();
        d.Set("C", "h", "host");
        d.Set("A", "u", "${C|h}:1");
        d.Set("A", "v", "${u}/x");
        new ReferenceResolver().Resolve(d);
        Assert.Equal("host:1/x", d.Get("A", "v"));

        var missing = new IniData();
        missing.Set("A", "u", "${Z|q}");
        var warnings = new List<string>();
        new ReferenceResolver(UnresolvedReferencePolicy.Warn, warnings.Add).Resolve(missing);
        Assert.Equal("${Z|q}", missing.Get("A", "u"));
        Assert.NotEmpty(warnings);
        Assert.ThrowsAny<Exception>(() => new ReferenceResolver(UnresolvedReferencePolicy.Throw).Resolve(missing));

        var cyc = new IniData();
        cyc.Set("A", "a", "${b}");
        cyc.Set("A", "b", "${a}");
        Assert.ThrowsAny<Exception>(() => new ReferenceResolver(UnresolvedReferencePolicy.Throw).Resolve(cyc));
    }

    [Fact]
    public void UrlJsonXmlIniAndRefusals()
    {
        var json = new UrlConfigLoader(new UrlConfigLoaderOptions(), Stub("{\"A\":{\"k\":\"v\",\"n\":{\"m\":\"1\"}}}", "application/json"))
            .Load("https://x/c.json");
        Assert.Equal("v", json.Get("A", "k"));
        Assert.Equal("1", json.Get("A", "n:m"));

        var xml = new UrlConfigLoader(new UrlConfigLoaderOptions(), Stub("<Nini><Section Name=\"A\"><Key Name=\"k\" Value=\"v\"/></Section></Nini>", "text/xml"))
            .Load("https://x/c");
        Assert.Equal("v", xml.Get("A", "k"));

        var ini = new UrlConfigLoader(new UrlConfigLoaderOptions(), Stub("[A]\nk=v\n", "text/plain")).Load("https://x/c.ini");
        Assert.Equal("v", ini.Get("A", "k"));

        Assert.Throws<UrlConfigurationException>(() => new UrlConfigLoader(new UrlConfigLoaderOptions(), Stub("[A]\nk=v\n", "text/plain")).Load("http://x/c.ini"));
        Assert.Throws<UrlConfigurationException>(() => new UrlConfigLoader(new UrlConfigLoaderOptions(), Stub("{bad", "application/json")).Load("https://x/c.json"));
        Assert.Throws<UrlConfigurationException>(() => new UrlConfigLoader(new UrlConfigLoaderOptions { MaxContentBytes = 5 }, Stub("[A]\nk=verylong\n", "text/plain")).Load("https://x/c.ini"));
    }

    [Fact]
    public void ManifestParsing()
    {
        var m = ConfigManifest.Parse("[Sources]\na = base.ini\nb = ?local.json\nc = https://h/x\n[Options]\nT.Opts = GridService\n", Path.Combine(_dir, "m.ini"));
        Assert.Equal(3, m.Sources.Count);
        Assert.Equal(ManifestSourceKind.Json, m.Sources[1].Kind);
        Assert.True(m.Sources[1].Optional);
        Assert.Equal(ManifestSourceKind.Url, m.Sources[2].Kind);
        Assert.Equal("GridService", m.Options[0].Section);
    }

    [Fact]
    public void BuilderPrecedenceAndFacade()
    {
        Write("base.ini", "[S]\nx = file\ny = file\nz = ${x}\n");
        Write("over.json", "{\"S\":{\"y\":\"json\"}}");
        Write("m.ini", "[Sources]\na = base.ini\nb = over.json\nc = ?missing.ini\n");

        var env = new Dictionary<string, string?> { ["OPENSIM_S__y"] = "env", ["OPENSIM_S__w"] = "env" };
        OpenSimConfiguration cfg = new OpenSimConfigurationBuilder()
            .AddManifest(Path.Combine(_dir, "m.ini"))
            .AddEnvironmentVariables(environment: env)
            .AddCommandLine(new[] { "--S:w=cli" })
            .Build();

        Assert.Equal("file", cfg.Root["S:x"]);
        Assert.Equal("env", cfg.Root["S:y"]);
        Assert.Equal("cli", cfg.Root["s:w"]);
        Assert.Equal("file", cfg.Data.Get("S", "z"));

        var a = cfg.ToConfigSource();
        a.Configs["S"].Set("x", "changed");
        Assert.Equal("file", cfg.ToConfigSource().Configs["S"].Get("x"));
    }

    [Fact]
    public void MissingRequiredManifestSourceThrows()
    {
        Write("m.ini", "[Sources]\na = nope.ini\n");
        Assert.Throws<FileNotFoundException>(() => new OpenSimConfigurationBuilder().AddManifest(Path.Combine(_dir, "m.ini")).Build());
    }
}
