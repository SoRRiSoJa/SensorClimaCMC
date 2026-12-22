using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.API.Infrastructure;

/// <summary>Converte <see cref="Result"/> em respostas HTTP (RFC 9457 ProblemDetails nas falhas).</summary>
public static class ResultExtensions
{
    public static IActionResult ToActionResult<T>(this Result<T> result, ControllerBase controller) =>
        result.IsSuccess ? controller.Ok(result.Value) : result.Error.ToProblem(controller);

    public static IActionResult ToNoContent(this Result result, ControllerBase controller) =>
        result.IsSuccess ? controller.NoContent() : result.Error.ToProblem(controller);

    public static IActionResult ToCreated<T>(this Result<T> result, ControllerBase controller, string actionName, Func<T, object> routeValues) =>
        result.IsSuccess
            ? controller.CreatedAtAction(actionName, routeValues(result.Value), result.Value)
            : result.Error.ToProblem(controller);

    public static int StatusCode(this Error error) => error.Type switch
    {
        ErrorType.Validation => StatusCodes.Status400BadRequest,
        ErrorType.NotFound => StatusCodes.Status404NotFound,
        ErrorType.Conflict => StatusCodes.Status409Conflict,
        ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status422UnprocessableEntity
    };

    public static IActionResult ToProblem(this Error error, ControllerBase controller)
    {
        var status = error.StatusCode();
        ProblemDetails problem;
        if (error.Details is { Count: > 0 } details)
        {
            problem = new ValidationProblemDetails(details.ToDictionary(k => k.Key, v => v.Value)) { Title = error.Message };
        }
        else
        {
            problem = new ProblemDetails { Title = error.Message };
        }
        problem.Status = status;
        problem.Type = $"https://httpstatuses.io/{status}";
        problem.Instance = controller.HttpContext.Request.Path;
        problem.Extensions["code"] = error.Code;
        problem.Extensions["traceId"] = controller.HttpContext.TraceIdentifier;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
