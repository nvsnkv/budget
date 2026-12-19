using System.Reflection;

namespace NVs.Budget.Controllers.Web.Utils;

/// <summary>
/// Resolves the application version served by the version endpoint.
/// </summary>
/// <remarks>
/// Released images are stamped with the version known to the release pipeline (see the
/// release scripts and the server Dockerfile) via the APP_VERSION environment variable -
/// this is the authoritative source, as GitVersion only understands 3-part tags and
/// cannot see 4-part build versions like 2026.12.8.1. Locally built binaries fall back
/// to the GitVersion-derived assembly metadata.
/// </remarks>
internal static class AppVersion
{
    public const string EnvironmentVariable = "APP_VERSION";

    public static string Resolve(string? envOverride, Assembly assembly)
    {
        var stampedVersion = envOverride?.Trim();
        if (!string.IsNullOrEmpty(stampedVersion))
        {
            return stampedVersion;
        }

        var informationalVersion = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion?
            .Trim();

        if (!string.IsNullOrEmpty(informationalVersion))
        {
            // GitVersion appends build metadata after '+' (e.g. "2026.9.8-feat-x.1+3.Branch.main.Sha.abc");
            // keep the version with its pre-release part, drop the metadata
            var version = informationalVersion.Split('+')[0].Trim();
            if (!string.IsNullOrEmpty(version))
            {
                return version;
            }
        }

        return assembly.GetName().Version?.ToString() ?? "unknown";
    }
}
