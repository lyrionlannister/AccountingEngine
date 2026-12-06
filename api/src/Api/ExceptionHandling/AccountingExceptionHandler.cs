using Accounting.Domain;
using Accounting.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.ExceptionHandling;

public sealed class AccountingExceptionHandler(ILogger<AccountingExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            AccountingPeriodClosedException => (
                StatusCodes.Status409Conflict,
                "Período contable cerrado",
                "No se puede contabilizar ni revertir un asiento en un período contable cerrado."),
            AccountingPeriodHasDraftEntriesException => (
                StatusCodes.Status409Conflict,
                "El período tiene asientos en borrador",
                "El período contable tiene asientos sin contabilizar o descartar; resuélvelos antes de cerrarlo."),
            JournalEntryLineReferenceNotFoundException => (
                StatusCodes.Status404NotFound,
                "Referencia no encontrada",
                (string?)"Una de las referencias del asiento no existe en la empresa activa."),
            AccountDoesNotAllowPostingException => (
                StatusCodes.Status422UnprocessableEntity,
                "La cuenta no admite contabilización",
                "La cuenta indicada no está habilitada para recibir movimientos."),
            JournalEntryIdempotencyConflictException => (
                StatusCodes.Status409Conflict,
                "Conflicto de idempotencia",
                "Ya existe un asiento distinto registrado con la misma referencia de origen."),
            JournalEntrySequenceConflictException => (
                StatusCodes.Status409Conflict,
                "Conflicto de numeración",
                "El número de secuencia ya está en uso para este tipo de comprobante."),
            JournalEntryAlreadyReversedException => (
                StatusCodes.Status409Conflict,
                "El asiento ya fue revertido",
                "Este asiento contable ya tiene una reversión registrada; no se puede revertir dos veces."),
            AccountCodeAlreadyExistsException => (
                StatusCodes.Status409Conflict,
                "Código de cuenta duplicado",
                "Ya existe una cuenta con ese código en la empresa."),
            ParentAccountNotFoundException => (
                StatusCodes.Status404NotFound,
                "Cuenta padre no encontrada",
                "La cuenta padre indicada no existe en la empresa activa."),
            ParentAccountAllowsPostingException => (
                StatusCodes.Status422UnprocessableEntity,
                "La cuenta padre admite movimientos",
                "Solo una cuenta de agrupación (que no admite movimientos) puede tener subcuentas."),
            MasterDataCodeAlreadyExistsException duplicate => (
                StatusCodes.Status409Conflict,
                duplicate.Kind switch
                {
                    MasterDataKind.CostCenter => "Código de centro de costo duplicado",
                    MasterDataKind.Party => "Código de tercero duplicado",
                    _ => "Código de tipo de comprobante duplicado"
                },
                "Ya existe un registro con ese código en la empresa."),
            AccountingPeriodOverlapException => (
                StatusCodes.Status409Conflict,
                "Período solapado",
                "Las fechas del período se cruzan con otro período contable de la empresa."),
            AccountingPeriodNameAlreadyExistsException => (
                StatusCodes.Status409Conflict,
                "Nombre de período duplicado",
                "Ya existe un período contable con ese nombre en la empresa."),
            OpeningBalanceReferenceNotFoundException notFound => (
                StatusCodes.Status404NotFound,
                notFound.Reference switch
                {
                    OpeningBalanceReference.AccountingPeriod => "Período contable no encontrado",
                    OpeningBalanceReference.Account => "Cuenta no encontrada",
                    _ => "Moneda no encontrada"
                },
                "La referencia indicada no existe en la empresa activa."),
            OpeningBalancePeriodClosedException => (
                StatusCodes.Status409Conflict,
                "Período contable cerrado",
                "Solo se pueden registrar saldos iniciales en un período contable abierto."),
            CompanyOpeningAlreadyLoadedException => (
                StatusCodes.Status409Conflict,
                "Apertura ya cargada",
                "La empresa ya tiene su apertura. Los saldos de los períodos siguientes se arrastran solos."),
            OpeningNotBalancedException => (
                StatusCodes.Status422UnprocessableEntity,
                "Apertura desbalanceada",
                "La suma de los débitos de la apertura debe ser igual a la suma de sus créditos."),
            JournalEntryNotBalancedException => (
                StatusCodes.Status422UnprocessableEntity,
                "Asiento desbalanceado",
                "La suma de los débitos debe ser igual a la suma de los créditos."),
            JournalEntryMixedCurrenciesException => (
                StatusCodes.Status422UnprocessableEntity,
                "Asiento con varias monedas",
                "Todas las líneas de un asiento deben estar en la misma moneda."),
            InsufficientRoleException => (
                StatusCodes.Status403Forbidden,
                "Rol insuficiente",
                "Tu rol en esta empresa no tiene permiso para realizar esta operación."),
            SelfApprovalNotAllowedException => (
                StatusCodes.Status403Forbidden,
                "No puedes resolver tu propia solicitud",
                "Un usuario no puede aprobar ni rechazar una solicitud de reapertura que él mismo creó."),
            _ => ((int?)null, (string?)null, (string?)null)
        };

        if (status is null)
            return false;

        logger.LogWarning(exception, "Excepción de Accounting mapeada en {Path}", httpContext.Request.Path);

        httpContext.Response.StatusCode = status.Value;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail
        }, cancellationToken);

        return true;
    }
}
