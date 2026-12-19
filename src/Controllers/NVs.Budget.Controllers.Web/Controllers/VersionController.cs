using System.Reflection;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NVs.Budget.Controllers.Web.Utils;

namespace NVs.Budget.Controllers.Web.Controllers;

[AllowAnonymous]
[ApiVersion("0.1")]
[Route("api/v{version:apiVersion}/[controller]")]
[Produces("application/json")]
public class VersionController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(VersionResponse), 200)]
    public VersionResponse GetVersion()
    {
        var entryAssembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var version = AppVersion.Resolve(
            Environment.GetEnvironmentVariable(AppVersion.EnvironmentVariable),
            entryAssembly);
        return new VersionResponse(version);
    }
}

public record VersionResponse(string Version);
