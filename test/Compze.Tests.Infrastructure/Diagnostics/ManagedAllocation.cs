namespace Compze.Tests.Infrastructure.Diagnostics;

public sealed class ManagedAllocation
{
   const int MeasuredCalls = 3;

   ManagedAllocation(long[] bytesPerCall)
   {
      BytesPerCall = bytesPerCall;
      Bytes = bytesPerCall.Min();
   }

   public long Bytes { get; }

   public IReadOnlyList<long> BytesPerCall { get; }

   public static ManagedAllocation Measure(Func<object> operation)
   {
      GC.KeepAlive(operation());

      var bytesPerCall = new long[MeasuredCalls];
      for(var call = 0; call < MeasuredCalls; call++)
         bytesPerCall[call] = MeasureCall(operation);

      return new ManagedAllocation(bytesPerCall);
   }

   static long MeasureCall(Func<object> operation)
   {
      var allocatedBytesBefore = GC.GetAllocatedBytesForCurrentThread();
      var result = operation();
      var allocatedBytesAfter = GC.GetAllocatedBytesForCurrentThread();

      GC.KeepAlive(result);
      return allocatedBytesAfter - allocatedBytesBefore;
   }
}
