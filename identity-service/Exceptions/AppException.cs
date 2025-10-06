namespace identity_service.Exceptions
{
    public class AppException(ErrorCode errorCode) : Exception(errorCode.Message)
    {
        public ErrorCode ErrorCode { get; private set; } = errorCode;
    }
}
