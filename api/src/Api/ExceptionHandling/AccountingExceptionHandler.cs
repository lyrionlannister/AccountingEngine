using Accounting.Ai.Chat;
using Accounting.Ai.Mcp;
using Accounting.Ai.Proposals;
using Accounting.Domain;
using Accounting.Billing;
using Accounting.Invoicing;
using Accounting.Notifications;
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
                "No se puede contabilizar, revertir ni guardar un borrador en un período contable cerrado."),
            JournalEntryNotDraftException notDraft => (
                StatusCodes.Status409Conflict,
                "El comprobante no está en borrador",
                notDraft.Status == Accounting.Domain.Enums.JournalEntryStatus.Posted
                    ? "Este comprobante ya está contabilizado; no se puede editar ni descartar. Para corregirlo, reversa el asiento."
                    : "Este comprobante ya fue descartado; no se puede editar ni contabilizar."),
            JournalEntryTooFewLinesException => (
                StatusCodes.Status422UnprocessableEntity,
                "Faltan líneas",
                "Un comprobante necesita al menos dos líneas para contabilizarse."),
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
            InactivePostingReferenceException inactive => (
                StatusCodes.Status422UnprocessableEntity,
                "Referencia inactiva",
                inactive.Message),
            AccountRequiresDimensionException dimension => (
                StatusCodes.Status422UnprocessableEntity,
                "Falta un dato que la cuenta exige",
                dimension.Message),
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
            InvoiceIssuerNotConnectedException notConnected => (
                StatusCodes.Status422UnprocessableEntity,
                "Emisor sin conectar",
                notConnected.Message),
            InvoicingProviderUnavailableException unavailable => (
                StatusCodes.Status503ServiceUnavailable,
                "Servicio de facturación no disponible",
                unavailable.Message),
            InvoicingProviderRejectedException rejected => (
                StatusCodes.Status422UnprocessableEntity,
                "El servicio de facturación rechazó la operación",
                rejected.Message),
            InvoicingWebhookSignatureException signature => (
                StatusCodes.Status401Unauthorized,
                "Firma de aviso inválida",
                signature.Message),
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
            BillingGatewayNotAvailableException gateway => (
                StatusCodes.Status422UnprocessableEntity,
                "Pasarela no disponible para el país",
                $"Todavía no hay pasarela de pago configurada para empresas de {gateway.CountryCode}."),
            BillingGatewayNotConfiguredException notConfigured => (
                StatusCodes.Status503ServiceUnavailable,
                "Pasarela de pago no configurada",
                notConfigured.Message),
            BillingPlanNotFoundException plan => (
                StatusCodes.Status422UnprocessableEntity,
                "Plan no disponible",
                $"El plan '{plan.PlanKey}' no existe o no está activo para el país de la empresa."),
            SubscriptionNotFoundException => (
                StatusCodes.Status404NotFound,
                "Sin suscripción",
                "La empresa activa todavía no tiene suscripción."),
            PaymentMethodNotReadyException paymentMethod => (
                StatusCodes.Status422UnprocessableEntity,
                "Método de pago no disponible",
                paymentMethod.Message),
            SubscriptionChargeNotDueException notDue => (
                StatusCodes.Status409Conflict,
                "Nada por cobrar",
                notDue.Message),
            SubscriptionChargeInProgressException inProgress => (
                StatusCodes.Status409Conflict,
                "Cobro en proceso",
                inProgress.Message),
            BillingGatewayUnreachableException unreachable => (
                StatusCodes.Status503ServiceUnavailable,
                "Pasarela sin respuesta",
                unreachable.Message),
            BillingWebhookSignatureException => (
                StatusCodes.Status400BadRequest,
                "Firma de evento inválida",
                "La firma del evento de pago no es válida; el evento fue rechazado."),
            ReminderNotFoundException => (
                StatusCodes.Status404NotFound,
                "Recordatorio no encontrado",
                "El recordatorio no existe o no es tuyo en la empresa activa."),
            NotificationNotFoundException => (
                StatusCodes.Status404NotFound,
                "Notificación no encontrada",
                "La notificación no existe en la empresa activa."),
            ReminderAssigneeNotMemberException => (
                StatusCodes.Status422UnprocessableEntity,
                "Asignado no es miembro",
                "La persona asignada no es miembro activo de esta empresa."),
            AgentConversationNotFoundException => (
                StatusCodes.Status404NotFound,
                "Conversación no encontrada",
                "La conversación no existe o no es tuya en la empresa activa."),
            AgentNotAvailableException notAvailable => (
                StatusCodes.Status503ServiceUnavailable,
                "Agente de IA no disponible",
                notAvailable.Message),
            AgentUsageLimitException usageLimit => (
                StatusCodes.Status429TooManyRequests,
                "Límite de consumo del agente alcanzado",
                usageLimit.Message),
            AgentChatValidationException validation => (
                StatusCodes.Status422UnprocessableEntity,
                "Datos no válidos",
                validation.Message),
            AgentWriteProposalNotFoundException => (
                StatusCodes.Status404NotFound,
                "Propuesta no encontrada",
                "La propuesta no existe o no es tuya en la empresa activa."),
            AgentWriteProposalValidationException proposalValidation => (
                StatusCodes.Status422UnprocessableEntity,
                "Contenido de la propuesta no válido",
                proposalValidation.Message),
            AgentWriteProposalConflictException proposalConflict => (
                StatusCodes.Status409Conflict,
                "La propuesta ya no admite esa acción",
                proposalConflict.Message),
            AgentWriteProposalExecutionException proposalExecution => (
                StatusCodes.Status422UnprocessableEntity,
                "No se pudo crear lo aprobado",
                proposalExecution.Message),
            McpCredentialNotFoundException => (
                StatusCodes.Status404NotFound,
                "Credencial MCP no encontrada",
                "La credencial no existe o no es tuya en la empresa activa."),
            McpCredentialValidationException credentialValidation => (
                StatusCodes.Status422UnprocessableEntity,
                "Credencial MCP no válida",
                credentialValidation.Message),
            AgentIdempotencyConflictException conflict => (
                StatusCodes.Status409Conflict,
                "Conflicto de idempotencia",
                conflict.Message),
            AgentProviderException provider => (
                provider.Code == AgentProviderErrorCodes.RateLimited
                    ? StatusCodes.Status429TooManyRequests
                    : provider.Code == AgentProviderErrorCodes.Unavailable
                        ? StatusCodes.Status503ServiceUnavailable
                        : StatusCodes.Status502BadGateway,
                "El proveedor de IA no completó la respuesta",
                provider.Message),
            MasterDataInUseException inUse => (
                StatusCodes.Status409Conflict,
                "Registro en uso",
                inUse.Message),
            MasterDataNotFoundException notFoundMaster => (
                StatusCodes.Status404NotFound,
                notFoundMaster.Kind switch
                {
                    MasterDataKind.CostCenter => "Centro de costo no encontrado",
                    MasterDataKind.Party => "Tercero no encontrado",
                    MasterDataKind.VoucherType => "Tipo de comprobante no encontrado",
                    _ => "Cuenta no encontrada"
                },
                "El registro no existe en la empresa activa."),
            ArgumentException argument => (
                StatusCodes.Status422UnprocessableEntity,
                "Datos no válidos",
                argument.Message),
            _ => ((int?)null, (string?)null, (string?)null)
        };

        if (status is null)
            return false;

        logger.LogWarning(exception, "Excepción de Accounting mapeada en {Path}", httpContext.Request.Path);

        if (exception is AgentProviderException { RetryAfter: { } retryAfter })
            httpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();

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
