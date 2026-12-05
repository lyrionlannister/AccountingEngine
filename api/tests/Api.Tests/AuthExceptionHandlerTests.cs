using Api.ExceptionHandling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests;

public class AuthExceptionHandlerTests
{
    [Fact]
    public async Task TryHandleAsync_WithUnmappedException_ReturnsFalse()
    {
        var handler = new AuthExceptionHandler(NullLogger<AuthExceptionHandler>.Instance);
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        var handled = await handler.TryHandleAsync(context, new InvalidOperationException(), CancellationToken.None);

        Assert.False(handled);
    }
}
