using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CardApplicationAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ExcelImportsController : ControllerBase
    {
        private readonly IExcelImportExportService _excelService;

        public ExcelImportsController(IExcelImportExportService excelService)
        {
            _excelService = excelService;
        }

        [HttpGet]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<ExcelImportFileInfo>>>> GetAll(
            [FromQuery] PaginationParams pagination,
            [FromQuery] string? module = null,
            [FromQuery] string? search = null,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _excelService.GetImportHistoryAsync(pagination, module, search, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("{id:int}/download")]
        public async Task<IActionResult> Download(int id, CancellationToken cancellationToken)
        {
            var result = await _excelService.DownloadArchivedImportAsync(id, cancellationToken);
            if (result.StatusCode != ApplicationActionStatusCodes.Success || result.ResultObject == null)
                return StatusCode((int)result.StatusCode, result);
            return File(result.ResultObject.Content, result.ResultObject.ContentType, result.ResultObject.FileName);
        }
    }
}
