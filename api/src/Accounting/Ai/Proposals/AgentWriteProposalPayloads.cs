using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Accounting.Domain.Ai;
using Accounting.Domain.Notifications;

namespace Accounting.Ai.Proposals;

/// <summary>Borrador de comprobante propuesto: ids públicos, nunca internos.</summary>
public sealed record JournalEntryDraftProposalPayload(
    [property: JsonPropertyName("tipoComprobanteId")] Guid VoucherTypePublicId,
    [property: JsonPropertyName("periodoId")] Guid PeriodPublicId,
    [property: JsonPropertyName("fecha")] string EntryDate,
    [property: JsonPropertyName("descripcion")] string Description,
    [property: JsonPropertyName("lineas")] IReadOnlyList<JournalEntryDraftProposalLine> Lines);

public sealed record JournalEntryDraftProposalLine(
    [property: JsonPropertyName("cuentaId")] Guid AccountPublicId,
    [property: JsonPropertyName("centroCostoId")] Guid? CostCenterPublicId,
    [property: JsonPropertyName("terceroId")] Guid? PartyPublicId,
    [property: JsonPropertyName("moneda")] string CurrencyCode,
    [property: JsonPropertyName("debito")] decimal DebitAmount,
    [property: JsonPropertyName("credito")] decimal CreditAmount,
    [property: JsonPropertyName("descripcion")] string? Description);

/// <summary>Tercero propuesto: código y nombre, igual que el maestro.</summary>
public sealed record PartyProposalPayload(
    [property: JsonPropertyName("codigo")] string Code,
    [property: JsonPropertyName("nombre")] string Name);

/// <summary>
/// Recordatorio propuesto con la fecha/hora ya interpretada: hora local
/// explícita (sin offset, para no interpretarla dos veces) más su zona IANA.
/// La tarjeta muestra la interpretación en palabras y aprobarla es
/// confirmarla; una fecha ambigua o pasada no se programa en silencio.
/// </summary>
public sealed record ReminderProposalPayload(
    [property: JsonPropertyName("titulo")] string Title,
    [property: JsonPropertyName("detalle")] string? Detail,
    [property: JsonPropertyName("fechaHoraLocal")] string LocalDateTime,
    [property: JsonPropertyName("zonaHoraria")] string TimeZoneId,
    [property: JsonPropertyName("recurrencia")] string Recurrence,
    [property: JsonPropertyName("urgente")] bool Urgent)
{
    /// <summary>Instante UTC interpretado; la validación ya garantizó que la hora local existe y no es ambigua.</summary>
    public DateTimeOffset DueAtUtc()
    {
        var tz = Reminder.ResolveTimeZone(TimeZoneId);
        var local = DateTime.ParseExact(LocalDateTime, "yyyy-MM-ddTHH:mm",
            CultureInfo.InvariantCulture, DateTimeStyles.None);
        return new DateTimeOffset(
            TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), tz),
            TimeSpan.Zero);
    }

    public ReminderRecurrence RecurrenceValue() => Recurrence switch
    {
        "diaria" => ReminderRecurrence.Daily,
        "semanal" => ReminderRecurrence.Weekly,
        "mensual" => ReminderRecurrence.Monthly,
        "anual" => ReminderRecurrence.Yearly,
        _ => ReminderRecurrence.None
    };

    /// <summary>La interpretación en palabras, para que la persona la confirme tal cual en la tarjeta.</summary>
    public string Interpretation()
    {
        var tz = Reminder.ResolveTimeZone(TimeZoneId);
        var local = TimeZoneInfo.ConvertTime(DueAtUtc(), tz);
        var culture = CultureInfo.GetCultureInfo("es-CO");
        var date = local.ToString("dddd d 'de' MMMM 'de' yyyy", culture);
        var time = local.ToString("h:mm tt", culture).Replace("a. m.", "a. m.").Replace("p. m.", "p. m.");
        return $"{date} a las {time} ({TimeZoneId})";
    }
}

/// <summary>
/// Única puerta de forma del contenido de una tarjeta: lo que propone el
/// modelo y lo que edita la persona pasan por la misma validación estricta
/// (lista blanca de campos, tipos exactos, topes) y quedan normalizados en el
/// mismo JSON. Las validaciones de negocio (periodo abierto, moneda base,
/// código duplicado) no se duplican aquí: las hace el servicio existente al
/// aprobar; aquí solo se garantiza que la tarjeta es legible y acotada.
/// </summary>
public static class AgentWriteProposalPayloads
{
    /// <summary>Líneas máximas de un borrador propuesto por el agente (la pantalla admite más).</summary>
    public const int MaxDraftLines = 100;

    public const string DefaultTimeZoneId = "America/Bogota";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>Valida y normaliza el payload de un tipo; devuelve el JSON que se persiste en la tarjeta.</summary>
    public static string Normalize(AgentWriteProposalKind kind, JsonElement payload, DateTimeOffset now) =>
        kind switch
        {
            AgentWriteProposalKind.JournalEntryDraft => Serialize(ParseJournalEntryDraft(payload)),
            AgentWriteProposalKind.Party => Serialize(ParseParty(payload)),
            AgentWriteProposalKind.Reminder => Serialize(ParseReminder(payload, now)),
            _ => throw new AgentWriteProposalValidationException("Ese tipo de propuesta no existe.")
        };

    public static JournalEntryDraftProposalPayload ParseJournalEntryDraft(JsonElement payload)
    {
        var root = RequireObject(payload);
        RejectUnknown(root, "tipoComprobanteId", "periodoId", "fecha", "descripcion", "lineas");

        var voucherTypeId = RequiredGuid(root, "tipoComprobanteId");
        var periodId = RequiredGuid(root, "periodoId");
        var date = RequiredText(root, "fecha", maxLength: 10);
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _))
            throw Invalid("El campo 'fecha' debe ser una fecha con formato yyyy-MM-dd.");
        var description = RequiredText(root, "descripcion", maxLength: 500);

        if (!root.TryGetProperty("lineas", out var linesElement)
            || linesElement.ValueKind != JsonValueKind.Array)
            throw Invalid("El campo 'lineas' debe ser la lista de líneas del borrador.");
        var lines = linesElement.EnumerateArray().Select(ParseLine).ToList();
        if (lines.Count == 0)
            throw Invalid("El borrador necesita al menos una línea.");
        if (lines.Count > MaxDraftLines)
            throw Invalid($"El borrador admite como máximo {MaxDraftLines} líneas por el agente.");

        return new JournalEntryDraftProposalPayload(voucherTypeId, periodId, date, description, lines);
    }

    public static PartyProposalPayload ParseParty(JsonElement payload)
    {
        var root = RequireObject(payload);
        RejectUnknown(root, "codigo", "nombre");
        return new PartyProposalPayload(
            RequiredText(root, "codigo", maxLength: 50),
            RequiredText(root, "nombre", maxLength: 200));
    }

    public static ReminderProposalPayload ParseReminder(JsonElement payload, DateTimeOffset now)
    {
        var root = RequireObject(payload);
        RejectUnknown(root, "titulo", "detalle", "fechaHoraLocal", "zonaHoraria", "recurrencia", "urgente");

        var title = RequiredText(root, "titulo", maxLength: 200);
        var detail = OptionalText(root, "detalle", maxLength: 2000);
        var localText = RequiredText(root, "fechaHoraLocal", maxLength: 16);
        var timeZoneId = OptionalText(root, "zonaHoraria", maxLength: 60) ?? DefaultTimeZoneId;
        var recurrence = (OptionalText(root, "recurrencia", maxLength: 20) ?? "ninguna").ToLowerInvariant();
        if (recurrence is not ("ninguna" or "diaria" or "semanal" or "mensual" or "anual"))
            throw Invalid("El campo 'recurrencia' debe ser una de: ninguna, diaria, semanal, mensual, anual.");
        var urgent = OptionalBool(root, "urgente") ?? false;

        // Fecha/hora interpretada y confirmable: solo hora local ISO con fecha
        // completa. «A las 4» sin fecha no pasa: el modelo debe resolver qué
        // día es y la tarjeta lo muestra; aquí no se adivina.
        if (!DateTime.TryParseExact(localText, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var local))
            throw Invalid(
                "El campo 'fechaHoraLocal' debe traer fecha y hora completas con formato " +
                "yyyy-MM-ddTHH:mm (hora local, sin offset). Si la fecha es ambigua, pregunta antes de proponer.");

        TimeZoneInfo tz;
        try
        {
            tz = Reminder.ResolveTimeZone(timeZoneId);
        }
        catch (ArgumentException)
        {
            throw Invalid($"La zona horaria '{timeZoneId}' no es válida. Usa una zona IANA, por ejemplo America/Bogota.");
        }

        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(unspecified))
            throw Invalid("Esa hora local no existe en la zona horaria indicada (cambio de hora). Elige otra hora.");
        if (tz.IsAmbiguousTime(unspecified))
            throw Invalid(
                "Esa hora local es ambigua en la zona horaria indicada (ocurre dos veces). " +
                "Elige otra hora para no programar el recordatorio en el momento equivocado.");

        var parsed = new ReminderProposalPayload(title, detail, localText, timeZoneId, recurrence, urgent);
        if (parsed.DueAtUtc() <= now)
            throw Invalid(
                $"La fecha interpretada ({parsed.Interpretation()}) ya pasó. " +
                "Propón la próxima fecha válida y muéstrala para confirmación; nunca programes en el pasado.");
        return parsed;
    }

    /// <summary>Resumen legible de la tarjeta, determinista desde el payload normalizado.</summary>
    public static string Summarize(AgentWriteProposalKind kind, string payloadJson, DateTimeOffset now)
    {
        using var document = JsonDocument.Parse(payloadJson);
        return kind switch
        {
            AgentWriteProposalKind.JournalEntryDraft => SummarizeDraft(ParseJournalEntryDraft(document.RootElement)),
            AgentWriteProposalKind.Party => SummarizeParty(ParseParty(document.RootElement)),
            AgentWriteProposalKind.Reminder => SummarizeReminder(ParseReminder(document.RootElement, now)),
            _ => "Propuesta del agente."
        };
    }

    private static string SummarizeDraft(JournalEntryDraftProposalPayload payload)
    {
        var debit = payload.Lines.Sum(l => l.DebitAmount);
        var credit = payload.Lines.Sum(l => l.CreditAmount);
        var balance = debit == credit
            ? "cuadra débito y crédito"
            : $"no cuadra todavía (débito {Money(debit)} contra crédito {Money(credit)}); se puede guardar así en borrador";
        return $"Borrador de comprobante «{payload.Description}» del {payload.EntryDate}, " +
               $"{payload.Lines.Count} línea(s), {balance}. " +
               "Al aprobar queda en borrador: no se contabiliza.";
    }

    private static string SummarizeParty(PartyProposalPayload payload) =>
        $"Crear el tercero {payload.Code} — {payload.Name} en el catálogo de la empresa.";

    private static string SummarizeReminder(ReminderProposalPayload payload)
    {
        var recurrence = payload.Recurrence == "ninguna" ? string.Empty : $", se repite {payload.Recurrence}";
        return $"Recordatorio «{payload.Title}» para el {payload.Interpretation()}{recurrence}. " +
               "Revisa la fecha y hora interpretadas antes de aprobar.";
    }

    private static string Money(decimal amount) =>
        amount.ToString("$#,##0.00", CultureInfo.GetCultureInfo("es-CO"));

    private static JournalEntryDraftProposalLine ParseLine(JsonElement element)
    {
        var line = RequireObject(element);
        RejectUnknown(line, "cuentaId", "centroCostoId", "terceroId", "moneda", "debito", "credito", "descripcion");

        var accountId = RequiredGuid(line, "cuentaId");
        var costCenterId = OptionalGuid(line, "centroCostoId");
        var partyId = OptionalGuid(line, "terceroId");
        var currency = (OptionalText(line, "moneda", maxLength: 3) ?? "COP").ToUpperInvariant();
        if (currency.Length != 3 || currency.Any(c => c is < 'A' or > 'Z'))
            throw Invalid("El campo 'moneda' de cada línea debe ser el código ISO de 3 letras, por ejemplo COP.");
        var debit = OptionalAmount(line, "debito");
        var credit = OptionalAmount(line, "credito");
        if (debit < 0 || credit < 0 || (debit > 0) == (credit > 0))
            throw Invalid("Cada línea debe traer débito o crédito mayor que cero, no ambos ni ninguno.");
        var description = OptionalText(line, "descripcion", maxLength: 500);
        return new JournalEntryDraftProposalLine(
            accountId, costCenterId, partyId, currency, debit, credit, description);
    }

    private static string Serialize<T>(T payload) => JsonSerializer.Serialize(payload, JsonOptions);

    private static AgentWriteProposalValidationException Invalid(string message) => new(message);

    private static JsonElement RequireObject(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw Invalid("El contenido de la propuesta debe ser un objeto JSON.");
        return element;
    }

    private static void RejectUnknown(JsonElement root, params string[] allowed)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
                throw Invalid(
                    $"El campo '{property.Name}' no existe en esta propuesta. Campos válidos: {string.Join(", ", allowed)}.");
        }
    }

    private static Guid RequiredGuid(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            throw Invalid($"Falta el campo obligatorio '{name}'.");
        return ParseGuid(name, value);
    }

    private static Guid? OptionalGuid(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? ParseGuid(name, value)
            : null;

    private static Guid ParseGuid(string name, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String
            || !Guid.TryParse(value.GetString(), out var guid) || guid == Guid.Empty)
            throw Invalid($"El campo '{name}' debe ser el identificador público (GUID) del registro.");
        return guid;
    }

    private static string RequiredText(JsonElement root, string name, int maxLength) =>
        OptionalText(root, name, maxLength)
        ?? throw Invalid($"Falta el campo obligatorio '{name}'.");

    private static string? OptionalText(JsonElement root, string name, int maxLength)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.String)
            throw Invalid($"El campo '{name}' debe ser texto.");
        var text = value.GetString()!.Trim();
        if (text.Length == 0)
            return null;
        if (text.Length > maxLength)
            throw Invalid($"El campo '{name}' admite como máximo {maxLength} caracteres.");
        return text;
    }

    private static bool? OptionalBool(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Invalid($"El campo '{name}' debe ser verdadero o falso.")
        };
    }

    private static decimal OptionalAmount(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return 0m;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var amount))
            throw Invalid($"El campo '{name}' debe ser un número.");
        // numeric(18,2) en los libros: más decimales se rechazan, no se redondean en silencio.
        if (decimal.Round(amount, 2) != amount)
            throw Invalid($"El campo '{name}' admite como máximo 2 decimales.");
        if (amount > 9_999_999_999_999_999.99m)
            throw Invalid($"El campo '{name}' supera el máximo que admiten los libros.");
        return amount;
    }
}
