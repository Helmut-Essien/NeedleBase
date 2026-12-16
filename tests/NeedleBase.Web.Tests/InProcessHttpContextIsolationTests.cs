using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace NeedleBase.Web.Tests;

/// <summary>
/// The Api hosted in-process runs its own ASP.NET pipeline nested inside the Web request. Its host must not overwrite
/// the Web request's IHttpContextAccessor.HttpContext: ASP.NET Core's built-in accessor shares one static AsyncLocal
/// across hosts, so after the first nested API call the rest of the page's parallel calls saw no signed-in user,
/// omitted the bearer token and got 401 (which redirected Production/Index to Login).
/// </summary>
public class InProcessHttpContextIsolationTests : IClassFixture<InProcessHttpContextIsolationTests.Factory>
{
    public sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Api:InProcess", "true");
            builder.UseSetting("Api:BaseUrl", "https://127.0.0.1:1/");
            // Nothing below reaches the database: only the health check and the sign-in page are requested.
            builder.UseSetting("ConnectionStrings:DefaultConnection", "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Timeout=1");
            builder.UseSetting("JwtSettings:SecurityKey", "NeedleBase-Web-InProcess-Test-Key-32+chars");
            builder.UseSetting("Platform:RequireLicenseKey", "false");
            builder.ConfigureLogging(l => l.ClearProviders());
            builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, ProbeStartupFilter>());
        }
    }

    private sealed class ProbeStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                if (context.Request.Path != "/__test/nested-in-process-api")
                {
                    await nextMiddleware();
                    return;
                }

                var accessor = context.RequestServices.GetRequiredService<IHttpContextAccessor>();
                var client = context.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient("AuthApi");
                context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "probe")], "Test"));

                var before = ReferenceEquals(accessor.HttpContext, context);
                using var first = await client.GetAsync("api/health/live");
                var after = ReferenceEquals(accessor.HttpContext, context)
                    && ReferenceEquals(accessor.HttpContext?.User, context.User);

                // Parallel shape of Production/Index: each call must still see this Web request's context.
                var parallel = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
                {
                    using var response = await client.GetAsync("api/health/live");
                    return response.StatusCode == HttpStatusCode.OK
                        && ReferenceEquals(accessor.HttpContext, context)
                        && ReferenceEquals(accessor.HttpContext?.User, context.User);
                }));

                var ok = first.StatusCode == HttpStatusCode.OK && before && after && parallel.All(passed => passed);
                context.Response.StatusCode = ok ? StatusCodes.Status200OK : StatusCodes.Status500InternalServerError;
                await context.Response.WriteAsync($"before={before};after={after};parallel={string.Join(',', parallel)}");
            });
            next(app);
        };
    }

    private readonly HttpClient _client;

    public InProcessHttpContextIsolationTests(Factory factory)
    {
        _client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost/"),
            AllowAutoRedirect = false
        });
    }

    [Fact]
    public async Task In_process_api_call_keeps_the_web_request_http_context()
    {
        using var response = await _client.GetAsync("/__test/nested-in-process-api");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("before=True;after=True;parallel=True,True,True,True", await response.Content.ReadAsStringAsync());
    }
}
