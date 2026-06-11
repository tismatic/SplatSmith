using System.Net;
using System.Text;
using Dewit.Core;

namespace Dewit.Core.Tests;

public sealed class RestProviderTests
{
    [Fact]
    public async Task RunAsync_SendsRestRequestAndCapturesResponseBody()
    {
        HttpRequestMessage? captured = null;
        var runner = new DewitRunner(new HttpClient(new StubHttpHandler(request =>
        {
            captured = request;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("pong", Encoding.UTF8, "text/plain")
            };
        })));

        var blueprint = new Blueprint
        {
            Name = "REST Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "ping",
                    Action = "rest",
                    ActionValue = new Dictionary<string, object?>
                    {
                        ["method"] = "GET",
                        ["url"] = "https://example.test/ping",
                        ["headers"] = new Dictionary<string, object?>
                        {
                            ["Accept"] = "text/plain"
                        }
                    }
                }
            ]
        };

        var results = await runner.RunAsync(blueprint);

        Assert.Equal("ok", results[0].Status);
        Assert.Equal(HttpMethod.Get, captured?.Method);
        Assert.Equal("https://example.test/ping", captured?.RequestUri?.ToString());
        Assert.Equal("text/plain", captured?.Headers.Accept.ToString());
        var output = Assert.IsType<Dictionary<string, object?>>(results[0].Output);
        Assert.Equal(200, output["statusCode"]);
        Assert.Equal("pong", output["body"]);
    }

    [Fact]
    public async Task RunAsync_RendersLaterTaskWithRestResponseBody()
    {
        var runner = new DewitRunner(new HttpClient(new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("token-123", Encoding.UTF8, "text/plain")
        })));

        var blueprint = new Blueprint
        {
            Name = "REST Chain Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "getToken",
                    Action = "rest",
                    ActionValue = new Dictionary<string, object?>
                    {
                        ["method"] = "GET",
                        ["url"] = "https://example.test/token"
                    }
                },
                new TaskDefinition
                {
                    Id = "printToken",
                    Action = "log",
                    ActionValue = "Token was {{ tasks.getToken.body }}",
                    DependsOn = ["getToken"]
                }
            ]
        };

        var results = await runner.RunAsync(blueprint);

        Assert.Equal("ok", results[0].Status);
        Assert.Equal("Token was token-123", results[1].Message);
    }

    [Fact]
    public async Task RunAsync_SendsJsonBodyForRestRequest()
    {
        string? capturedBody = null;
        var runner = new DewitRunner(new HttpClient(new StubHttpHandler(async request =>
        {
            capturedBody = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("created", Encoding.UTF8, "text/plain")
            };
        })));

        var blueprint = new Blueprint
        {
            Name = "REST Body Test",
            Tasks =
            [
                new TaskDefinition
                {
                    Id = "create",
                    Action = "rest",
                    ActionValue = new Dictionary<string, object?>
                    {
                        ["method"] = "POST",
                        ["url"] = "https://example.test/items",
                        ["body"] = new Dictionary<string, object?>
                        {
                            ["name"] = "Dewit"
                        }
                    }
                }
            ]
        };

        var results = await runner.RunAsync(blueprint);

        Assert.Equal("changed", results[0].Status);
        Assert.Equal("{\"name\":\"Dewit\"}", capturedBody);
    }

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _handler;

        public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = request => Task.FromResult(handler(request));
        }

        public StubHttpHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            _handler(request);
    }
}
