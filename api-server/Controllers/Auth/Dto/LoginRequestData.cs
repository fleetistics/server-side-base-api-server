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

        // Base64url SHA-256 of a secret the client keeps until the code is verified (43 chars). Needed only when the user turns out to need
        // a code; ignored otherwise. A malformed value is refused (400) in that case.
        [MaxLength(64)]
        public string? PkceChallenge { get; set; }

        // The app's trusted-device token (the portal sends it as a cookie instead). Optional.
        [MaxLength(64)]
        public string? TrustedDeviceToken { get; set; }

    }
}
