using System.ComponentModel.DataAnnotations;

namespace api_server.Auth.Dto
{
    public class LoginRequestData
    {
        // Same cap as the throttle's key length; longer input is refused with a 400 before any lookup.
        [Required]
        [MaxLength(256)]
        public required string UserName { get; set; }

        [Required]
        [MaxLength(256)]
        public required string Password { get; set; }
        public bool? RememberMe { get; set; }

        public ClientSideInfo ClientSideInfo { get; set; } = new ClientSideInfo();

		// An identifier, so an over-long value is refused (400) rather than cut or ignored.
		[MaxLength(128)]
        public string? GpsDeviceSerial { get; set; }

    }
}
