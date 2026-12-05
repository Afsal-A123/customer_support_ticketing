using FluentAssertions;
using HelpDesk360.Contracts.Common;
using HelpDesk360.Domain.Entities;

namespace HelpDesk360.ArchitectureTests;

public sealed class CleanArchitectureTests
{
    [Fact]
    public void Domain_ShouldNotDependOnOuterLayersOrFrameworks()
    {
        var domainReferences = typeof(Ticket).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .ToList();

        domainReferences.Should().NotContain(name =>
            name!.StartsWith("HelpDesk360.Application", StringComparison.Ordinal) ||
            name.StartsWith("HelpDesk360.Infrastructure", StringComparison.Ordinal) ||
            name.StartsWith("HelpDesk360.API", StringComparison.Ordinal) ||
            name.Contains("EntityFrameworkCore", StringComparison.Ordinal) ||
            name.Contains("AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Contracts_ShouldNotDependOnInternalApplicationLayers()
    {
        var contractReferences = typeof(RoleNames).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .ToList();

        contractReferences.Should().NotContain(name =>
            name!.StartsWith("HelpDesk360.Domain", StringComparison.Ordinal) ||
            name.StartsWith("HelpDesk360.Application", StringComparison.Ordinal) ||
            name.StartsWith("HelpDesk360.Infrastructure", StringComparison.Ordinal) ||
            name.StartsWith("HelpDesk360.API", StringComparison.Ordinal));
    }

    [Fact]
    public void Application_ShouldNotDependOnInfrastructureOrApi()
    {
        var appReferences = typeof(HelpDesk360.Application.DependencyInjection).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .ToList();

        appReferences.Should().NotContain(name =>
            name!.StartsWith("HelpDesk360.Infrastructure", StringComparison.Ordinal) ||
            name.StartsWith("HelpDesk360.API", StringComparison.Ordinal) ||
            name.Contains("EntityFrameworkCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Infrastructure_ShouldNotDependOnApi()
    {
        var infraReferences = typeof(HelpDesk360.Infrastructure.DependencyInjection).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name)
            .ToList();

        infraReferences.Should().NotContain(name =>
            name!.StartsWith("HelpDesk360.API", StringComparison.Ordinal));
    }
}
