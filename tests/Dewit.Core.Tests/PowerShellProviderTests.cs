using Dewit.Core;

namespace Dewit.Core.Tests;

public sealed class PowerShellProviderTests
{
    [Fact]
    public async Task RunAsync_ExecutesPowerShellScriptWithNamedParameters()
    {
        var temp = Directory.CreateTempSubdirectory();
        var scriptPath = Path.Combine(temp.FullName, "Write-Greeting.ps1");
        await File.WriteAllTextAsync(scriptPath, """
param(
    [string]$Name,
    [bool]$Enabled
)

if (-not $Enabled) { exit 1 }
"Hello, $Name"
""");

        try
        {
            var blueprint = new Blueprint
            {
                Name = "PowerShell Test",
                BasePath = temp.FullName,
                Tasks =
                [
                    new TaskDefinition
                    {
                        Id = "greet",
                        Action = "powershell",
                        ActionValue = "./Write-Greeting.ps1",
                        With = new Dictionary<string, object?>
                        {
                            ["Name"] = "Dewit",
                            ["Enabled"] = true
                        }
                    }
                ]
            };

            var results = await new DewitRunner().RunAsync(blueprint);

            Assert.Equal("ok", results[0].Status);
            var output = Assert.IsType<Dictionary<string, object?>>(results[0].Output);
            Assert.Contains("Hello, Dewit", Assert.IsType<string>(output["stdout"]));
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
