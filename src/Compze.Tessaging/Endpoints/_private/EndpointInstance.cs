using Compze.Internals.Contracts;

namespace Compze.Tessaging.Endpoints._private;

sealed class EndpointInstance : IEquatable<EndpointInstance>
{
   const int TimestampGuidVersion = 7;
   const int GuidLength = 16;
   const int TimestampByteCount = 6;

   internal EndpointInstance(EndpointId endpoint, Guid id)
   {
      Argument.NotNull(endpoint);
      Argument.Assert(IsInstanceId(id), $"{id} is not a valid id of an endpoint instance. The id must be a version-7 GUID, which starts with its creation time.");
      Endpoint = endpoint;
      Id = id;
   }

   internal static EndpointInstance Create(EndpointId endpoint) => new(endpoint, Guid.CreateVersion7());

   internal static bool IsInstanceId(Guid id) => id.Version == TimestampGuidVersion;

   internal EndpointId Endpoint { get; }
   internal Guid Id { get; }

   internal DateTimeOffset StartedAt
   {
      get
      {
         Span<byte> id = stackalloc byte[GuidLength];
         Id.TryWriteBytes(id, bigEndian: true, out _);
         var unixTimeMilliseconds = 0L;
         foreach(var idByte in id[..TimestampByteCount]) unixTimeMilliseconds = (unixTimeMilliseconds << 8) | idByte;
         return DateTimeOffset.FromUnixTimeMilliseconds(unixTimeMilliseconds);
      }
   }

   internal bool IsNewerThan(EndpointInstance other)
   {
      Argument.Assert(other.Endpoint == Endpoint, $"Cannot determine whether {this} is newer than {other}, because they are not instances of the same endpoint.");
      Span<byte> instanceId = stackalloc byte[GuidLength];
      Span<byte> otherInstanceId = stackalloc byte[GuidLength];
      Id.TryWriteBytes(instanceId, bigEndian: true, out _);
      other.Id.TryWriteBytes(otherInstanceId, bigEndian: true, out _);
      return instanceId.SequenceCompareTo(otherInstanceId) > 0;
   }

   public bool Equals(EndpointInstance? other) => other is not null && other.Endpoint == Endpoint && other.Id == Id;
   public override bool Equals(object? obj) => obj is EndpointInstance other && Equals(other);
   public override int GetHashCode() => HashCode.Combine(Endpoint, Id);
   public static bool operator ==(EndpointInstance? left, EndpointInstance? right) => Equals(left, right);
   public static bool operator !=(EndpointInstance? left, EndpointInstance? right) => !Equals(left, right);

   public override string ToString() => $"instance {Id} of endpoint {Endpoint}";
}
