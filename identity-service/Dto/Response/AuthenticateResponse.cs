using System.Reflection.Metadata;

namespace identity_service.Dto.Response
{
    public class AuthenticateResponse
    {
        public UserResponse User { get; set; } = new UserResponse();
        public string Token { get; set; } = string.Empty;
    }
}
