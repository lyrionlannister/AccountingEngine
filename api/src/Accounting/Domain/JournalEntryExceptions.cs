namespace Accounting.Domain;

/// <summary>La suma de débitos no es igual a la suma de créditos (partida doble).</summary>
public sealed class JournalEntryNotBalancedException : InvalidOperationException
{
    public JournalEntryNotBalancedException()
        : base("Debits and credits are not balanced.")
    {
    }
}

/// <summary>
/// Las líneas del asiento usan más de una moneda. Decisión A2, opción A: un asiento se contabiliza en una sola
/// moneda, porque cuadrar importes de monedas distintas sin convertirlos no tiene sentido contable.
/// </summary>
public sealed class JournalEntryMixedCurrenciesException : InvalidOperationException
{
    public JournalEntryMixedCurrenciesException()
        : base("All lines of a journal entry must use the same currency.")
    {
    }
}
