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
/// Las líneas del asiento usan más de una moneda. Un asiento se contabiliza en una sola
/// moneda, porque cuadrar importes de monedas distintas sin convertirlos no tiene sentido contable.
/// </summary>
public sealed class JournalEntryMixedCurrenciesException : InvalidOperationException
{
    public JournalEntryMixedCurrenciesException()
        : base("All lines of a journal entry must use the same currency.")
    {
    }
}

/// <summary>El asiento tiene menos de dos líneas: un borrador puede guardarse así, pero no contabilizarse.</summary>
public sealed class JournalEntryTooFewLinesException : InvalidOperationException
{
    public JournalEntryTooFewLinesException()
        : base("A journal entry needs at least two lines to be posted.")
    {
    }
}

/// <summary>La suma de débitos de la apertura no es igual a la suma de sus créditos (partida doble).</summary>
public sealed class OpeningNotBalancedException : InvalidOperationException
{
    public OpeningNotBalancedException()
        : base("Opening balances are not balanced.")
    {
    }
}
