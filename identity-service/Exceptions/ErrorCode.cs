using System.Net;
using System.Runtime.CompilerServices;

namespace identity_service.Exceptions
{
    public class ErrorCode
    {
        public static readonly ErrorCode UNEXPECTED_ERROR = new(2001, "Unexpected Error", HttpStatusCode.InternalServerError);
        public static readonly ErrorCode USER_NOT_FOUND = new (2002, "User not found", HttpStatusCode.BadRequest);
        public static readonly ErrorCode USERNAME_OR_PASSWORD_INCORRECT = new(2003, "Username or password incorrect.", HttpStatusCode.BadRequest);
        
        public int Code { get; }
        public string Title { get; }
        public string Message { get;}
        public HttpStatusCode StatusCode { get; }

        private ErrorCode(int code, string title, HttpStatusCode statusCode)
        {
            Code = code;
            Title = title;
            Message = title;
            StatusCode = statusCode;
        }

        private ErrorCode(int code, string title, string message, HttpStatusCode statusCode)
        {
            Code = code;
            Title = title;
            Message = message;
            StatusCode = statusCode;
        }

        public ErrorCode WithMessage(string message)
        {
            return new ErrorCode(Code, Title, message, StatusCode);
        }
    }
}