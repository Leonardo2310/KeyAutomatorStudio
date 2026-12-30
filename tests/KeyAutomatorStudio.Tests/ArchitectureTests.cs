using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace KeyAutomatorStudio.Tests;

public class ArchitectureTests
{
    [Theory]
    [InlineData("Core", "")]
    [InlineData("Infrastructure", "Core")]
    [InlineData("UI", "Core,Infrastructure")]
    [InlineData("Tests", "Core,Infrastructure,UI")]
    public void ProjectReferencesMatchArchitecture(string project, string dependencies)
    {
        var name = $"KeyAutomatorStudio.{project}";
        var folder = project == "Tests" ? "tests" : "src";
        var path = Path.Combine(TestDirectory(), "..", "..", folder, name, $"{name}.csproj");
        var actual = XDocument.Load(path).Descendants("ProjectReference")
            .Select(element => Path.GetFileName(element.Attribute("Include")!.Value))
            .Order(StringComparer.Ordinal);
        var expected = dependencies.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(id => $"KeyAutomatorStudio.{id}.csproj");

        Assert.Equal(expected, actual);
    }

    private static string TestDirectory([CallerFilePath] string file = "") =>
        Path.GetDirectoryName(file)!;
}

