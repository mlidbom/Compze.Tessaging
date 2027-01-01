using System.Buffers.Binary;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints._private;

namespace Compze.Tessaging._private.Transport.FramedConnections;

static partial class ExchangeFraming
{
   ///<summary>What a server sends after its preface when it accepts a connection.</summary>
   internal sealed class Acceptance
   {
      const int GuidLength = 16;
      const int EndpointIdOffset = sizeof(ushort);
      const int InstanceIdOffset = EndpointIdOffset + GuidLength;

      internal const int EncodedLength = InstanceIdOffset + GuidLength;

      ///<summary>The maximum number of requests that the server lets a client have in flight at once.</summary>
      internal ushort ServerWindow { get; }

      ///<summary>The instance of the endpoint that accepted the connection.</summary>
      internal EndpointInstance Instance { get; }

      internal Acceptance(ushort serverWindow, EndpointInstance instance)
      {
         ServerWindow = serverWindow;
         Instance = instance;
      }

      internal byte[] Encoded
      {
         get
         {
            var encoded = new byte[EncodedLength];
            BinaryPrimitives.WriteUInt16LittleEndian(encoded, ServerWindow);
            Instance.Endpoint.Value.TryWriteBytes(encoded.AsSpan(EndpointIdOffset), bigEndian: true, out _);
            Instance.Id.TryWriteBytes(encoded.AsSpan(InstanceIdOffset), bigEndian: true, out _);
            return encoded;
         }
      }

      internal static Acceptance Decode(ReadOnlySpan<byte> encoded)
      {
         var window = BinaryPrimitives.ReadUInt16LittleEndian(encoded);
         if(window == 0) throw new InvalidDataException("A peer advertised an empty window.");
         var endpointId = new Guid(encoded.Slice(EndpointIdOffset, GuidLength), bigEndian: true);
         if(endpointId == Guid.Empty) throw new InvalidDataException("A peer accepted a connection without the id of its endpoint.");
         var instanceId = new Guid(encoded.Slice(InstanceIdOffset, GuidLength), bigEndian: true);
         if(!EndpointInstance.IsInstanceId(instanceId)) throw new InvalidDataException($"A peer accepted a connection with the instance id {instanceId}, which is not a version-7 GUID.");
         return new Acceptance(window, new EndpointInstance(new EndpointId(endpointId), instanceId));
      }
   }
}
