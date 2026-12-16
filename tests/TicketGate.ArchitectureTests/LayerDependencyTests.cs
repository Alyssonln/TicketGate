using System.Reflection;
using NetArchTest.Rules;

namespace TicketGate.ArchitectureTests;

/// <summary>The dependency rule of the Clean Architecture (ADR 0001): dependencies only point inwards.</summary>
public sealed class LayerDependencyTests
{
    private const string Domain = "TicketGate.Domain";
    private const string Application = "TicketGate.Application";
    private const string Infrastructure = "TicketGate.Infrastructure";
    private const string Api = "TicketGate.Api";

    [Fact]
    public void Domain_depends_on_nothing_but_the_base_class_library()
    {
        var result = Types.InAssembly(Load(Domain))
            .Should().OnlyHaveDependenciesOn("System", "Microsoft.CodeAnalysis", Domain)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Domain_does_not_reference_any_other_project_or_package()
    {
        var references = Load(Domain).GetReferencedAssemblies().Select(a => a.Name);

        references.ShouldAllBe(name => name == "System.Runtime" || name!.StartsWith("System.", StringComparison.Ordinal));
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_api()
    {
        var result = Types.InAssembly(Load(Application))
            .ShouldNot().HaveDependencyOnAny(Infrastructure, Api, "Microsoft.EntityFrameworkCore", "Npgsql", "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_api()
    {
        var result = Types.InAssembly(Load(Infrastructure))
            .ShouldNot().HaveDependencyOn(Api)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(Describe(result));
    }

    private static Assembly Load(string name) => Assembly.Load(new AssemblyName(name));

    private static string Describe(NetArchTest.Rules.TestResult result) =>
        "Offending types: " + string.Join(", ", result.FailingTypeNames ?? []);
}
