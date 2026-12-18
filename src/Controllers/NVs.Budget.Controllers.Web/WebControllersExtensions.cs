using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Asp.Versioning;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi.Models;
using NVs.Budget.Controllers.Web.Filters;
using NVs.Budget.Controllers.Web.Formatters;
using NVs.Budget.Controllers.Web.Middleware;
using NVs.Budget.Controllers.Web.Utils;
using Swashbuckle.AspNetCore.SwaggerGen;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

[assembly: ApiController]
[assembly: InternalsVisibleTo("NVs.Budget.Controllers.Web.Tests")]

namespace NVs.Budget.Controllers.Web;

public static class WebControllersExtensions
{
    public static IServiceCollection AddWebControllers(this IServiceCollection services)
    {
        services.AddSingleton(new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build());

        
        services.AddScoped<MoneyMapper>();
        services.AddScoped<BudgetMapper>();
        services.AddScoped<FileReadingSettingsMapper>();
        services.AddScoped<OperationMapper>();
        services.AddScoped<LogbookMapper>();
        services.AddScoped<TransferMapper>();
        services.AddScoped<ForecastMapper>();
        services.AddScoped<RangeBuilder>();
        services.AddScoped<IDemoBudgetGenerator, DemoBudgetGenerator>();
        
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(o =>
        {
            o.SwaggerDoc("v0.1", new OpenApiInfo { Title = "Budget API", Version = "v0.1" });
            o.DocInclusionPredicate((docName, apiDesc) =>
            {
                if (!apiDesc.TryGetMethodInfo(out MethodInfo methodInfo))
                    return false;
                var versions = methodInfo.DeclaringType!
                    .GetCustomAttributes(true)
                    .OfType<ApiVersionAttribute>()
                    .SelectMany(attr => attr.Versions);
                var versionMatched = versions.Any(v => $"v{v}" == docName);
                if (versionMatched)
                {
                    if (apiDesc.RelativePath?.StartsWith("api/v{version}/") == true)
                    {
                        apiDesc.RelativePath = apiDesc.RelativePath.Replace("api/v{version}/", $"api/{docName}/");
                        var versionParam = apiDesc.ParameterDescriptions
                            .SingleOrDefault(p => p.Name == "version" && p.Source.Id == "Path");
                        if (versionParam != null)
                            apiDesc.ParameterDescriptions.Remove(versionParam);
                    }
                }

                return versionMatched;
            });
            
            // Configure lowercase paths
            o.DocumentFilter<LowercaseDocumentFilter>();
            
            // Configure enum string values
            o.UseInlineDefinitionsForEnums();
            o.SchemaFilter<EnumSchemaFilter>();
        });

        var assembly = typeof(WebControllersExtensions).Assembly;
        var part = new AssemblyPart(assembly);
        services
            .AddControllersWithViews(opts =>
            {
                var serializer = new SerializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
                    .Build();
                
                var deserializer = new DeserializerBuilder()
                    .WithNamingConvention(CamelCaseNamingConvention.Instance)
                    .IgnoreUnmatchedProperties()
                    .Build();

                opts.OutputFormatters.Add(new YamlOutputFormatter(serializer));
                opts.InputFormatters.Insert(0, new YamlInputFormatter(deserializer));
                opts.FormatterMappings.SetMediaTypeMappingForFormat("yaml", "application/yaml");
            })
            .ConfigureApplicationPartManager(apm => apm.ApplicationParts.Add(part))
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
                options.JsonSerializerOptions.Converters.Add(new NullableUtcDateTimeJsonConverter());
            });

        services.AddApiVersioning(options => options.ApiVersionReader = new UrlSegmentApiVersionReader())
            .AddApiExplorer();

        // Keep the 400 response shape for invalid model state (previously produced by
        // ValidateModelStateFilter) now that [ApiController] is applied assembly-wide
        services.Configure<ApiBehaviorOptions>(options => options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(x => x.Value?.Errors.Count > 0)
                .SelectMany(x => x.Value!.Errors.Select(e => new
                {
                    Field = x.Key,
                    Message = string.IsNullOrEmpty(e.ErrorMessage) ? e.Exception?.Message : e.ErrorMessage
                }))
                .ToList();

            return new BadRequestObjectResult(errors);
        });


        return services;
    }

    public static WebApplication UseWebControllers(this WebApplication app, bool useSwagger)
    {
        // Add exception handling middleware first to catch all exceptions
        app.UseMiddleware<ExceptionHandlingMiddleware>();
        
        if (useSwagger)
        {
            app.UseSwagger();
            app.UseSwaggerUI(o => o.SwaggerEndpoint("/swagger/v0.1/swagger.json", "Budget API v0.1"));
        }
        
        return app;
    }
}
