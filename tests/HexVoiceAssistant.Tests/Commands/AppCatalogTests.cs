using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class AppCatalogTests
{
    private static readonly AppCatalog Embedded = TestSupport.Catalog;

    private static string CatalogJson(string appName, string target) =>
        JsonSerializer.Serialize(new { applications = new Dictionary<string, string> { [appName] = target } });

    [Fact]
    public void EmbeddedCatalog_ContainsAllNineDefaultApplications()
    {
        var names = Embedded.Entries.Select(e => e.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(
            new[] { "Calculator", "Chrome", "Discord", "Edge", "Notepad", "OP Auto Clicker", "Steam", "Task Manager", "VS Code" },
            names);
        Assert.Equal(9, Embedded.Entries.Count);
    }

    [Theory]
    [InlineData("Discord", "discord")]
    [InlineData("Steam", "steam")]
    [InlineData("Chrome", "chrome")]
    [InlineData("Edge", "msedge")]
    [InlineData("Notepad", "notepad")]
    [InlineData("Calculator", "calc")]
    [InlineData("VS Code", "code")]
    [InlineData("Task Manager", "taskmgr")]
    [InlineData("OP Auto Clicker", "op auto clicker")]
    public void EmbeddedCatalog_MapsEachApplicationToItsLaunchTarget(string name, string expectedTarget)
    {
        var entry = Embedded.Entries.Single(e => e.Name == name);
        Assert.Equal(expectedTarget, entry.Target);
    }

    [Theory]
    [InlineData("Discord", "Discord")]
    [InlineData("Steam", "steam")]
    [InlineData("Chrome", "chrome")]
    [InlineData("Edge", "msedge")]
    [InlineData("Notepad", "notepad")]
    [InlineData("Calculator", "CalculatorApp")]
    [InlineData("Calculator", "Calculator")]
    [InlineData("VS Code", "Code")]
    [InlineData("Task Manager", "Taskmgr")]
    [InlineData("OP Auto Clicker", "OP Auto Clicker")]
    [InlineData("OP Auto Clicker", "AutoClicker")]
    public void EmbeddedCatalog_ProvidesProcessNamesForEachApplication(string name, string expectedProcess)
    {
        var entry = Embedded.Entries.Single(e => e.Name == name);
        Assert.Contains(expectedProcess, entry.ProcessNames);
    }

    [Theory]
    [InlineData("google chrome", "Chrome")]
    [InlineData("GOOGLE CHROME", "Chrome")]
    [InlineData("Google-Chrome!", "Chrome")]
    [InlineData("chrome browser", "Chrome")]
    [InlineData("microsoft edge", "Edge")]
    [InlineData("edge browser", "Edge")]
    [InlineData("visual studio code", "VS Code")]
    [InlineData("vscode", "VS Code")]
    [InlineData("code", "VS Code")]
    [InlineData("taskmanager", "Task Manager")]
    [InlineData("op autoclicker", "OP Auto Clicker")]
    [InlineData("auto clicker", "OP Auto Clicker")]
    [InlineData("discord", "Discord")]
    public void EmbeddedCatalog_ResolvesAliases(string requested, string expectedName)
    {
        var entry = Embedded.Resolve(requested);
        Assert.NotNull(entry);
        Assert.Equal(expectedName, entry!.Name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("spotify")]
    [InlineData("unknown app")]
    [InlineData("the app")]
    [InlineData("please")]
    [InlineData("not a real application")]
    [InlineData("open")]
    [InlineData("close")]
    public void Resolve_UnknownOrEmptyRequests_ReturnNull(string? requested)
    {
        Assert.Null(Embedded.Resolve(requested));
    }

    [Theory]
    [InlineData("op clicker", "OP Auto Clicker")]
    [InlineData("op auto", "OP Auto Clicker")]
    [InlineData("the op auto clicker app", "OP Auto Clicker")]
    [InlineData("visual studio", "VS Code")]
    [InlineData("code app", "VS Code")]
    [InlineData("google chrome browser", "Chrome")]
    [InlineData("microsoft edge browser", "Edge")]
    public void Resolve_FuzzyVariantsAtOrAboveThreshold_Match(string requested, string expectedName)
    {
        var entry = Embedded.Resolve(requested);
        Assert.NotNull(entry);
        Assert.Equal(expectedName, entry!.Name);
    }

    [Theory]
    [InlineData("op")]
    [InlineData("auto")]
    [InlineData("clicker")]
    [InlineData("google")]
    [InlineData("visual")]
    [InlineData("vs")]
    [InlineData("microsoft")]
    [InlineData("chrome edge")]
    [InlineData("chrome and steam")]
    [InlineData("code editor")]
    public void Resolve_FuzzyVariantsBelowThreshold_ReturnNull(string requested)
    {
        Assert.Null(Embedded.Resolve(requested));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"applications\":{}}")]
    [InlineData("{\"applications\":{},\"aliases\":{},\"processes\":{}}")]
    [InlineData("{\"aliases\":{\"Chrome\":[\"google chrome\"]}}")]
    public void ParseCatalog_WithNoApplications_ThrowsInvalidDataException(string json)
    {
        var ex = Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog(json));
        Assert.True(ex.Message.Contains("empty", StringComparison.OrdinalIgnoreCase), ex.Message);
    }

    [Fact]
    public void ParseCatalog_WithNullApplicationsSection_ThrowsInvalidDataException()
    {
        var ex = Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog("{\"applications\":null}"));
        Assert.True(ex.Message.Contains("missing", StringComparison.OrdinalIgnoreCase), ex.Message);
    }

    [Fact]
    public void Constructor_WithEmptyConfig_ThrowsInvalidDataException()
    {
        Assert.Throws<InvalidDataException>(() => new AppCatalog(new AppConfig()));
    }

    [Fact]
    public void Constructor_WithNullApplications_ThrowsInvalidDataException()
    {
        var config = new AppConfig { Applications = null! };
        var ex = Assert.Throws<InvalidDataException>(() => new AppCatalog(config));
        Assert.True(ex.Message.Contains("missing", StringComparison.OrdinalIgnoreCase), ex.Message);
    }

    [Fact]
    public void ParseCatalog_WithWhitespaceApplicationName_ThrowsInvalidDataException()
    {
        var ex = Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog(CatalogJson("   ", "notepad")));
        Assert.True(ex.Message.Contains("empty name", StringComparison.OrdinalIgnoreCase), ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ParseCatalog_WithMissingApplicationTarget_ThrowsInvalidDataException(string target)
    {
        var ex = Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog(CatalogJson("Notepad", target)));
        Assert.True(ex.Message.Contains("no target", StringComparison.OrdinalIgnoreCase), ex.Message);
    }

    [Theory]
    [InlineData("script.ps1")]
    [InlineData("script.bat")]
    [InlineData("script.cmd")]
    [InlineData("C:\\tools\\script.ps1")]
    [InlineData("C:/tools/script.bat")]
    [InlineData("C:\\tools\\SCRIPT.PS1")]
    [InlineData("C:\\tools\\Run.Bat")]
    [InlineData("C:\\tools\\launch.CMD")]
    public void ParseCatalog_ScriptTargets_AreRejected(string target)
    {
        var ex = Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog(CatalogJson("BadApp", target)));
        Assert.True(ex.Message.Contains("script", StringComparison.OrdinalIgnoreCase), ex.Message);
    }

    [Theory]
    [InlineData("C:\\Program Files\\App\\app.exe")]
    [InlineData("C:\\Program Files\\App\\shortcut.lnk")]
    [InlineData("notepad")]
    [InlineData("https://example.com")]
    [InlineData("http://localhost:8080/")]
    [InlineData("HTTPS://example.com")]
    [InlineData("shell:AppsFolder\\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App")]
    [InlineData("ms-settings:display")]
    [InlineData("MS-SETTINGS:display")]
    public void ParseCatalog_AllowsExecutablesShortcutsAndShellTargets(string target)
    {
        var catalog = ConfigStore.ParseCatalog(CatalogJson("GoodApp", target));
        var entry = Assert.Single(catalog.Entries);
        Assert.Equal("GoodApp", entry.Name);
        Assert.Equal(target, entry.Target);
        Assert.Empty(entry.Aliases);
        Assert.Empty(entry.ProcessNames);
    }

    [Fact]
    public void ParseCatalog_TrimsNamesTargetsAliasesAndProcesses()
    {
        var json = """
        {
          "applications": { "  Notepad  ": "  notepad  " },
          "aliases": { "  Notepad  ": ["  note pad  ", "", "   "] },
          "processes": { "  Notepad  ": ["  notepad  ", "", "   "] }
        }
        """;
        var catalog = ConfigStore.ParseCatalog(json);
        var entry = Assert.Single(catalog.Entries);
        Assert.Equal("Notepad", entry.Name);
        Assert.Equal("notepad", entry.Target);
        Assert.Equal(new[] { "note pad" }, entry.Aliases);
        Assert.Equal(new[] { "notepad" }, entry.ProcessNames);
    }
}
