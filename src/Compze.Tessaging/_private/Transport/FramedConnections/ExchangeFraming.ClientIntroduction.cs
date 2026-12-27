using System.Buffers.Binary;
using Compze.Internals.Contracts;

namespace Compze.Tessaging._private.Transport.FramedConnections;

static partial class ExchangeFraming
{
   internal sealed class ClientIntroduction
   {
      const int ClientInstanceIdLength = 16;

      internal const int EncodedLength = ClientInstanceIdLength + sizeof(ulong);

      internal Guid ClientInstanceId { get; }

      internal ulong ConnectionNumber { get; }

      internal ClientIntroduction(Guid clientInstanceId, ulong connectionNumber)
      {
         Argument.Assert(connectionNumber != 0);
         ClientInstanceId = clientInstanceId;
         ConnectionNumber = connectionNumber;
      }

      internal byte[] Encoded
      {
         get
         {
            var encoded = new byte[EncodedLength];
            ClientInstanceId.TryWriteBytes(encoded, bigEndian: true, out _);
            BinaryPrimitives.WriteUInt64LittleEndian(encoded.AsSpan(ClientInstanceIdLength), ConnectionNumber);
            return encoded;
         }
      }

      internal static ClientIntroduction Decode(ReadOnlySpan<byte> encoded)
      {
         var connectionNumber = BinaryPrimitives.ReadUInt64LittleEndian(encoded[ClientInstanceIdLength..]);
         if(connectionNumber == 0) throw new InvalidDataException("Connection number zero is reserved.");
         return new ClientIntroduction(new Guid(encoded[..ClientInstanceIdLength], bigEndian: true), connectionNumber);
      }
   }
}
