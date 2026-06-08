using System.Reflection;
using BDFleVi.Application.Security;
using BDFleVi.Controllers;
using Microsoft.AspNetCore.RateLimiting;

namespace BDFleVi.Tests.Security;

public sealed class RateLimitPolicyAttributeTests
{
    [Theory]
    [InlineData(typeof(AuthController), nameof(AuthController.Register), RateLimitPolicyNames.Auth)]
    [InlineData(typeof(AuthController), nameof(AuthController.Login), RateLimitPolicyNames.Auth)]
    [InlineData(typeof(AuthController), nameof(AuthController.Refresh), RateLimitPolicyNames.Auth)]
    [InlineData(typeof(DatasetsController), nameof(DatasetsController.Upload), RateLimitPolicyNames.Upload)]
    [InlineData(
        typeof(VisualizationsController),
        nameof(VisualizationsController.Create),
        RateLimitPolicyNames.VisualizationJobs)]
    public void MutatingEntryPoints_UseExpectedRateLimitPolicies(
        Type controllerType,
        string methodName,
        string expectedPolicyName)
    {
        var method = controllerType.GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.Public);

        Assert.NotNull(method);

        var attribute = method!.GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(expectedPolicyName, attribute!.PolicyName);
    }
}
