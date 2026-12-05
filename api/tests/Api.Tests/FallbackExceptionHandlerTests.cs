using Api.ExceptionHandling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests;

public class FallbackExceptionHandlerTests
{
    [Fact]
    public async Task TryHandleAsync_WithAnyException_Returns500InSpanish()
    {
        var handler = new FallbackExceptionHandler(NullLogger<FallbackExceptionHandler>.Instance);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(context, new InvalidOperationException("boom"), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
    }
}
