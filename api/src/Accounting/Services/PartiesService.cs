using Accounting.DTOs;

namespace Accounting.Services;

public sealed class PartiesService(IPartyRepository parties)
{
    public async Task<(IReadOnlyList<PartyDto> Items, int TotalItems)> ListAsync(
        long companyId, bool? isActive, int page, int pageSize, CancellationToken cancellationToken)
    {
        var (items, totalItems) = await parties.ListAsync(companyId, isActive, page, pageSize, cancellationToken);
        return (items.Select(ToDto).ToList(), totalItems);
    }

    public async Task<PartyDto?> GetByPublicIdAsync(long companyId, Guid publicId, CancellationToken cancellationToken)
    {
        var party = await parties.FindByPublicIdAsync(companyId, publicId, cancellationToken);
        return party is null ? null : ToDto(party);
    }

    private static PartyDto ToDto(Domain.Party p) => new(p.PublicId, p.Code, p.Name, p.IsActive);
}
