using System.Buffers.Binary;
using System.Text;
using Compze.Internals.Testing;
using Compze.Must;
using Compze.Tessaging.Endpoints;
using Compze.Tests.Infrastructure.Matrix;

namespace Compze.Tessaging.Specifications.FramedConnections;

static class FramedConnectionWire
{
   internal const byte RequestFrame = 1;

   internal const byte CancellationFrame = 3;

   internal const byte StopNoticeFrame = 4;

   internal const byte TypermediaTuery = 3;

   internal const byte Success = 1;

   internal const byte StoppingBeforeExecution = 3;

   internal const byte RejectedBeforeExecution = 5;

   internal const ushort Window = 64;

   const int GuidLength = 16;

   internal const int IntroductionLength = GuidLength + sizeof(ulong);

   internal const int AcceptanceLength = sizeof(ushort) + GuidLength + GuidLength;

   internal static byte[] Preface => CreatePreface(TestTransportProtocol.Version);

   internal static byte[] CreatePreface(byte version) => [(byte)'C', (byte)'P', (byte)'Z', (byte)'E', version];

   internal static bool UsesNamedPipes => TestEnv.Transport == Compze.Tests.Infrastructure.Matrix.Transport.NamedPipes;

   internal static byte[] EncodeIntroduction(Guid clientInstance, ulong connectionNumber)
   {
      var introduction = new byte[IntroductionLength];
      clientInstance.TryWriteBytes(introduction, bigEndian: true, out _);
      BinaryPrimitives.WriteUInt64LittleEndian(introduction.AsSpan(GuidLength), connectionNumber);
      return introduction;
   }

   internal static byte[] EncodeAcceptance(ushort window, EndpointId endpoint, Guid instanceId)
   {
      var acceptance = new byte[AcceptanceLength];
      BinaryPrimitives.WriteUInt16LittleEndian(acceptance, window);
      endpoint.Value.TryWriteBytes(acceptance.AsSpan(sizeof(ushort)), bigEndian: true, out _);
      instanceId.TryWriteBytes(acceptance.AsSpan(sizeof(ushort) + GuidLength), bigEndian: true, out _);
      return acceptance;
   }

   internal static byte[] EncodeFrame(byte kind, byte code, ulong exchangeId, Action<BinaryWriter> extensionsAndPayload)
   {
      using var frame = new MemoryStream();
      using var writer = new BinaryWriter(frame, Encoding.UTF8, leaveOpen: true);
      writer.Write(0);
      writer.Write(kind);
      writer.Write(code);
      writer.Write(exchangeId);
      extensionsAndPayload(writer);
      var bytes = frame.ToArray();
      BinaryPrimitives.WriteInt32LittleEndian(bytes, bytes.Length - sizeof(int));
      return bytes;
   }

   internal static byte[] EncodeTueryFrame(ulong exchangeId, string typeId, string typeName, string serializedTuery, long millisecondsRemaining = 120_000) =>
      EncodeFrame(RequestFrame, TypermediaTuery, exchangeId, writer =>
      {
         writer.Write((ushort)sizeof(long));
         writer.Write(millisecondsRemaining);
         WriteString(writer, Guid.NewGuid().ToString());
         WriteString(writer, typeId);
         WriteString(writer, typeName);
         WriteString(writer, serializedTuery);
      });

   internal static async Task WriteFrameAsync(Stream stream, byte kind, byte code, ulong exchangeId, Action<BinaryWriter> extensionsAndPayload, CancellationToken token) =>
      await stream.WriteAsync(EncodeFrame(kind, code, exchangeId, extensionsAndPayload), token);

   internal static void WriteString(BinaryWriter writer, string value)
   {
      var bytes = Encoding.UTF8.GetBytes(value);
      writer.Write(bytes.Length);
      writer.Write(bytes);
   }

   internal static async Task<(ulong Id, byte Outcome)> ReadOutcomeAsync(Stream stream, CancellationToken token)
   {
      var frame = await ReadFrameAsync(stream, token);
      frame[0].Must().Be((byte)2);
      return (BinaryPrimitives.ReadUInt64LittleEndian(frame.AsSpan(2)), frame[1]);
   }

   internal static Task WriteStopNoticeAsync(Stream stream, CancellationToken token) => WriteFrameAsync(stream, StopNoticeFrame, 0, 0, writer => writer.Write((ushort)0), token);

   internal static async Task ReadStopNoticeAsync(Stream stream, CancellationToken token) =>
      (await ReadFrameAsync(stream, token)).Must().SequenceEqual((byte[])[StopNoticeFrame, 0, ..new byte[sizeof(ulong) + sizeof(ushort)]]);

   internal static async Task<ulong> ReadCancellationAsync(Stream stream, CancellationToken token)
   {
      var frame = await ReadFrameAsync(stream, token);
      frame[0].Must().Be(CancellationFrame);
      return BinaryPrimitives.ReadUInt64LittleEndian(frame.AsSpan(2));
   }

   internal static async Task<ulong> ReadRequestIdAsync(Stream stream, CancellationToken token) => (await ReadRequestAsync(stream, token)).Id;

   internal static async Task<(ulong Id, string Text)> ReadRequestAsync(Stream stream, CancellationToken token)
   {
      var frame = await ReadFrameAsync(stream, token);
      frame[0].Must().Be(RequestFrame);
      return (BinaryPrimitives.ReadUInt64LittleEndian(frame.AsSpan(2)), Encoding.UTF8.GetString(frame));
   }

   static async Task<byte[]> ReadFrameAsync(Stream stream, CancellationToken token)
   {
      var length = new byte[sizeof(int)];
      await stream.ReadExactlyAsync(length, token);
      var frame = new byte[BinaryPrimitives.ReadInt32LittleEndian(length)];
      await stream.ReadExactlyAsync(frame, token);
      return frame;
   }
}
