using Accounting.Ai.Chat;
using Accounting.Ai.Proposals;
using Api.ExceptionHandling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Api.Tests;

/// <summary>Errores del chat del agente a HTTP: códigos claros y detalle en español.</summary>
public class AgentChatExceptionHandlerTests
{
    private static async Task<(bool Handled, DefaultHttpContext Context)> Handle(Exception exception)
    {
        var handler = new AccountingExceptionHandler(NullLogger<AccountingExceptionHandler>.Instance);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);
        return (handled, context);
    }

    [Fact]
    public async Task SinProveedor_503()
    {
        var (handled, context) = await Handle(
            new AgentNotAvailableException("El agente de IA todavía no está configurado en el servidor."));
        Assert.True(handled);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
    }

    [Fact]
    public async Task LimiteConsumo_429()
    {
        var (handled, context) = await Handle(new AgentUsageLimitException("Sin cupo este mes."));
        Assert.True(handled);
        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
    }

    [Fact]
    public async Task ConversacionAjena_404()
    {
        var (handled, context) = await Handle(new AgentConversationNotFoundException());
        Assert.True(handled);
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(409)]
    [InlineData(422)]
    public async Task Propuestas_ErroresEnEspanolConSuCodigo(int expectedStatus)
    {
        Exception exception = expectedStatus switch
        {
            404 => new AgentWriteProposalNotFoundException(),
            409 => new AgentWriteProposalConflictException("Esta propuesta venció sin aprobarse."),
            _ => new AgentWriteProposalExecutionException("Ya existe un tercero con ese código.")
        };
        var (handled, context) = await Handle(exception);
        Assert.True(handled);
        Assert.Equal(expectedStatus, context.Response.StatusCode);
    }

    [Fact]
    public async Task ProveedorLimitado_429ConRetryAfter()
    {
        var (handled, context) = await Handle(new AgentProviderException(
            "Espera un momento.", AgentProviderErrorCodes.RateLimited, TimeSpan.FromSeconds(30)));
        Assert.True(handled);
        Assert.Equal(StatusCodes.Status429TooManyRequests, context.Response.StatusCode);
        Assert.Equal("30", context.Response.Headers.RetryAfter.ToString());
    }
}
