using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using StudySpot.Controllers;
using StudySpot.Models;
using StudySpot.Tests.Infrastructure;

namespace StudySpot.Tests.Controllers;

[TestFixture]
[Category("Unit")]
public class HomeControllerTests
{
    private DefaultHttpContext httpContext = null!;
    private HomeController controller = null!;

    [SetUp]
    public void SetUp()
    {
        httpContext = new DefaultHttpContext();
        controller = new HomeController(new StubStudySessionService())
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    [TearDown]
    public void TearDown() => controller.Dispose();

    [TestCase(400, "BadRequest")]
    [TestCase(404, "NotFound")]
    [TestCase(405, "BadRequest")]
    [TestCase(500, "Error")]
    [TestCase(503, "Error")]
    public void Status_ForFailedRequest_ShowsThePageAndKeepsTheCode(int statusCode, string viewName)
    {
        httpContext.Features.Set<IStatusCodeReExecuteFeature>(new StatusCodeReExecuteFeature());
        httpContext.Response.StatusCode = statusCode;

        var result = controller.Status() as ViewResult;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result?.ViewName, Is.EqualTo(viewName));
            Assert.That(httpContext.Response.StatusCode, Is.EqualTo(statusCode));
        }
    }

    [Test]
    public void Status_WhenOpenedDirectly_ReturnsNotFound()
    {
        var result = controller.Status() as ViewResult;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result?.ViewName, Is.EqualTo("NotFound"));
            Assert.That(httpContext.Response.StatusCode, Is.EqualTo(404));
        }
    }

    [Test]
    public void Error_AfterAnException_ShowsOnlyAReference()
    {
        httpContext.Features.Set<IExceptionHandlerFeature>(
            new ExceptionHandlerFeature { Error = new InvalidOperationException("secret detail") });
        httpContext.Response.StatusCode = 500;
        httpContext.TraceIdentifier = "trace-1";

        var result = controller.Error() as ViewResult;

        var model = result?.Model as ErrorViewModel;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(result?.ViewName, Is.EqualTo("Error"));
            Assert.That(model?.RequestId, Is.EqualTo("trace-1"));
            Assert.That(httpContext.Response.StatusCode, Is.EqualTo(500));
        }
    }

    [Test]
    public void Error_WhenOpenedDirectly_ReturnsNotFound()
    {
        var result = controller.Error() as ViewResult;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result?.ViewName, Is.EqualTo("NotFound"));
            Assert.That(httpContext.Response.StatusCode, Is.EqualTo(404));
        }
    }
}
