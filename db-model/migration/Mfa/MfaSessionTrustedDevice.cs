namespace db_model.Mfa
{
    /// <summary>
    /// Link: this session was created through (or trusted) this device. Lets the device list mark the current device without the
    /// token being sent. A link table of its own because <c>UserSession</c> lives in the shared exs.modelCommons project.
    /// A session has at most one device (unique on <see cref="UserSessionId"/>).
    /// </summary>
    public class MfaSessionTrustedDevice
    {
        public int Id { get; set; }

        public int UserSessionId { get; set; }

        public int MfaTrustedDeviceId { get; set; }

        public DateTime LatestUpdate { get; set; }
    }
}
