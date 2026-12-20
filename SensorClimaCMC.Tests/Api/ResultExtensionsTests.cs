using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SensorClimaCMC.API.Infrastructure;
using SensorClimaCMC.Domain.Common;

namespace SensorClimaCMC.Tests.Api;

public class ResultExtensionsTests
{
    private sealed class TestController : ControllerBase;

    private static TestController Controller() =>
        new() { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

    [Theory]
    [InlineData(ErrorType.Validation, 400)]
    [InlineData(ErrorType.NotFound, 404)]
    [InlineData(ErrorType.Conflict, 409)]
    [InlineData(ErrorType.Failure, 422)]
    public void Erros_viram_ProblemDetails_com_status_correto(ErrorType type, int status)
    {
        var result = Result.Failure<int>(new Error("X.Code", "mensagem", type)).ToActionResult(Controller());

        var obj = result.ShouldBeOfType<ObjectResult>();
        obj.StatusCode.ShouldBe(status);
        var problem = obj.Value.ShouldBeAssignableTo<ProblemDetails>()!;
        problem.Title.ShouldBe("mensagem");
        problem.Extensions["code"].ShouldBe("X.Code");
    }

    [Fact]
    public void Sucesso_vira_200() =>
        Result.Success(42).ToActionResult(Controller()).ShouldBeOfType<OkObjectResult>().Value.ShouldBe(42);
}
