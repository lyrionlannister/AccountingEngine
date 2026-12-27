using System.Net;
using System.Text;
using AccountingEngine.Desktop.Auth.Services;
using AccountingEngine.Desktop.Shared.Http;

namespace AccountingEngine.Desktop.Tests;

public class AuthServiceTests
{
    private sealed class CapturingHandler(string body = "{\"accessToken\":\"token-123\",\"memberships\":[]}") : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public async Task LoginAsync_IdentifiesItselfAsDesktopClient_AndKeepsTheToken()
    {
        var handler = new CapturingHandler();
        var sut = new AuthService(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") });

        await sut.LoginAsync("owner@acme.test", "s3cret", CancellationToken.None);

        Assert.Equal("desktop", Assert.Single(handler.LastRequest!.Headers.GetValues("X-Client")));
        Assert.Equal("token-123", sut.CurrentSession!.AccessToken);
    }

    [Fact]
    public async Task LoginAsync_WithPendingMfaChallenge_ExplainsItAndOpensNoSession()
    {
        var handler = new CapturingHandler("{\"memberships\":[],\"mfaChallenge\":\"reto\"}");
        var sut = new AuthService(new HttpClient(handler) { BaseAddress = new Uri("http://localhost/api/") });

        var error = await Assert.ThrowsAsync<ApiException>(() => sut.LoginAsync("admin@acme.test", "s3cret", CancellationToken.None));

        Assert.Contains("verificación en dos pasos", error.Message);
        Assert.Null(sut.CurrentSession);
    }
}
