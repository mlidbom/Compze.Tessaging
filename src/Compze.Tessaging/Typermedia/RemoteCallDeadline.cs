namespace Compze.Tessaging.Typermedia;

///<summary>The time at which a remote call must have ended.</summary>
///<remarks>
/// <para>A duration is counted from when the deadline is created, not from when the call begins. Calls that are<br/>
/// given the same deadline share the time that is left.</para>
/// <para>The clocks of the calling and the receiving machine do not have to agree: a call carries the time that is<br/>
/// left, and the receiver counts it from when the call arrives.</para>
///</remarks>
public readonly struct RemoteCallDeadline : IEquatable<RemoteCallDeadline>
{
   ///<summary>The deadline as a time, with millisecond precision.</summary>
   public DateTimeOffset Instant { get; }

   ///<summary>Creates a deadline at <paramref name="instant"/>, a time on the caller's clock.</summary>
   public RemoteCallDeadline(DateTimeOffset instant) => Instant = DateTimeOffset.FromUnixTimeMilliseconds(instant.ToUnixTimeMilliseconds());

   ///<summary>Creates a deadline <paramref name="duration"/> from now, by <see cref="TimeProvider.System"/>.</summary>
   public RemoteCallDeadline(TimeSpan duration) : this(duration, TimeProvider.System) {}

   ///<summary>Creates a deadline <paramref name="duration"/> from now, by <paramref name="clock"/>. Pass the<br/>
   /// <see cref="TimeProvider"/> that the caller's container has.</summary>
   public RemoteCallDeadline(TimeSpan duration, TimeProvider clock) : this((clock ?? throw new ArgumentNullException(nameof(clock))).GetUtcNow() + duration) {}

   ///<summary>Creates a deadline <paramref name="seconds"/> seconds from now, by<br/>
   /// <see cref="TimeProvider.System"/>.</summary>
   public static RemoteCallDeadline Seconds(double seconds) => Seconds(seconds, TimeProvider.System);

   ///<summary>Creates a deadline <paramref name="seconds"/> seconds from now, by <paramref name="clock"/>. Pass<br/>
   /// the <see cref="TimeProvider"/> that the caller's container has.</summary>
   public static RemoteCallDeadline Seconds(double seconds, TimeProvider clock) => new(TimeSpan.FromSeconds(seconds), clock);

   ///<summary>Creates a deadline <paramref name="minutes"/> minutes from now, by<br/>
   /// <see cref="TimeProvider.System"/>.</summary>
   public static RemoteCallDeadline Minutes(double minutes) => Minutes(minutes, TimeProvider.System);

   ///<summary>Creates a deadline <paramref name="minutes"/> minutes from now, by <paramref name="clock"/>. Pass<br/>
   /// the <see cref="TimeProvider"/> that the caller's container has.</summary>
   public static RemoteCallDeadline Minutes(double minutes, TimeProvider clock) => new(TimeSpan.FromMinutes(minutes), clock);

   public bool Equals(RemoteCallDeadline other) => Instant == other.Instant;
   public override bool Equals(object? obj) => obj is RemoteCallDeadline other && Equals(other);
   public override int GetHashCode() => Instant.GetHashCode();
   public static bool operator ==(RemoteCallDeadline left, RemoteCallDeadline right) => left.Equals(right);
   public static bool operator !=(RemoteCallDeadline left, RemoteCallDeadline right) => !left.Equals(right);
}
