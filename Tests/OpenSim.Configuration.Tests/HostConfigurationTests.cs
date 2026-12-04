namespace OpenSim.Configuration.Tests;

public class HostConfigurationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mec-host-" + Guid.NewGuid().ToString("N"));

    public HostConfigurationTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private void Write(string name, string text)
    {
        string p = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, text);
    }

    private HostConfigurationOptions Options() => new() { BaseDirectory = _dir, EnvironmentPrefix = null };

    [Fact]
    public void Build_MasterThenDefaultIniThenDirectoryThenOverrides_LaterWins()
    {
        Write("master.ini", "[S]\na = master\nb = master\nc = master\nd = master\n");
        Write("OpenSim.ini", "[S]\nb = ini\nc = ini\nd = ini\n");
        Write("config/x.ini", "[S]\nc = dir\nd = dir\n");
        var o = Options();
        o.Master = "master.ini";
        o.DefaultIniFile = "OpenSim.ini";
        o.IniDirectory = "config";
        o.Overrides["S:d"] = "cli";

        var cfg = HostConfiguration.Build(o);

        Assert.Equal("master", cfg.Root["S:a"]);
        Assert.Equal("ini", cfg.Root["S:b"]);
        Assert.Equal("dir", cfg.Root["S:c"]);
        Assert.Equal("cli", cfg.Root["S:d"]);
        Assert.Equal("cli", cfg.ToConfigSource().Configs["S"].GetString("d"));
    }

    [Fact]
    public void Build_RequiredMasterMissing_Throws()
    {
        var o = Options();
        o.Master = "missing.ini";
        o.MasterOptional = false;

        Assert.Throws<FileNotFoundException>(() => HostConfiguration.Build(o));
    }

    [Fact]
    public void Build_OptionalMasterMissing_YieldsEmptyConfiguration()
    {
        var o = Options();
        o.Master = "missing.ini";

        var cfg = HostConfiguration.Build(o);

        Assert.Empty(cfg.Data.Sections);
    }

    [Fact]
    public void Build_NoSourcesNotAllowed_Throws()
    {
        var o = Options();
        o.AllowNoSources = false;

        Assert.Throws<InvalidOperationException>(() => HostConfiguration.Build(o));
    }

    [Fact]
    public void Build_NoneMaster_IsIgnored()
    {
        Write("OpenSim.ini", "[S]\na = 1\n");
        var o = Options();
        o.Master = "none";
        o.MasterOptional = false;
        o.DefaultIniFile = "OpenSim.ini";

        Assert.Equal("1", HostConfiguration.Build(o).Root["S:a"]);
    }

    [Fact]
    public void Build_IncludesEnvironmentSectionAndReferences_AreResolved()
    {
        Environment.SetEnvironmentVariable("MEC_TEST_VALUE", "from-env");
        Write("a.ini", "[Environment]\nMEC_TEST_VALUE =\n[S]\nv = ${Environment|MEC_TEST_VALUE}\nInclude-b = \"b.ini\"\n");
        Write("b.ini", "[S]\ninc = yes\n");
        var o = Options();
        o.IniFiles.Add("a.ini");

        var cfg = HostConfiguration.Build(o);

        Assert.Equal("from-env", cfg.Root["S:v"]);
        Assert.Equal("yes", cfg.Root["S:inc"]);
    }

    [Fact]
    public void Build_EnsureSections_CreatesEmptySections()
    {
        var o = Options();
        o.EnsureSections.Add("Network");

        Assert.NotNull(HostConfiguration.Build(o).ToConfigSource().Configs["Network"]);
    }

    [Fact]
    public void Build_Manifest_ReplacesLegacyIniOptions()
    {
        Write("m.ini", "[Sources]\nOne = one.ini\n");
        Write("one.ini", "[S]\na = manifest\n");
        Write("OpenSim.ini", "[S]\na = legacy\n");
        var o = Options();
        o.Manifest = Path.Combine(_dir, "m.ini");
        o.DefaultIniFile = "OpenSim.ini";

        Assert.Equal("manifest", HostConfiguration.Build(o).Root["S:a"]);
    }
}
