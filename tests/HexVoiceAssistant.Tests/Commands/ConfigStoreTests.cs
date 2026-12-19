using System.Text.Json;
using HexVoiceAssistant;
using Xunit;

namespace HexVoiceAssistant.Tests;

public class ConfigStoreTests
{
    [Theory]
    [InlineData("{ not valid json")]
    [InlineData("{\"applications\": {\"Notepad\": \"notepad\"}")]
    [InlineData("[1, 2, 3]")]
    [InlineData("\"just a string\"")]
    [InlineData("{\"applications\": 42}")]
    public void ParseCatalog_MalformedJson_ThrowsInvalidDataException(string json)
    {
        Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog(json));
    }

    [Fact]
    public void ParseCatalog_MalformedJson_WrapsJsonException()
    {
        var ex = Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog("{ broken"));
        Assert.True(ex.Message.Contains("Invalid JSON", StringComparison.OrdinalIgnoreCase), ex.Message);
        Assert.IsType<JsonException>(ex.InnerException);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("")]
    [InlineData("   ")]
    public void ParseCatalog_NullOrEmptyInput_ThrowsInvalidDataException(string json)
    {
        Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog(json));
    }

    [Fact]
    public void ParseCatalog_NullJson_ReportsEmptyConfiguration()
    {
        var ex = Assert.Throws<InvalidDataException>(() => ConfigStore.ParseCatalog("null"));
        Assert.True(ex.Message.Contains("empty", StringComparison.OrdinalIgnoreCase), ex.Message);
    }

    [Fact]
    public void ParseCatalog_AllowsCommentsTrailingCommasAndCaseInsensitivePropertyNames()
    {
        var json = """
        {
          // Friendly aliases can be listed alongside the launch targets.
          "Applications": {
            "Notepad": "notepad",
          },
          "Aliases": {
            "Notepad": ["note pad",],
          },
          "Processes": {
            "Notepad": ["notepad",],
          },
        }
        """;
        var catalog = ConfigStore.ParseCatalog(json);
        var entry = Assert.Single(catalog.Entries);
        Assert.Equal("Notepad", entry.Name);
        Assert.Equal("notepad", entry.Target);
        Assert.Equal(new[] { "note pad" }, entry.Aliases);
        Assert.Equal(new[] { "notepad" }, entry.ProcessNames);
        Assert.Equal("Notepad", catalog.Resolve("note pad")?.Name);
    }

    [Fact]
    public void LoadEmbeddedCatalog_LoadsShippedDefaultConfiguration()
    {
        var catalog = ConfigStore.LoadEmbeddedCatalog();
        Assert.Equal(9, catalog.Entries.Count);
        var names = catalog.Entries.Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var expected in new[] { "Discord", "Steam", "Chrome", "Edge", "Notepad", "Calculator", "VS Code", "Task Manager", "OP Auto Clicker" })
        {
            Assert.Contains(expected, names);
        }

        Assert.Equal("Chrome", catalog.Resolve("google chrome")?.Name);
        Assert.Equal("VS Code", catalog.Resolve("vs code")?.Name);
        Assert.Equal("OP Auto Clicker", catalog.Resolve("op auto clicker")?.Name);
    }

    [Fact]
    public void GetEmbeddedJson_ContainsTheApplicationsCatalog()
    {
        var json = ConfigStore.GetEmbeddedJson();
        Assert.False(string.IsNullOrWhiteSpace(json));
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.TryGetProperty("applications", out var applications));
        Assert.Equal(9, applications.EnumerateObject().Count());
        Assert.True(document.RootElement.TryGetProperty("aliases", out _));
        Assert.True(document.RootElement.TryGetProperty("processes", out _));

        var fromJson = ConfigStore.ParseCatalog(json);
        Assert.Equal(
            ConfigStore.LoadEmbeddedCatalog().Entries.Select(e => e.Name),
            fromJson.Entries.Select(e => e.Name));
    }
}
