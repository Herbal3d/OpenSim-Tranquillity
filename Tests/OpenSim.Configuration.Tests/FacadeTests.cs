using Nini.Config;

namespace OpenSim.Configuration.Tests;

public class FacadeTests
{
    private static IConfigSource Load(string text) => new IniConfigSource(new StringReader(text));

    [Fact]
    public void GettersAndDefaults()
    {
        IConfig c = Load("[A]\ns = hello\ni = 42\nb = true\nf = 1.5\nl = 9999999999\n").Configs["A"];
        Assert.Equal("hello", c.Get("s"));
        Assert.Null(c.Get("missing"));
        Assert.Equal("d", c.Get("missing", "d"));
        Assert.Equal(42, c.GetInt("i"));
        Assert.Equal(7, c.GetInt("missing", 7));
        Assert.True(c.GetBoolean("b"));
        Assert.Equal(1.5f, c.GetFloat("f"));
        Assert.Equal(9999999999L, c.GetLong("l"));
        Assert.Equal(new[] { "s", "i", "b", "f", "l" }, c.GetKeys());
    }

    [Fact]
    public void MissingNumericWithoutDefaultThrows()
    {
        IConfig c = Load("[A]\nbad = x\n").Configs["A"];
        Assert.Throws<ArgumentException>(() => c.GetInt("nope"));
        Assert.Throws<FormatException>(() => c.GetInt("bad"));
        Assert.Throws<FormatException>(() => c.GetInt("bad", 5));
    }

    [Fact]
    public void BooleanAliases()
    {
        IConfigSource s = Load("[A]\nb = on\n");
        Assert.Throws<ArgumentException>(() => s.Configs["A"].GetBoolean("b"));
        s.Alias.AddAlias("on", true);
        Assert.True(s.Configs["A"].GetBoolean("b"));
    }

    [Fact]
    public void CaseInsensitiveByDefault()
    {
        IConfigSource s = Load("[A]\nKey = v\n");
        Assert.NotNull(s.Configs["a"]);
        Assert.Equal("v", s.Configs["A"].Get("key"));
    }

    [Fact]
    public void LegacyCaseSensitivityAvailable()
    {
        var s = new IniConfigSource { CaseSensitive = true };
        s.AddConfig("A").Set("Key", "v");
        Assert.Null(s.Configs["a"]);
        Assert.Null(s.Configs["A"].Get("key"));
    }

    [Fact]
    public void SetRemoveAndEvents()
    {
        IConfigSource s = Load("[A]\nk = v\n");
        IConfig c = s.Configs["A"];
        string? set = null, removed = null;
        c.KeySet += (_, e) => set = e.KeyName;
        c.KeyRemoved += (_, e) => removed = e.KeyName;
        c.Set("n", 5);
        c.Remove("k");
        c.Remove("nothing");
        Assert.Equal("5", c.Get("n"));
        Assert.Equal("n", set);
        Assert.Equal("k", removed);
        Assert.Throws<ArgumentNullException>(() => c.Set("x", null!));
    }

    [Fact]
    public void AddConfigDuplicateThrows()
    {
        IConfigSource s = Load("[A]\nk=v\n");
        Assert.Throws<ArgumentException>(() => s.AddConfig("A"));
        Assert.NotNull(s.AddConfig("B"));
        Assert.Equal(2, s.Configs.Count);
        Assert.Null(s.Configs["zzz"]);
    }

    [Fact]
    public void MergeOverridesAndAppends()
    {
        IConfigSource a = Load("[A]\nk=1\nj=2\n");
        a.Merge(Load("[A]\nk=9\n[B]\nx=y\n"));
        Assert.Equal("9", a.Configs["A"].Get("k"));
        Assert.Equal("2", a.Configs["A"].Get("j"));
        Assert.Equal("y", a.Configs["B"].Get("x"));
        Assert.Throws<ArgumentException>(() => a.Merge(a));
    }

    [Fact]
    public void ExpansionSemantics()
    {
        IConfigSource s = Load("[Const]\nHost = h\n[A]\nu = http://${Const|Host}:80\nv = ${u}/x\n");
        Assert.Equal("http://h:80/x", s.Configs["A"].GetExpanded("v"));
        Assert.Equal("http://${Const|Host}:80", s.Configs["A"].Get("u"));
        s.ReplaceKeyValues();
        Assert.Equal("http://h:80", s.Configs["A"].Get("u"));

        IConfigSource bad = Load("[A]\nu = ${Nope|x}\n");
        Assert.Throws<Exception>(() => { try { bad.ExpandKeyValues(); } catch (Exception e) { throw new Exception(e.Message); } });
    }

    [Fact]
    public void IniSaveLoadRoundTrip()
    {
        string path = Path.GetTempFileName();
        try
        {
            IConfigSource s = Load("[A]\nk = v\n[B]\nx = 1\n");
            ((IniConfigSource)s).Save(path);
            var again = new IniConfigSource(path);
            Assert.Equal("v", again.Configs["A"].Get("k"));
            again.Configs["A"].Set("k", "w");
            again.Save();
            Assert.Equal("w", new IniConfigSource(path).Configs["A"].Get("k"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void XmlRoundTrip()
    {
        var x = new XmlConfigSource();
        x.AddConfig("A").Set("k", "v&<");
        var text = x.ToString();
        using var r = System.Xml.XmlReader.Create(new StringReader(text));
        Assert.Equal("v&<", new XmlConfigSource(r).Configs["A"].Get("k"));
    }

    [Fact]
    public void SaveWithoutPathThrows()
    {
        Assert.Throws<ArgumentException>(() => Load("[A]\nk=v\n").Save());
    }
}
