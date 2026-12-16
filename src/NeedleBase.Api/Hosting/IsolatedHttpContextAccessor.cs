using Microsoft.AspNetCore.Http;

namespace NeedleBase.Api.Hosting;

/// <summary>
/// An <see cref="IHttpContextAccessor"/> with its own per-instance <see cref="AsyncLocal{T}"/>.
/// ASP.NET Core's built-in accessor uses a static AsyncLocal shared by every host in the process. The Api hosted
/// in-process runs nested inside a Web request, so its hosting layer setting/clearing HttpContext would otherwise
/// overwrite and then clear the Web request's HttpContext: after the first Web→Api call, the rest of the page's calls
/// saw no signed-in user, omitted the bearer token and got 401 (signing the page out).
/// </summary>
internal sealed class IsolatedHttpContextAccessor : IHttpContextAccessor
{
    private readonly AsyncLocal<HttpContextHolder?> _current = new();

    public HttpContext? HttpContext
    {
        get => _current.Value?.Context;
        set
        {
            var holder = _current.Value;
            if (holder is not null)
            {
                holder.Context = null;
            }

            if (value is not null)
            {
                _current.Value = new HttpContextHolder { Context = value };
            }
        }
    }

    private sealed class HttpContextHolder
    {
        public HttpContext? Context { get; set; }
    }
}
