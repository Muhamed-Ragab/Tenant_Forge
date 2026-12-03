using System.Net;
using TenantForge.Cli.Client;
using TenantForge.Cli.Commands;

namespace TenantForge.Tests.Unit.Cli;

public sealed class CliCommandTests
{
    [Fact]
    public async Task OperatorCommands_SendsETagIdempotencyAndBearerHeadersOverHttp()
    {
        var handler = new RecordingHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5000") };
        var client = new TenantForgeApiClient(http, bearerToken: "test-jwt");

        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var runId = Guid.NewGuid();
        var exitCode = await OperatorCommands.ExecuteAsync(
            ["run", "pause", runId.ToString(), "--if-match", "\"3\"", "--reason", "maintenance"],
            client,
            stdout,
            stderr);

        Assert.Equal(0, exitCode);
        Assert.NotNull(handler.LastRequest);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Equal($"/api/v1/runs/{runId}/pause", handler.LastRequest.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer", handler.LastRequest.Headers.Authorization?.Scheme);
        Assert.Equal("test-jwt", handler.LastRequest.Headers.Authorization?.Parameter);
        Assert.True(handler.LastRequest.Headers.Contains("Idempotency-Key"));
        Assert.Equal("\"3\"", handler.LastRequest.Headers.IfMatch.ToString());
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    public async Task OperatorCommands_HelpFlag_PrintsUsageAndReturnsZero(string flag)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();

        var exitCode = await OperatorCommands.ExecuteAsync([flag], stdout: stdout, stderr: stderr);

        Assert.Equal(0, exitCode);
        Assert.Contains("Usage: tenantforge", stdout.ToString());
        Assert.Equal(string.Empty, stderr.ToString());
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"succeeded\":true}")
            });
        }
    }
}
