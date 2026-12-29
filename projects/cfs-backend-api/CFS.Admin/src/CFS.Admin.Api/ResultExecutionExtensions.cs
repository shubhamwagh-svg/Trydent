using Ardalis.Result;

namespace CFS.Admin.Api;

public static class ResultExecutionExtensions
{
    public static Task ExecuteResultAsync(
        this HttpContext httpContext,
        Ardalis.Result.IResult result)
    {
        Microsoft.AspNetCore.Http.IResult httpResult = result.Status switch
        {
            ResultStatus.Ok =>
                result.GetValue() is null
                    ? Results.Ok()
                    : Results.Ok(result.GetValue()),

            ResultStatus.Created =>
                Results.Created(
                    result.Location ?? string.Empty,
                    result.GetValue()),

            ResultStatus.NoContent =>
                Results.NoContent(),

            ResultStatus.Invalid =>
                Results.ValidationProblem(
                    result.ValidationErrors
                        .GroupBy(x => x.Identifier ?? string.Empty)
                        .ToDictionary(
                            g => g.Key,
                            g => g.Select(x => x.ErrorMessage).ToArray())),

            ResultStatus.NotFound =>
                Results.NotFound(new
                {
                    errors = result.Errors
                }),

            ResultStatus.Unauthorized =>
                Results.Json(
                    new
                    {
                        errors = result.Errors
                    },
                    statusCode: StatusCodes.Status401Unauthorized),

            ResultStatus.Forbidden =>
                Results.Json(
                    new
                    {
                        errors = result.Errors
                    },
                    statusCode: StatusCodes.Status403Forbidden),

            ResultStatus.Conflict =>
                Results.Conflict(new
                {
                    errors = result.Errors
                }),

            ResultStatus.Error =>
                Results.Problem(
                    detail: string.Join(", ", result.Errors),
                    statusCode: StatusCodes.Status422UnprocessableEntity),

            ResultStatus.CriticalError =>
                Results.Problem(
                    detail: string.Join(", ", result.Errors),
                    statusCode: StatusCodes.Status500InternalServerError),

            ResultStatus.Unavailable =>
                Results.Problem(
                    detail: string.Join(", ", result.Errors),
                    statusCode: StatusCodes.Status503ServiceUnavailable),

            _ =>
                Results.Problem(
                    detail: "An unexpected result status was returned.",
                    statusCode: StatusCodes.Status500InternalServerError)
        };

        return httpResult.ExecuteAsync(httpContext);
    }
}