using Dewit.Core;

namespace Dewit.Core.Tests;

public sealed class BlueprintLoaderTests
{
    [Fact]
    public void Load_PreservesTemplatesAndParsesShorthandActions()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, """
name: Test Blueprint
vars:
  who: world
tasks:
  - id: hello
    log: "Hello {{ who }}"
  - id: wait
    delay: 1ms
    dependsOn: hello
  - id: script
    powershell: ./script.ps1
    showOutput: true
""");

        try
        {
            var blueprint = new BlueprintLoader().Load(path);

            Assert.Equal("Test Blueprint", blueprint.Name);
            Assert.Equal(3, blueprint.Tasks.Count);
            Assert.Equal("log", blueprint.Tasks[0].Action);
            Assert.Equal("Hello {{ who }}", blueprint.Tasks[0].ActionValue);
            Assert.Equal(["hello"], blueprint.Tasks[1].DependsOn);
            Assert.True(blueprint.Tasks[2].ShowOutput);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
