namespace Shared;

/// <summary>
/// Empresa activa de la petición: su id, el rol del usuario en ella y su país con la moneda base derivada
/// (MX → MXN, CO → COP). Accounting no conoce a Companies: todo lo que necesita de la empresa llega por aquí.
/// </summary>
public interface ICurrentCompanyContext
{
    long CompanyId { get; }

    string Role { get; }

    string CountryCode { get; }

    string BaseCurrencyCode { get; }
}
