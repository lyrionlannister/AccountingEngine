using System.Net;
using System.Text;
using AccountingEngine.Desktop.Auth.Services;

namespace AccountingEngine.Desktop.Tests;

public class AuthServiceTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"accessToken\":\"token-123\",\"memberships\":[]}", Encoding.UTF8, "application/json")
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
}
