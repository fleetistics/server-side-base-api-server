using System.Text.Json.Serialization;

namespace db_model.Map
{
    /// <summary>
    /// One parameter of <see cref="DeviceStateData"/> as stored in <see cref="GpsDeviceStateData.Data"/>:
    /// <c>{"v": value, "t": reported time, "c": changed time}</c>. Every parameter carries its own dates, so a
    /// batch with values of very different ages never lets an old value replace a newer one.
    /// </summary>
    public sealed class StateValue<T> where T : struct
    {
        [JsonPropertyName("v")]
        public T Value { get; set; }

        /// <summary>When the device reported this value (source time, UTC). Orders writes: only a newer one replaces it.</summary>
        [JsonPropertyName("t")]
        public DateTime At { get; set; }

        /// <summary>
        /// When the value last became different from the one before ("parked since 14:00"). Null in entries written before
        /// this field existed; <see cref="Since"/> then falls back to <see cref="At"/>.
        /// </summary>
        [JsonPropertyName("c")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public DateTime? ChangedAt { get; set; }

        [JsonIgnore]
        public DateTime Since => ChangedAt ?? At;

        /// <summary>
        /// The entry after a report of <paramref name="value"/> at <paramref name="at"/>: the stored one when it is as new or newer
        /// (a late or repeated report changes nothing), otherwise the new value, whose <see cref="ChangedAt"/> moves only when
        /// the value differs from the stored one. The same rule the feeders apply in SQL.
        /// </summary>
        public static StateValue<T> Merge(StateValue<T>? stored, T value, DateTime at)
        {
            if (stored != null && stored.At >= at) return stored;
            var changedAt = stored == null || !EqualityComparer<T>.Default.Equals(stored.Value, value) ? at : stored.Since;
            return new StateValue<T>(value, at, changedAt);
        }

        /// <summary>
        /// <see cref="Merge"/> that also counts: returns the resulting entry and <paramref name="changes"/> plus one when the
        /// value actually changed (a first value, or one that differs from the stored one). A late or repeated report, or the
        /// same value again, leaves the counter as it was. Meant for tuple assignment:
        /// <c>(p.Battery, changes) = StateValue&lt;float&gt;.SmartAssign(p.Battery, battery, at, changes);</c>
        /// </summary>
        public static (StateValue<T> Entry, int Changes) SmartAssign(StateValue<T>? stored, T value, DateTime at, int changes)
        {
            var merged = Merge(stored, value, at);
            var changed = !ReferenceEquals(merged, stored) && (stored == null || merged.ChangedAt != stored.Since);
            return (merged, changed ? changes + 1 : changes);
        }

        /// <summary>
        /// Like <see cref="Merge"/> but for a value the caller has just written to a column that owns it (the activity status):
        /// it replaces the stored entry whatever its time, so the entry can never disagree with the column.
        /// </summary>
        public static StateValue<T> Set(StateValue<T>? stored, T value, DateTime at)
        {
            var changedAt = stored == null || !EqualityComparer<T>.Default.Equals(stored.Value, value) ? at : stored.Since;
            return new StateValue<T>(value, at, changedAt);
        }

        public StateValue() { }

        public StateValue(T value, DateTime at, DateTime? changedAt = null)
        {
            Value = value;
            At = at;
            ChangedAt = changedAt;
        }
    }
}
