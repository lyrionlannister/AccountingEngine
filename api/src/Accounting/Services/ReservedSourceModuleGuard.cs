using Accounting.Domain;

namespace Accounting.Services;

/// <summary>
/// Módulos de origen reservados al sistema: un asiento manual no puede suplantar al cierre de ejercicio
/// (<c>CierreEjercicio</c>) ni revertir sus pólizas, porque el listado de cierres se arma desde ese origen.
/// La comparación ignora espacios y mayúsculas para que <c>" cierreEjercicio "</c> tampoco se cuele.
/// </summary>
internal static class ReservedSourceModuleGuard
{
    public static string? Normalize(string? sourceModule) =>
        string.IsNullOrWhiteSpace(sourceModule) ? null : sourceModule.Trim();

    public static bool IsReserved(string? sourceModule) =>
        string.Equals(Normalize(sourceModule), FiscalYearClosingEntries.SourceModule, StringComparison.OrdinalIgnoreCase);

    public static void EnsureNotReserved(string? sourceModule)
    {
        if (IsReserved(sourceModule))
            throw new ReservedSourceModuleException(FiscalYearClosingEntries.SourceModule);
    }
}
