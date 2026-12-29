using Accounting.Domain.Enums;

namespace Accounting.DTOs;

/// <summary>
/// Edición de un maestro simple (centro de costo o tercero). El código no se edita: identifica al registro
/// en los libros ya emitidos; si el código quedó mal, se desactiva y se crea otro.
/// </summary>
public sealed record UpdateMasterDataRequest(string Name, string Actor);

/// <summary>Edición de un tipo de comprobante. El código no se edita, igual que en los demás maestros.</summary>
public sealed record UpdateVoucherTypeRequest(string Name, VoucherNumberingMode NumberingMode, string Actor);

/// <summary>
/// Edición de una cuenta del PUC. El código no se edita. Con movimientos registrados solo cambian el nombre
/// y las exigencias por movimiento; naturaleza, tipo, agrupación y si admite movimientos quedan fijos.
/// </summary>
public sealed record UpdateAccountRequest(
    string Name,
    AccountNature Nature,
    AccountType Type,
    Guid? ParentPublicId,
    bool AllowsPosting,
    bool RequiresCostCenter,
    bool RequiresParty,
    string Actor);
