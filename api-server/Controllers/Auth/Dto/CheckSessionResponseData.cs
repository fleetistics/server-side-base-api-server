using api_server.Controllers.Auth.Dto;

namespace api_server.Auth.Dto
{
    public class CheckSessionResponseData
    {
        public string? SessionSign { get; set; }
        public int? RotationCounter { get; set; }

        public required string AccessToken { get; set; }

        public UserSessionInfoDto UserSessionInfo { get; set; } = new UserSessionInfoDto();
		public RefreshAppLocationTokenResponseData? AppLocationTokenInfo { get; set; }

    }
}
