# Dewit

Dewit is a Windows-first runbook orchestrator for composing reusable automation tasks into YAML-defined execution plans.

PowerShell is intended to be a first-class provider, but Dewit also includes built-in task types for common orchestration work.

## Current MVP

Supported commands:

```powershell
dotnet run --project .\src\Dewit.Cli\Dewit.Cli.csproj -- validate .\examples\apitest.yml
dotnet run --project .\src\Dewit.Cli\Dewit.Cli.csproj -- plan .\examples\apitest.yml
dotnet run --project .\src\Dewit.Cli\Dewit.Cli.csproj -- run .\examples\apitest.yml
```

Supported task actions:

```yaml
tasks:
  - id: sayHello
    log: "Hello {{ target }}"

  - id: pause
    delay: 1s

  - id: runShell
    shell: "echo shell task"

  - id: runProcess
    process: dotnet
    args: ["--info"]

  - id: runPowerShell
    powershell: ./tasks/Write-Greeting.ps1
    with:
      Name: "{{ target }}"
      Enabled: true

  - id: callApi
    rest:
      method: GET
      url: "https://example.com/api/health"
      headers:
        Accept: application/json
```

## Blueprint Example

```yaml
name: API Test

vars:
  target: world

tasks:
  - id: start
    log: "Starting Dewit run for {{ target }}"

  - id: pause
    delay: 1s
    dependsOn: start

  - id: dotnetInfo
    process: dotnet
    args: ["--info"]
    dependsOn: pause

  - id: shellEcho
    shell: "echo Dewit shell task complete"
    dependsOn: dotnetInfo
```

## Passing Task Output

Later tasks can reference previous task results with `tasks.<taskId>`.

```yaml
tasks:
  - id: getMessage
    shell: "echo hello-from-shell"

  - id: printMessage
    log: "Previous task returned: {{ tasks.getMessage.stdout }}"
    dependsOn: getMessage
```

Available fields currently include:

- `tasks.<taskId>.status`
- `tasks.<taskId>.changed`
- `tasks.<taskId>.message`
- `tasks.<taskId>.stdout`
- `tasks.<taskId>.stderr`
- `tasks.<taskId>.exitCode`
- `tasks.<taskId>.statusCode`
- `tasks.<taskId>.body`

## Direction

Near-term providers and features:

- SecretManagement-backed secret references
- JSON run logs
- richer result contracts and conditions

## PowerShell Provider

PowerShell tasks run through `pwsh -NoProfile -Command` and resolve relative script paths from the blueprint file location.

```yaml
tasks:
  - id: greet
    powershell: ./tasks/Write-Greeting.ps1
    with:
      Name: Dewit
      Enabled: true
```

## REST Provider

REST tasks support `method`, `url`, `headers`, `body`, and `form`.

```yaml
tasks:
  - id: getUuid
    rest:
      method: GET
      url: "https://httpbin.org/uuid"
      headers:
        Accept: application/json

  - id: printResponse
    log: "REST response body: {{ tasks.getUuid.body }}"
    dependsOn: getUuid
```
