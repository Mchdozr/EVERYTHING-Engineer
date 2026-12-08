using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.EInvoice.Security;
using EstokDemo.API.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EstokDemo.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class CompanyProfileController : ControllerBase
{
    private readonly ICompanyProfileRepository _repo;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IEInvoiceGatewayFactory _gatewayFactory;
    private readonly ICredentialProtector _credentialProtector;
    private readonly ILogger<CompanyProfileController> _logger;

    public CompanyProfileController(
        ICompanyProfileRepository repo,
        IUnitOfWork unitOfWork,
        IEInvoiceGatewayFactory gatewayFactory,
        ICredentialProtector credentialProtector,
        ILogger<CompanyProfileController> logger)
    {
        _repo = repo;
        _unitOfWork = unitOfWork;
        _gatewayFactory = gatewayFactory;
        _credentialProtector = credentialProtector;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        if (!User.HasPermission(p => p.CanManageCompanyProfile))
            return Forbid();

        var profile = await _repo.GetActiveAsync();
        if (profile == null)
            return Ok(new CompanyProfileDto());

        return Ok(MapToDto(profile));
    }

    /// <summary>GÜV-17: aydınlatma metni için veri sorumlusu kimliği (faturada da yer alan bilgiler).</summary>
    [HttpGet("summary")]
    public async Task<ActionResult<CompanyProfileSummaryDto>> GetSummary()
    {
        var profile = await _repo.GetActiveAsync();
        if (profile == null)
            return Ok(new CompanyProfileSummaryDto());

        var address = string.Join(", ", new[]
            {
                string.Join(" ", new[] { profile.StreetName, profile.BuildingNumber }.Where(p => !string.IsNullOrWhiteSpace(p))),
                profile.CitySubdivision,
                string.Join(" ", new[] { profile.PostalZone, profile.City }.Where(p => !string.IsNullOrWhiteSpace(p))),
                profile.Country
            }
            .Where(part => !string.IsNullOrWhiteSpace(part)));

        return Ok(new CompanyProfileSummaryDto
        {
            CompanyTitle = profile.CompanyTitle,
            TaxNumber = profile.TaxNumber,
            TaxOffice = profile.TaxOffice,
            Address = address
        });
    }

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] UpdateCompanyProfileRequest request)
    {
        if (!User.HasPermission(p => p.CanManageCompanyProfile))
            return Forbid();

        var existing = await _repo.GetActiveAsync();
        bool isNew = existing == null;

        if (isNew)
            existing = new CompanyProfile();

        existing.TaxNumber = request.TaxNumber;
        existing.CompanyTitle = request.CompanyTitle;
        existing.TaxOffice = request.TaxOffice;
        existing.StreetName = request.StreetName;
        existing.BuildingNumber = request.BuildingNumber;
        existing.CitySubdivision = request.CitySubdivision;
        existing.City = request.City;
        existing.PostalZone = request.PostalZone;
        existing.EInvoiceIntegrator = request.EInvoiceIntegrator;
        existing.SenderAlias = request.SenderAlias;
        existing.GatewayBaseUrl = request.GatewayBaseUrl;
        existing.IsProduction = request.IsProduction;
        existing.InvoiceSeriesPrefix = request.InvoiceSeriesPrefix;
        existing.UpdatedAt = DateTime.UtcNow;

        if (!string.IsNullOrEmpty(request.Username))
            existing.EncryptedUsername = _credentialProtector.Protect(request.Username);
        if (!string.IsNullOrEmpty(request.Password))
            existing.EncryptedPassword = _credentialProtector.Protect(request.Password);
        if (!string.IsNullOrEmpty(request.ApiKey))
            existing.EncryptedApiKey = _credentialProtector.Protect(request.ApiKey);

        if (isNew)
            await _repo.AddAsync(existing);
        else
            await _repo.UpdateAsync(existing);

        await _unitOfWork.SaveChangesAsync();

        return Ok(MapToDto(existing));
    }

    [HttpPost("test-connection")]
    public async Task<IActionResult> TestConnection()
    {
        if (!User.HasPermission(p => p.CanManageCompanyProfile))
            return Forbid();

        var profile = await _repo.GetActiveAsync();
        if (profile == null)
            return UnprocessableEntity(new { error = "Şirket profili yapılandırılmamış." });

        var credentials = new GatewayCredentials(
            profile.EncryptedUsername != null ? _credentialProtector.Unprotect(profile.EncryptedUsername) : null,
            profile.EncryptedPassword != null ? _credentialProtector.Unprotect(profile.EncryptedPassword) : null,
            profile.EncryptedApiKey != null ? _credentialProtector.Unprotect(profile.EncryptedApiKey) : null,
            profile.GatewayBaseUrl,
            profile.TaxNumber,
            profile.SenderAlias,
            profile.IsProduction);

        var gateway = _gatewayFactory.Create(profile.EInvoiceIntegrator, credentials);
        var result = await gateway.TestConnectionAsync(CancellationToken.None);

        return Ok(result);
    }

    private static CompanyProfileDto MapToDto(CompanyProfile p) => new()
    {
        Id = p.Id,
        TaxNumber = p.TaxNumber,
        CompanyTitle = p.CompanyTitle,
        TaxOffice = p.TaxOffice,
        StreetName = p.StreetName,
        BuildingNumber = p.BuildingNumber,
        CitySubdivision = p.CitySubdivision,
        City = p.City,
        PostalZone = p.PostalZone,
        Country = p.Country,
        EInvoiceIntegrator = p.EInvoiceIntegrator,
        SenderAlias = p.SenderAlias,
        GatewayBaseUrl = p.GatewayBaseUrl,
        IsProduction = p.IsProduction,
        InvoiceSeriesPrefix = p.InvoiceSeriesPrefix,
        IsActive = p.IsActive
    };
}
