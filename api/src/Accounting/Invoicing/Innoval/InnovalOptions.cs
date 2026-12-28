namespace Accounting.Invoicing.Innoval;

/// <summary>
/// Conexión con el servicio de facturación electrónica (sección <c>Invoicing:Innoval</c>). La dirección y la clave
/// son de la plataforma, no de cada empresa: ningún cliente las elige, para que la clave no salga a otro servidor.
/// </summary>
public sealed class InnovalOptions
{
    public const string SectionName = "Invoicing:Innoval";

    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    /// <summary>Secreto con el que el servicio firma sus avisos.</summary>
    public string? WebhookSecret { get; set; }
    /// <summary>Proveedor fiscal con el que el servicio emite en Colombia.</summary>
    public string Provider { get; set; } = "factus";

    public void RequireConfigured()
    {
        if (string.IsNullOrWhiteSpace(BaseUrl) || string.IsNullOrWhiteSpace(ApiKey))
            throw new InvoicingProviderUnavailableException(
                "El servicio de facturación electrónica no está configurado en el servidor.");
    }
}
