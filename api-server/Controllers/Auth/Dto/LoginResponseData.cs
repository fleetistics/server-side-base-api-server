using api_server.Controllers.Auth.Dto;

namespace api_server.Auth.Dto
{
    public class LoginResponseData
    {
        public string? SessionSign { get; set; }
        public int? RotationCounter { get; set; }
        public string? SessionKey { get; set; }

        public required string AccessToken { get; set; }

        public UserSessionInfoDto UserSessionInfo { get; set; } = new UserSessionInfoDto();
    }
}
