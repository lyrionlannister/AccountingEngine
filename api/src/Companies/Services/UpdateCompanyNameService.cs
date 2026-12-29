using Companies.DTOs;
using Shared;

namespace Companies.Services;

/// <summary>
/// Renombra la empresa activa. Solo <c>Admin</c> de esa empresa (el contexto ya resolvió la membresía).
/// Solo el nombre: país y moneda base no se editan, y los datos fiscales viven en la configuración de
/// facturación, no en la empresa.
/// </summary>
public sealed class UpdateCompanyNameService(ICompanyRepository companies, ICurrentCompanyContext currentCompany)
{
    public async Task<CompanyDto?> RenameAsync(Guid companyPublicId, string name, CancellationToken cancellationToken)
    {
        if (currentCompany.Role != "Admin")
            throw new NotCompanyAdminException(currentCompany.UserId, currentCompany.CompanyId);

        var company = await companies.FindByIdAsync(currentCompany.CompanyId, cancellationToken);
        if (company is null || company.PublicId != companyPublicId)
            return null;

        company.Rename(name);
        await companies.SaveAsync(company, cancellationToken);
        return new CompanyDto(company.PublicId, company.Name, company.CountryCode, company.BaseCurrencyCode, company.IsActive);
    }
}
