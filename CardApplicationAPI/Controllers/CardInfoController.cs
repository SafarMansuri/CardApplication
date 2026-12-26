using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CardApplicationAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class CardInfoController : ControllerBase
    {
        private readonly ICardInfoService _service;
        private readonly IExcelImportExportService _excelService;

        public CardInfoController(ICardInfoService service, IExcelImportExportService excelService)
        {
            _service = service;
            _excelService = excelService;
        }

        // ✅ GET: api/CardInfo
        [HttpGet]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<CardInfo>>>> GetAll(
            [FromQuery] PaginationParams pagination,
            [FromQuery] string? search = null,
            [FromQuery] bool? isSettled = null,
            [FromQuery] bool? limitUsed = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetAllAsync(pagination, search, isSettled, limitUsed, sortBy, sortDir, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("import-template")]
        public IActionResult DownloadImportTemplate()
        {
            var file = _excelService.GenerateCardInfoTemplate();
            return File(file.Content, file.ContentType, file.FileName);
        }

        [HttpPost("import")]
        [Consumes("multipart/form-data")]
        public async Task<ActionResult<InternalActionResult<ExcelImportResult>>> ImportExcel(IFormFile? file, CancellationToken cancellationToken)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Unauthorized(FactoryResponse<ExcelImportResult>.CreateFail("Authenticated user is invalid.", ApplicationActionStatusCodes.Unauthorized));

            if (file == null || file.Length == 0)
                return BadRequest(FactoryResponse<ExcelImportResult>.CreateFail("An Excel (.xlsx) file is required.", ApplicationActionStatusCodes.ValidationFailed));

            await using var ms = new MemoryStream();
            await file.CopyToAsync(ms, cancellationToken);
            var result = await _excelService.ImportCardInfoAsync(
                file.FileName,
                ms.ToArray(),
                userId,
                User.Identity?.Name ?? string.Empty,
                cancellationToken);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("export")]
        public async Task<IActionResult> ExportExcel(
            [FromQuery] string? search = null,
            [FromQuery] bool? isSettled = null,
            [FromQuery] bool? limitUsed = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _excelService.ExportCardInfoAsync(search, isSettled, limitUsed, sortBy, sortDir, dateFilter);
            if (result.StatusCode != ApplicationActionStatusCodes.Success || result.ResultObject == null)
                return StatusCode((int)result.StatusCode, result);
            return File(result.ResultObject.Content, result.ResultObject.ContentType, result.ResultObject.FileName);
        }

        // ✅ GET: api/CardInfo/{id}
        [HttpGet("{id:int}")]
        public async Task<ActionResult<InternalActionResult<CardInfo?>>> GetById(int id)
        {
            var result = await _service.GetByIdAsync(id);

            return StatusCode((int)result.StatusCode, result);
        }

        // ✅ POST: api/CardInfo
        [HttpPost]
        public async Task<ActionResult<InternalActionResult<CardInfo>>> Create([FromBody] CardInfo user)
        {
            var result = await _service.AddAsync(user);
            if (result.StatusCode != ApplicationActionStatusCodes.Success)
                return StatusCode((int)result.StatusCode, result);
            return CreatedAtAction(nameof(GetById), new { id = result.ResultObject?.Id }, result);
        }

        // ✅ PUT: api/CardInfo/{id}
        [HttpPut("{id}")]
        public async Task<ActionResult<InternalActionResult<bool>>> Update(int id, [FromBody] CardInfo user)
        {
            if (id != user.Id)
                return BadRequest(FactoryResponse<bool>.CreateFail("Card info ID mismatch.", ApplicationActionStatusCodes.BadRequest));

            var result = await _service.UpdateAsync(user);
            return StatusCode((int)result.StatusCode, result);
        }

        // ✅ DELETE: api/CardInfo/{id}
        [HttpDelete("{id}")]
        public async Task<ActionResult<InternalActionResult<bool>>> Delete(int id)
        {
            var result = await _service.DeleteAsync(id);
            return StatusCode((int)result.StatusCode, result);
        }

        /// <summary>Marks one full direct-to-party merchant swipe as paid by the party.</summary>
        [ProducesResponseType(typeof(InternalActionResult<CardInfo?>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(InternalActionResult<CardInfo?>), StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(InternalActionResult<CardInfo?>), StatusCodes.Status409Conflict)]
        [HttpPatch("{id:int}/mark-party-paid-directly")]
        [Authorize(Roles = "Admin,Master")]
        public async Task<ActionResult<InternalActionResult<CardInfo?>>> MarkPartyPaidDirectly(
            int id,
            CancellationToken cancellationToken)
        {
            var result = await _service.MarkPartyPaidDirectlyAsync(id, cancellationToken);
            return StatusCode((int)result.StatusCode, result);
        }
    }
}
