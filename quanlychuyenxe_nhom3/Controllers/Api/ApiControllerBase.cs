using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Common;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected IActionResult FromServiceResult<T>(ServiceResult<T> result, bool isCreated = false)
    {
        if (result.IsSuccess)
        {
            var payload = new
            {
                success = true,
                message = result.Message,
                data = result.Data
            };

            return isCreated ? StatusCode(StatusCodes.Status201Created, payload) : Ok(payload);
        }

        var errorPayload = new
        {
            success = false,
            message = result.Message
        };

        return result.ErrorType switch
        {
            ServiceErrorType.NotFound => NotFound(errorPayload),
            ServiceErrorType.Conflict => Conflict(errorPayload),
            _ => BadRequest(errorPayload)
        };
    }
}
