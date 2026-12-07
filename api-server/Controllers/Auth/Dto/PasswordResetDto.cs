using System.ComponentModel.DataAnnotations;

namespace api_server.Auth.Dto
{
    public class RequestPasswordResetData
    {
        /// <summary>
        /// The e-mail address when Auth:EmailMode is UniqueEmail, the user name otherwise.
        /// Optional on the wire: a missing or unknown value is silently ignored.
        /// </summary>
        ///         
        /// 
        [Required]
        [MaxLength(256)]
        public required string Identifier { get; set; }
    }

    

    public class ResetPasswordData
    {
        public required string ResetKey { get; set; }
        public required string NewPassword { get; set; }
    }
}
