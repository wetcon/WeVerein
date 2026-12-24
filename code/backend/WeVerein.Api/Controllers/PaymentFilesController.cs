using WeVerein.Api.Security;
using WeVerein.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WeVerein.Api.Controllers;

/// <summary>Stellt erzeugte SEPA-XML-Zahlungsdateien zum geschützten Download bereit.</summary>
[ApiController]
[Authorize(Policy = "FinanceRead")]
[Route("api/payment-files")]
public sealed class PaymentFilesController(IContributionRunService runs) : ControllerBase
{
    /// <summary>Lädt eine erzeugte Lastschriftdatei der eigenen Organisation herunter.</summary>
    [HttpGet("{paymentFileId:guid}/download")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(Guid paymentFileId, CancellationToken cancellationToken)
    {
        if (!AdministratorScope.TryGet(User, out var organizationId, out _)) return Forbid();
        var file = await runs.GetPaymentFileAsync(organizationId, paymentFileId, cancellationToken);
        if (file is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        return File(file.Data, file.ContentType, file.FileName);
    }
}
