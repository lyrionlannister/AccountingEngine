using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json.Serialization;
using Accounting.Domain.Enums;
using Accounting.DTOs;
using Accounting.Services;
using Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared;

namespace Api.Controllers;

[ApiController]
[Authorize]
[Tags("Voucher Types")]
[Route("api/companies/{companyPublicId:guid}/voucher-types")]
public sealed class VoucherTypesController(ICurrentCompanyContext currentCompany, VoucherTypesService voucherTypes) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<VoucherTypeDto>>> Get(
        [FromQuery] bool? isActive, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken cancellationToken)
    {
        var (validatedPage, validatedPageSize) = PaginationRequest.Validate(page, pageSize);

        var (items, totalItems) = await voucherTypes.ListAsync(
            currentCompany.CompanyId, isActive, validatedPage, validatedPageSize, cancellationToken);

        return Ok(new PagedResult<VoucherTypeDto>(items, validatedPage, validatedPageSize, totalItems));
    }

    [HttpGet("{publicId:guid}")]
    public async Task<ActionResult<VoucherTypeDto>> GetByPublicId(Guid publicId, CancellationToken cancellationToken)
    {
        var dto = await voucherTypes.GetByPublicIdAsync(currentCompany.CompanyId, publicId, cancellationToken);
        return dto is null ? NotFoundProblem() : Ok(dto);
    }

    /// <summary>Alta de un tipo de comprobante en la empresa. Solo rol Admin.</summary>
    [HttpPost]
    public async Task<ActionResult<VoucherTypeDto>> Post(Guid companyPublicId, [FromBody] CreateVoucherTypeBody body, CancellationToken cancellationToken)
    {
        var dto = await voucherTypes.CreateAsync(currentCompany.CompanyId, new CreateVoucherTypeRequest(body.Code, body.Name, body.NumberingMode!.Value, ActorFromToken()), cancellationToken);
        return CreatedAtAction(nameof(GetByPublicId), new { companyPublicId, publicId = dto.PublicId }, dto);
    }

    /// <summary>Edita nombre y numeración (el código no cambia; con comprobantes la numeración queda fija). Solo rol Admin.</summary>
    [HttpPut("{publicId:guid}")]
    public async Task<ActionResult<VoucherTypeDto>> Put(Guid publicId, [FromBody] UpdateVoucherTypeBody body, CancellationToken cancellationToken) =>
        Ok(await voucherTypes.UpdateAsync(currentCompany.CompanyId, publicId,
            new UpdateVoucherTypeRequest(body.Name, body.NumberingMode!.Value, ActorFromToken()), cancellationToken));

    /// <summary>Desactiva el tipo si no tiene borradores vivos. Solo rol Admin.</summary>
    [HttpPost("{publicId:guid}/deactivation")]
    public async Task<ActionResult<VoucherTypeDto>> Deactivate(Guid publicId, CancellationToken cancellationToken) =>
        Ok(await voucherTypes.DeactivateAsync(currentCompany.CompanyId, publicId, ActorFromToken(), cancellationToken));

    /// <summary>Reactiva el tipo de comprobante. Solo rol Admin.</summary>
    [HttpPost("{publicId:guid}/activation")]
    public async Task<ActionResult<VoucherTypeDto>> Activate(Guid publicId, CancellationToken cancellationToken) =>
        Ok(await voucherTypes.ActivateAsync(currentCompany.CompanyId, publicId, ActorFromToken(), cancellationToken));

    public sealed record UpdateVoucherTypeBody(
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [MaxLength(200, ErrorMessage = "El nombre admite como máximo 200 caracteres.")]
        string Name,
        [Required(ErrorMessage = "El modo de numeración es obligatorio.")]
        [EnumDataType(typeof(VoucherNumberingMode), ErrorMessage = "El modo de numeración no es válido.")]
        [property: JsonConverter(typeof(JsonStringEnumConverter<VoucherNumberingMode>))]
        VoucherNumberingMode? NumberingMode);

    public sealed record CreateVoucherTypeBody(
        [Required(ErrorMessage = "El código es obligatorio.")]
        [MaxLength(50, ErrorMessage = "El código admite como máximo 50 caracteres.")]
        string Code,
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [MaxLength(200, ErrorMessage = "El nombre admite como máximo 200 caracteres.")]
        string Name,
        [Required(ErrorMessage = "El modo de numeración es obligatorio.")]
        [EnumDataType(typeof(VoucherNumberingMode), ErrorMessage = "El modo de numeración no es válido.")]
        [property: JsonConverter(typeof(JsonStringEnumConverter<VoucherNumberingMode>))]
        VoucherNumberingMode? NumberingMode);

    private string ActorFromToken() => User.FindFirstValue(JwtRegisteredClaimNames.Sub)!;

    private ObjectResult NotFoundProblem() => new(new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Tipo de comprobante no encontrado"
    })
    {
        StatusCode = StatusCodes.Status404NotFound
    };
}
