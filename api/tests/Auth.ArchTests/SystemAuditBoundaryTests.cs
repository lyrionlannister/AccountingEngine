using System.Reflection;
using Auth.Services;
using NetArchTest.Rules;

namespace Auth.ArchTests;

public class SystemAuditBoundaryTests
{
    private static readonly Assembly ModuleAssembly = Assembly.Load("Auth");

    [Fact]
    public void Models_Should_Not_Depend_On_EntityFrameworkCore_Or_Npgsql()
    {
        var result = Types.InAssembly(ModuleAssembly)
            .That().ResideInNamespace("Auth.Models")
            .Should().NotHaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Npgsql")
            .GetResult();

        Assert.True(result.IsSuccessful, ArchTestResult.Describe(result));
    }

    [Fact]
    public void SystemAuditReadRepository_Only_Exposes_Reads()
    {
        var methods = typeof(ISystemAuditReadRepository).GetMethods();

        Assert.All(methods, m => Assert.StartsWith("List", m.Name));
    }
}
