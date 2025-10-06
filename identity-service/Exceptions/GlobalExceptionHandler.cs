using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace identity_service.Exceptions
{
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly IProblemDetailsService _problemDetails;

        public GlobalExceptionHandler(IProblemDetailsService problemDetails)
        {
            _problemDetails = problemDetails;
        }

        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {

            // Map exception → HTTP status + title/type/code
            var (status, title, code) = exception switch
            {
                ArgumentNullException => (System.Net.HttpStatusCode.BadRequest, "Argument Null", 9998),
                ArgumentException => (System.Net.HttpStatusCode.BadRequest, "Invalid Request", 9998),
                AppException apx => (apx.ErrorCode.StatusCode, apx.ErrorCode.Title, apx.ErrorCode.Code),
                Exception => (System.Net.HttpStatusCode.InternalServerError, "Server Error", 9999),
                _ => (System.Net.HttpStatusCode.InternalServerError, "Unknown Error", 9999)
            };

            // Build ProblemDetails
            var problem = new ProblemDetails
            {
                Status = (int)status,
                Title = title,
                Type = "https://xhuong.com/docs/error",
                Detail = exception.Message,
                Instance = httpContext.Request.Path,
            };

            // Add extension ProblemDetails
            problem.Extensions["code"] = code;
            problem.Extensions["traceId"] = httpContext.TraceIdentifier;
            problem.Extensions["timestamp"] = DateTime.Now;

            // set http status
            httpContext.Response.StatusCode = (int)status;

            // Write response
            await _problemDetails.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problem,
            });

            // Tell the pipeline we handled it
            return true;
        }

    }
}
