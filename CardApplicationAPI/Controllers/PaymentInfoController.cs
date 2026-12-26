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
    public class PaymentInfoController : ControllerBase
    {
        private readonly IPaymentInfoService _service;

        public PaymentInfoController(IPaymentInfoService service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<PaymentInfo>>>> GetAll(
            [FromQuery] PaginationParams pagination,
            [FromQuery] string? partyName,
            [FromQuery] string? status,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetAllAsync(pagination, partyName, status, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("analytics")]
        public async Task<ActionResult<InternalActionResult<PartyAnalyticsResponse>>> GetAnalytics(
            [FromQuery] PaginationParams pagination,
            [FromQuery] string? search = null,
            [FromQuery] string? status = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] int topCount = 5,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetAnalyticsAsync(pagination, search, status, sortBy, sortDir, topCount, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<InternalActionResult<PartyPaymentDetail>>> GetDetail(
            int id,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetDetailAsync(id, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("{id:int}/transactions")]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<CardInfo>>>> GetTransactions(
            int id,
            [FromQuery] PaginationParams pagination,
            [FromQuery] string? search = null,
            [FromQuery] bool? isSettled = null,
            [FromQuery] bool? limitUsed = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] string? sortDir = null,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetTransactionsAsync(id, pagination, search, isSettled, limitUsed, sortBy, sortDir, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpGet("{id:int}/history")]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<PartyPaymentHistoryItem>>>> GetHistory(
            int id,
            [FromQuery] PaginationParams pagination,
            [FromQuery] DateFilterParams? dateFilter = null)
        {
            var result = await _service.GetHistoryAsync(id, pagination, dateFilter);
            return StatusCode((int)result.StatusCode, result);
        }

        [HttpPatch("{id}/mark-paid")]
        [Authorize(Roles = "Admin,Master")]
        public async Task<ActionResult<InternalActionResult<PaymentInfo>>> MarkPaid(
            int id,
            CancellationToken cancellationToken)
        {
            if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                return Unauthorized(FactoryResponse<PaymentInfo>.CreateFail("Authenticated user is invalid.", ApplicationActionStatusCodes.Unauthorized));

            var result = await _service.MarkPaidAsync(id, userId, User.Identity?.Name ?? string.Empty, cancellationToken);
            return StatusCode((int)result.StatusCode, result);
        }
    }
}
