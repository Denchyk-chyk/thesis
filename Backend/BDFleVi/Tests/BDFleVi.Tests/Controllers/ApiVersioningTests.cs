using BDFleVi.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace BDFleVi.Tests.Controllers;

public sealed class ApiVersioningTests
{
    [Fact]
    public void PublicApiControllers_UseV1RoutePrefix()
    {
        var controllerTypes = new[]
        {
            typeof(AuthController),
            typeof(DatasetsController),
            typeof(VisualizationsController)
        };

        foreach (var controllerType in controllerTypes)
        {
            var route = Assert.Single(controllerType.GetCustomAttributes(typeof(RouteAttribute), inherit: false)
                .Cast<RouteAttribute>());

            Assert.StartsWith(ApiRoutes.V1 + "/", route.Template, StringComparison.Ordinal);
        }
    }
}
