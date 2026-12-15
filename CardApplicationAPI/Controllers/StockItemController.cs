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
    public class StockItemController : ControllerBase
    {
        private readonly IStockItemService _service;
        private readonly IExcelImportExportService _excelService;

        public StockItemController(IStockItemService service, IExcelImportExportService excelService)
        {
            _service = service;
            _excelService = excelService;
        }

        [HttpGet]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<StockItem>>>> GetAll(
            [FromQuery] PaginationParams pagination,
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            [FromQuery] string? inOut = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetAllAsync(pagination, search, status, inOut, sortBy, sortDir, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("import-template")]
        public IActionResult DownloadImportTemplate()
        {
            var file = _excelService.GenerateStockItemTemplate();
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
            var result = await _excelService.ImportStockItemsAsync(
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
            [FromQuery] string? status = null,
            [FromQuery] string? inOut = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _excelService.ExportStockItemsAsync(search, status, inOut, sortBy, sortDir, dateFilter);
            if (result.StatusCode != ApplicationActionStatusCodes.Success || result.ResultObject == null)
                return StatusCode((int)result.StatusCode, result);
            return File(result.ResultObject.Content, result.ResultObject.ContentType, result.ResultObject.FileName);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<InternalActionResult<StockItem?>>> GetById(int id)
        {
            var result = await _service.GetByIdAsync(id);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("by-party/{partyName}")]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<StockItem>>>> GetByPartyName(string partyName, [FromQuery] PaginationParams pagination)
        {
            var result = await _service.GetByPartyNameAsync(partyName, pagination);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("by-status/{status}")]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<StockItem>>>> GetByStatus(string status, [FromQuery] PaginationParams pagination)
        {
            var result = await _service.GetByStatusAsync(status, pagination);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("by-inout/{inOut}")]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<StockItem>>>> GetByInOut(string inOut, [FromQuery] PaginationParams pagination)
        {
            var result = await _service.GetByInOutAsync(inOut, pagination);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpPost]
        public async Task<ActionResult<InternalActionResult<StockItem>>> Create([FromBody] StockItem model)
        {
            var result = await _service.AddAsync(model);
            if (result.StatusCode != ApplicationActionStatusCodes.Success)
                return StatusCode((int)result.StatusCode, result);
            return CreatedAtAction(nameof(GetById), new { id = result.ResultObject?.Id }, result);
        }

        [HttpPut("{id}")]
        public async Task<ActionResult<InternalActionResult<bool>>> Update(int id, [FromBody] StockItem model)
        {
            if (id != model.Id)
                return BadRequest(FactoryResponse<bool>.CreateFail("Stock item ID mismatch.", ApplicationActionStatusCodes.BadRequest));

            var result = await _service.UpdateAsync(model);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpDelete("{id}")]
        public async Task<ActionResult<InternalActionResult<bool>>> Delete(int id)
        {
            var result = await _service.DeleteAsync(id);
            return StatusCode((int)result.StatusCode, result);
        }
    }
}
