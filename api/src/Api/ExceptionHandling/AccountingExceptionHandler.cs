using Accounting.Domain;
using Accounting.Invoicing;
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
            CurrencyNotBaseCurrencyException notBase => (
                StatusCodes.Status422UnprocessableEntity,
                "Moneda distinta de la moneda base",
                $"Esta empresa contabiliza solo en {notBase.BaseCurrencyCode}; el registro viene en {notBase.CurrencyCode}."),
            BaseCurrencyNotConfiguredException notConfigured => (
                StatusCodes.Status422UnprocessableEntity,
                "Moneda base no configurada",
                $"La moneda base {notConfigured.BaseCurrencyCode} de la empresa no está en el catálogo de monedas."),
            CurrencyInactiveException inactive => (
                StatusCodes.Status422UnprocessableEntity,
                "Moneda inactiva",
                $"La moneda {inactive.CurrencyCode} está inactiva en el catálogo y no admite registros."),
            AmountExceedsCurrencyDecimalsException decimals => (
                StatusCodes.Status422UnprocessableEntity,
                "Importe con demasiados decimales",
                $"La moneda {decimals.CurrencyCode} admite {decimals.DecimalPlaces} decimales; revisa los importes."),
            ReservedSourceModuleException reserved => (
                StatusCodes.Status422UnprocessableEntity,
                "Módulo de origen reservado",
                $"El módulo de origen '{reserved.SourceModule}' está reservado al sistema y no se puede usar en un asiento manual."),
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
            FiscalYearClosingReferenceNotFoundException notFound => (
                StatusCodes.Status404NotFound,
                notFound.Reference == FiscalYearClosingReference.RetainedEarningsAccount
                    ? "Cuenta no encontrada"
                    : "Tipo de comprobante no encontrado",
                "La referencia indicada no existe en la empresa activa."),
            RetainedEarningsAccountInvalidException => (
                StatusCodes.Status422UnprocessableEntity,
                "Cuenta de utilidad no válida",
                "La cuenta que recibe el resultado del ejercicio debe ser de capital y admitir movimientos."),
            FiscalYearClosingVoucherTypeNotAutomaticException => (
                StatusCodes.Status422UnprocessableEntity,
                "Tipo de comprobante con numeración manual",
                "Las pólizas de cierre se numeran solas: elige un tipo de comprobante con numeración automática."),
            FiscalYearAlreadyClosedException closed => (
                StatusCodes.Status409Conflict,
                "Ejercicio ya cerrado",
                $"El ejercicio {closed.Year} ya está cerrado."),
            FiscalYearPeriodCrossesYearException crossing => (
                StatusCodes.Status422UnprocessableEntity,
                "Período fuera del ejercicio",
                $"El período {crossing.PeriodName} cruza el cambio de año, así que no pertenece a un solo ejercicio."),
            FiscalYearWithoutClosingPeriodException => (
                StatusCodes.Status422UnprocessableEntity,
                "Falta el período de cierre",
                "No hay un período que termine el 31 de diciembre para registrar las pólizas de cierre."),
            FiscalYearClosingPeriodClosedException => (
                StatusCodes.Status409Conflict,
                "Período de cierre ya cerrado",
                "El período que termina el 31 de diciembre ya está cerrado. Las pólizas de cierre se registran en él, así que debe estar abierto."),
            FiscalYearHasOpenPeriodsException open => (
                StatusCodes.Status409Conflict,
                "Períodos abiertos en el ejercicio",
                $"Cierra primero estos períodos: {string.Join(", ", open.PeriodNames)}."),
            FiscalYearPriorYearNotClosedException prior => (
                StatusCodes.Status409Conflict,
                "Ejercicio anterior sin cerrar",
                $"Cierra primero el ejercicio {prior.PriorYear}; los ejercicios se cierran en orden."),
            FiscalYearPeriodCoverageGapException gap => (
                StatusCodes.Status422UnprocessableEntity,
                "Períodos que no cubren el ejercicio",
                $"Falta cobertura del {gap.GapStart:yyyy-MM-dd} al {gap.GapEnd:yyyy-MM-dd}: crea el período que falta antes de cerrar el ejercicio {gap.Year}."),
            PeriodCloseOutOfOrderException outOfOrder => (
                StatusCodes.Status409Conflict,
                "Períodos anteriores abiertos",
                $"Cierra primero estos períodos: {string.Join(", ", outOfOrder.EarlierOpenPeriodNames)}."),
            EntryBackdatedAfterClosedPeriodException backdated => (
                StatusCodes.Status409Conflict,
                "Fecha anterior a un período cerrado",
                $"No se puede registrar un asiento con fecha {backdated.EntryDate:yyyy-MM-dd} porque ya hay un período cerrado que termina en o después de esa fecha."),
            BackdatedAccountingPeriodException => (
                StatusCodes.Status409Conflict,
                "Período anterior a uno cerrado",
                "No se puede crear un período hacia atrás cuando ya hay un período cerrado posterior."),
            OpeningAfterPostingException => (
                StatusCodes.Status409Conflict,
                "Apertura después de contabilizar",
                "La apertura solo se puede cargar o corregir antes de contabilizar el primer asiento."),
            OpeningNotLoadedException => (
                StatusCodes.Status409Conflict,
                "Apertura no cargada",
                "La empresa aún no tiene apertura cargada; primero cárgala y después podrás corregirla."),
            PeriodInClosedFiscalYearException closedYear => (
                StatusCodes.Status409Conflict,
                "Ejercicio cerrado",
                $"El ejercicio {closedYear.Year} está cerrado: sus períodos no se reabren y no se crean períodos nuevos en él."),
            InvoicingConfigurationNotFoundException => (
                StatusCodes.Status422UnprocessableEntity,
                "Facturación no configurada",
                "Configura el proveedor de facturación electrónica de la empresa antes de emitir."),
            InvoicingProviderNotFoundException provider => (
                StatusCodes.Status422UnprocessableEntity,
                "Proveedor no disponible para el país",
                $"No hay proveedor '{provider.ProviderKey}' registrado para el país {provider.CountryCode} de la empresa."),
            FiscalDocumentNotFoundException => (
                StatusCodes.Status404NotFound,
                "Documento fiscal no encontrado",
                "El documento fiscal no existe en la empresa activa."),
            FiscalDocumentIdempotencyConflictException => (
                StatusCodes.Status409Conflict,
                "Conflicto de idempotencia",
                "Ya existe un documento fiscal distinto con la misma clave de idempotencia."),
            FiscalDocumentCountryMismatchException mismatch => (
                StatusCodes.Status422UnprocessableEntity,
                "Documento de otro país",
                $"El documento es de {mismatch.DocumentCountry} y la empresa es de {mismatch.CompanyCountry}."),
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
