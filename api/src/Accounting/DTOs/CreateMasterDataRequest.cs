using Accounting.Domain.Enums;

namespace Accounting.DTOs;

/// <summary>Alta de un maestro simple de la empresa (centro de costo o tercero).</summary>
public sealed record CreateMasterDataRequest(string Code, string Name, string Actor);

public sealed record CreateVoucherTypeRequest(string Code, string Name, VoucherNumberingMode NumberingMode, string Actor);
