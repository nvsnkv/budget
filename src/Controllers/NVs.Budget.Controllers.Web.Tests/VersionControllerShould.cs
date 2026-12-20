using System.Reflection;
using System.Reflection.Emit;
using FluentAssertions;
using NVs.Budget.Controllers.Web.Controllers;
using NVs.Budget.Controllers.Web.Utils;

namespace NVs.Budget.Controllers.Web.Tests;

public class VersionControllerShould
{
    [Fact]
    public void PreferEnvironmentOverrideOverAssemblyInformationalVersion()
    {
        var assembly = CreateAssembly(informationalVersion: "2026.12.6.0+1.Branch.main.Sha.abc", version: new Version(1, 0, 0, 0));

        AppVersion.Resolve("2026.12.8.1", assembly).Should().Be("2026.12.8.1");
    }

    [Fact]
    public void TrimSurroundingWhitespaceOfEnvironmentOverride()
    {
        var assembly = CreateAssembly(informationalVersion: null, version: new Version(1, 0, 0, 0));

        AppVersion.Resolve("  2026.12.8.1 \t", assembly).Should().Be("2026.12.8.1");
    }

    [Fact]
    public void FallThroughWhenEnvironmentOverrideIsWhitespaceOnly()
    {
        var assembly = CreateAssembly(informationalVersion: "2026.12.8.1+2.Branch.main.Sha.def", version: new Version(1, 0, 0, 0));

        AppVersion.Resolve("   ", assembly).Should().Be("2026.12.8.1");
    }

    [Fact]
    public void ReturnInformationalVersionTrimmedAtPlusKeepingPreReleasePart()
    {
        var assembly = CreateAssembly(informationalVersion: "2026.9.8-feat-x.1+3.Branch.feat-x.Sha.deadbeef", version: new Version(1, 0, 0, 0));

        AppVersion.Resolve(null, assembly).Should().Be("2026.9.8-feat-x.1");
    }

    [Fact]
    public void ReturnInformationalVersionOfTestAssemblyWithoutBuildMetadata()
    {
        var testAssembly = typeof(VersionControllerShould).Assembly;
        var informationalVersion = testAssembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            .Should().NotBeNull().And.Subject.As<AssemblyInformationalVersionAttribute>().InformationalVersion;
        var expected = informationalVersion.Split('+')[0].Trim();

        AppVersion.Resolve(null, testAssembly).Should().Be(expected);
        expected.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void FallBackToAssemblyNameVersionWhenInformationalVersionIsMissing()
    {
        var assembly = CreateAssembly(informationalVersion: null, version: new Version(9, 8, 7, 6));

        AppVersion.Resolve(null, assembly).Should().Be("9.8.7.6");
    }

    [Fact]
    public void FallBackToAssemblyNameVersionWhenInformationalVersionIsWhitespaceOnly()
    {
        var assembly = CreateAssembly(informationalVersion: "   ", version: new Version(9, 8, 7, 6));

        AppVersion.Resolve(null, assembly).Should().Be("9.8.7.6");
    }

    [Fact]
    public void ReturnNonUnknownVersionFromControllerAction()
    {
        var response = new VersionController().GetVersion();

        response.Version.Should().NotBeNullOrWhiteSpace();
        response.Version.Should().NotBe("unknown");
    }

    private static Assembly CreateAssembly(string? informationalVersion, Version? version)
    {
        var name = new AssemblyName($"VersionControllerShould_{Guid.NewGuid():N}")
        {
            Version = version
        };

        var builder = AssemblyBuilder.DefineDynamicAssembly(name, AssemblyBuilderAccess.Run);
        if (informationalVersion is not null)
        {
            var constructor = typeof(AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)])!;
            builder.SetCustomAttribute(new CustomAttributeBuilder(constructor, [informationalVersion]));
        }

        return builder;
    }
}
