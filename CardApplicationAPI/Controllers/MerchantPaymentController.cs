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
    public sealed class MerchantPaymentController(IMerchantPaymentService service) : ControllerBase
    {
        private readonly IMerchantPaymentService _service = service;

        /// <summary>Returns paginated merchant account summaries.</summary>
        [ProducesResponseType(typeof(InternalActionResult<PaginatedResult<MerchantPaymentSummary>>), StatusCodes.Status200OK)]
        [HttpGet("summary")]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<MerchantPaymentSummary>>>> GetSummaries(
            [FromQuery] PaginationParams pagination,
            CancellationToken cancellationToken)
        {
            var result = await _service.GetSummariesAsync(pagination, cancellationToken);
            return StatusCode((int)result.StatusCode, result);
        }

        /// <summary>Returns the classified card swipes for one merchant.</summary>
        [ProducesResponseType(typeof(InternalActionResult<PaginatedResult<CardInfo>>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(InternalActionResult<PaginatedResult<CardInfo>>), StatusCodes.Status400BadRequest)]
        [HttpGet("transactions")]
        public async Task<ActionResult<InternalActionResult<PaginatedResult<CardInfo>>>> GetTransactions(
            [FromQuery] string? merchantName,
            [FromQuery] PaginationParams pagination,
            CancellationToken cancellationToken)
        {
            var result = await _service.GetTransactionsAsync(merchantName, pagination, cancellationToken);
            return StatusCode((int)result.StatusCode, result);
        }

        /// <summary>Settles all currently pending merchant amounts in full.</summary>
        [ProducesResponseType(typeof(InternalActionResult<MerchantPaymentSummary>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(InternalActionResult<MerchantPaymentSummary>), StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(InternalActionResult<MerchantPaymentSummary>), StatusCodes.Status409Conflict)]
        [ProducesResponseType(typeof(InternalActionResult<MerchantPaymentSummary>), StatusCodes.Status400BadRequest)]
        [HttpPatch("mark-paid")]
        [Authorize(Roles = "Admin,Master")]
        public async Task<ActionResult<InternalActionResult<MerchantPaymentSummary>>> MarkPaid(
            [FromQuery] string? merchantName,
            CancellationToken cancellationToken)
        {
            var result = await _service.SettleAllPendingAsync(merchantName, cancellationToken);
            return StatusCode((int)result.StatusCode, result);
        }
    }
}
