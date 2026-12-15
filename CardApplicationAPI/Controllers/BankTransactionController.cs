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
    public class BankTransactionController : ControllerBase
    {
        private readonly IBankTransactionService _service;

        public BankTransactionController(IBankTransactionService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<BankTransaction>>>> GetAll(
            [FromQuery] PaginationParams pagination,
            [FromQuery] string? search = null,
            [FromQuery] string? transactionType = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetAllAsync(pagination, search, transactionType, sortBy, sortDir, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<InternalActionResult<BankTransaction?>>> GetById(int id)
        {
            var result = await _service.GetByIdAsync(id);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("account/{accountId:int}")]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<BankTransaction>>>> GetByAccountId(
            int accountId,
            [FromQuery] PaginationParams pagination,
            [FromQuery] string? search = null,
            [FromQuery] string? transactionType = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetByAccountIdAsync(accountId, pagination, search, transactionType, sortBy, sortDir, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpPost]
        public async Task<ActionResult<InternalActionResult<BankTransaction>>> Create([FromBody] BankTransaction model)
        {
            var result = await _service.AddAsync(model);
            if (result.StatusCode != ApplicationActionStatusCodes.Success)
                return StatusCode((int)result.StatusCode, result);
            return CreatedAtAction(nameof(GetById), new { id = result.ResultObject?.Id }, result);
        }

        [HttpPost("transfer")]
        public async Task<ActionResult<InternalActionResult<BankTransferResult>>> Transfer([FromBody] BankTransferRequest request)
        {
            var result = await _service.TransferAsync(request);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpPut("{id:int}")]
        public async Task<ActionResult<InternalActionResult<bool>>> Update(int id, [FromBody] BankTransaction model)
        {
            if (id != model.Id)
                return BadRequest(FactoryResponse<bool>.CreateFail("Bank transaction ID mismatch.", ApplicationActionStatusCodes.BadRequest));

            var result = await _service.UpdateAsync(model);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpDelete("{id:int}")]
        public async Task<ActionResult<InternalActionResult<bool>>> Delete(int id)
        {
            var result = await _service.DeleteAsync(id);
            return StatusCode((int)result.StatusCode, result);
        }
    }
}
