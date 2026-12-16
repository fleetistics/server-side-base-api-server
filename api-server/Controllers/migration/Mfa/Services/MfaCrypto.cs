using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace api_server.Mfa
{
    /// <summary>
    /// The secrets of the MFA flow (spec 4.1). Pure: no database, no clock, no logging. Values that come from a client (challenge id, client
    /// secret, device token, code) are checked for shape first, and a malformed one is "not valid" (null or false), never an exception.
    /// Every comparison of a secret is constant-time.
    /// </summary>
    public static class MfaCrypto
    {
        /// <summary>Length of 32 random bytes in base64url without padding: the shape of a challenge id, client secret, challenge and device token.</summary>
        public const int Base64Length = 43;

        private const int HashSize = 32;

        // ---- key -----------------------------------------------------------------------------

        /// <summary>
        /// The key behind <see cref="ComputeCodeHash"/>: <paramref name="keySecret"/> when it is set, otherwise
        /// HMAC-SHA256(signing key, "mfa-code-v1"), so it is distinct from the key the access tokens are signed with.
        /// </summary>
        public static byte[] DeriveKey(string? signingKey, string? keySecret)
        {
            if (!string.IsNullOrEmpty(keySecret))
            {
                return Encoding.UTF8.GetBytes(keySecret);
            }
            if (string.IsNullOrEmpty(signingKey))
            {
                throw new InvalidOperationException("MFA needs Mfa:KeySecret or Jwt:SigningKey to be configured.");
            }
            return HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingKey), Encoding.UTF8.GetBytes("mfa-code-v1"));
        }

        // ---- code ----------------------------------------------------------------------------

        /// <summary>A uniform random decimal string of the given length. Leading zeros are kept.</summary>
        public static string GenerateCode(int length)
        {
            var digits = new char[length];
            for (var i = 0; i < length; i++)
            {
                digits[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
            }
            return new string(digits);
        }

        /// <summary>True when <paramref name="code"/> is exactly <paramref name="length"/> ASCII digits.</summary>
        public static bool IsValidCodeFormat(string? code, int length) =>
            code is not null && code.Length == length && code.All(char.IsAsciiDigit);

        /// <summary>HMAC-SHA256(key, challengeIdHash || UTF8(code)): bound to the challenge, so a code hash cannot be moved to another row.</summary>
        public static byte[] ComputeCodeHash(byte[] key, byte[] challengeIdHash, string code)
        {
            var codeBytes = Encoding.UTF8.GetBytes(code);
            var data = new byte[challengeIdHash.Length + codeBytes.Length];
            challengeIdHash.CopyTo(data, 0);
            codeBytes.CopyTo(data, challengeIdHash.Length);
            return HMACSHA256.HashData(key, data);
        }

        /// <summary>Constant-time check of a submitted code against the stored hash. A malformed code is simply wrong.</summary>
        public static bool VerifyCode(byte[] key, byte[] challengeIdHash, byte[] storedCodeHash, string? submittedCode, int codeLength)
        {
            // The hash is computed even for a malformed code, so the time says nothing about the shape.
            var ok = IsValidCodeFormat(submittedCode, codeLength);
            var computed = ComputeCodeHash(key, challengeIdHash, ok ? submittedCode! : new string('0', codeLength));
            return CryptographicOperations.FixedTimeEquals(computed, storedCodeHash) & ok;
        }

        // ---- challenge id --------------------------------------------------------------------

        /// <summary>A new challenge id (32 random bytes, base64url) and its SHA-256, which is what the database keeps.</summary>
        public static (string Id, byte[] Hash) NewChallengeId() => NewToken();

        /// <summary>SHA-256 of a challenge id the client sent; null when it is not a well-formed id.</summary>
        public static byte[]? HashChallengeId(string? id) => HashToken(id);

        // ---- client secret (PKCE style) ------------------------------------------------------

        /// <summary>
        /// The 32 bytes behind the <c>PkceChallenge</c> the client sent at login (<c>base64url(SHA-256(ASCII(S)))</c>); null when it is not
        /// well-formed.
        /// </summary>
        public static byte[]? ParsePkceChallenge(string? challenge) => DecodeBase64Url32(challenge);

        /// <summary>Constant-time check that SHA-256(ASCII(<paramref name="secret"/>)) equals the stored hash. A malformed secret does not match.</summary>
        public static bool PkceMatches(byte[] storedPkceHash, string? secret)
        {
            // A secret has the same shape as a challenge id (32 random bytes in base64url): anything else cannot be one the client made.
            var wellFormed = secret is { Length: Base64Length } && secret.All(isBase64UrlChar);
            var hash = SHA256.HashData(Encoding.ASCII.GetBytes(wellFormed ? secret! : new string('A', Base64Length)));
            return CryptographicOperations.FixedTimeEquals(hash, storedPkceHash) & wellFormed;
        }

        // ---- trusted device token ------------------------------------------------------------

        /// <summary>A new device token (32 random bytes, base64url) and its SHA-256, which is what the database keeps.</summary>
        public static (string Token, byte[] Hash) NewDeviceToken() => NewToken();

        /// <summary>SHA-256 of a device token the client sent; null when it is not a well-formed token.</summary>
        public static byte[]? HashDeviceToken(string? token) => HashToken(token);

        // ---- display -------------------------------------------------------------------------

        /// <summary>"k***@fleetistics.com" for "kav@fleetistics.com"; one-character names give "*@domain". Null when there is no usable address.</summary>
        public static string? MaskEmail(string? email)
        {
            var at = email?.LastIndexOf('@') ?? -1;
            if (email is null || at < 1 || at == email.Length - 1)
            {
                return null;
            }
            var local = email[..at];
            var domain = email[(at + 1)..];
            return (local.Length == 1 ? "*" : local[0] + "***") + "@" + domain;
        }

        // ---- helpers -------------------------------------------------------------------------

        private static (string Text, byte[] Hash) NewToken()
        {
            var bytes = RandomNumberGenerator.GetBytes(HashSize);
            return (Base64Url.EncodeToString(bytes), SHA256.HashData(bytes));
        }

        private static byte[]? HashToken(string? text)
        {
            var bytes = DecodeBase64Url32(text);
            return bytes is null ? null : SHA256.HashData(bytes);
        }

        private static byte[]? DecodeBase64Url32(string? text)
        {
            if (text is not { Length: Base64Length } || !text.All(isBase64UrlChar))
            {
                return null;
            }
            var buffer = new byte[HashSize + 4];
            return Base64Url.TryDecodeFromChars(text, buffer, out var written) && written == HashSize ? buffer[..HashSize] : null;
        }

        private static bool isBase64UrlChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
    }
}
