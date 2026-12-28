using Companies.Domain.Enums;

namespace Companies.DTOs;

/// <summary>Agregar a la empresa a un usuario ya registrado, por correo o por su PublicId (uno de los dos).</summary>
public sealed record AddCompanyMemberRequest(
    long InvokerUserId, string? Email, CompanyMembershipRole Role, string? Ip, Guid? UserPublicId = null);
