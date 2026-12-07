using System.Text.Json;
using Perlica.Core;

namespace Perlica.Core.Tests;

public class CoverFinderTests
{
    [Theory]
    [InlineData(@"D:\Games\Starfall Odyssey\Binaries\Win64\Starfall-Win64-Shipping.exe", "Starfall Odyssey")]
    [InlineData(@"D:\Games\HollowCrown\Hollow.exe", "Hollow Crown")]
    [InlineData(@"D:\Iron_Meridian\bin\x64\game.exe", "Iron Meridian")]
    public void Guesses_a_searchable_title(string exe, string expected) =>
        Assert.Equal(expected, CoverFinder.GuessTitle(exe));

    [Fact]
    public void Picks_exact_name_over_first_hit()
    {
        using var doc = JsonDocument.Parse("""{"total":2,"items":[{"id":10,"name":"Hollow Crown: Deluxe Soundtrack"},{"id":20,"name":"Hollow Crown"}]}""");
        Assert.Equal("20", CoverFinder.PickBest(doc.RootElement, "Hollow Crown"));
        using var soundtrackOnly = JsonDocument.Parse("""{"total":1,"items":[{"id":10,"name":"Hollow Crown Soundtrack"}]}""");
        Assert.Null(CoverFinder.PickBest(soundtrackOnly.RootElement, "Hollow Crown"));
        using var exact = JsonDocument.Parse("""{"total":2,"items":[{"id":10,"name":"Something Else"},{"id":20,"name":"Hollow Crown"}]}""");
        Assert.Equal("20", CoverFinder.PickBest(exact.RootElement, "hollow crown"));
    }

    [Fact]
    public void Ignores_unrelated_results()
    {
        using var doc = JsonDocument.Parse("""{"total":2,"items":[{"id":1,"name":"Alpha"},{"id":2,"name":"Beta"}]}""");
        Assert.Null(CoverFinder.PickBest(doc.RootElement, "Gamma"));
    }

    [Fact]
    public void Every_proxy_name_has_guidance() =>
        Assert.All(ProxyNames.All, n => Assert.NotEmpty(ProxyNames.Describe(n).When));
}
