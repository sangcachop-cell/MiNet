using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using MiNet.Data.Helpers.Constants;
using System.Security.Claims;

namespace MiNet.Controllers.Api
{
    [ApiController]
    [ProducesApiJson]
    [EnableCors("MobileApi")]
    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    public abstract class BaseApiController : ControllerBase
    {
        protected int? GetUserId()
        {
            var rawId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(rawId, out var id) ? id : null;
        }

        protected string? GetUserFullName()
        {
            return User.FindFirstValue(ClaimTypes.Name);
        }

        protected string? GetSecurityStampHash()
        {
            return User.FindFirstValue(CustomClaim.SecurityStampHash);
        }

        protected ObjectResult ApiProblem(int statusCode, string title, string detail)
        {
            var problem = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
                Instance = HttpContext.Request.Path
            };

            return new ObjectResult(problem)
            {
                StatusCode = statusCode,
                ContentTypes = { "application/problem+json" }
            };
        }
    }

    /// <summary>
    /// Applies application/json to normal API responses while preserving RFC 7807
    /// application/problem+json on ProblemDetails and ValidationProblemDetails results.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
    public sealed class ProducesApiJsonAttribute : ProducesAttribute
    {
        public ProducesApiJsonAttribute() : base("application/json")
        {
        }

        public override void OnResultExecuting(ResultExecutingContext context)
        {
            if (context.Result is ObjectResult objectResult && objectResult.Value is ProblemDetails)
                return;

            base.OnResultExecuting(context);
        }
    }
}
