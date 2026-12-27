using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Compze.Tests.SameMachine.EndpointHostProcess;

[SupportedOSPlatform("linux")]
static unsafe partial class ConnectionAcceptanceFilter
{
   internal static void DisableAccept()
   {
      var systemCalls = ArchitectureSystemCalls.Get();
      ThrowOnFailure(SetProcessControl(SetNoNewPrivileges, 1, 0, 0, 0));

      ReadOnlySpan<FilterInstruction> acceptRejectionFilter =
      [
         FilterInstruction.LoadArchitecture(),
         FilterInstruction.SkipUnlessEqual(systemCalls.ArchitectureNumber, instructions: 3),
         FilterInstruction.LoadSystemCallNumber(),
         FilterInstruction.SkipIfEqual(systemCalls.Accept, instructions: 2),
         FilterInstruction.SkipIfEqual(systemCalls.Accept4, instructions: 1),
         FilterInstruction.Return(AllowSystemCall),
         FilterInstruction.Return(ReturnEperm)
      ];

      fixed(FilterInstruction* instructions = acceptRejectionFilter)
      {
         var filter = new Filter { InstructionCount = (ushort)acceptRejectionFilter.Length, Instructions = instructions };
         ThrowOnFailure((int)SystemCall(systemCalls.Seccomp, SetFilterMode, SynchronizeThreads, &filter));
      }
   }

   const int SetNoNewPrivileges = 38;

   const nint SetFilterMode = 1;

   const nint SynchronizeThreads = 1;

   const uint AllowSystemCall = 0x7fff_0000;

   const uint ReturnEperm = 0x0005_0000 | 1;

   static void ThrowOnFailure(int result)
   {
      if(result != 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
   }

   sealed class ArchitectureSystemCalls
   {
      internal uint ArchitectureNumber { get; private init; }
      internal uint Accept { get; private init; }
      internal uint Accept4 { get; private init; }
      internal nint Seccomp { get; private init; }

      internal static ArchitectureSystemCalls Get() => RuntimeInformation.ProcessArchitecture switch
      {
         Architecture.X64 => new ArchitectureSystemCalls { ArchitectureNumber = 0xC000_003E, Accept = 43, Accept4 = 288, Seccomp = 317 },
         Architecture.Arm64 => new ArchitectureSystemCalls { ArchitectureNumber = 0xC000_00B7, Accept = 202, Accept4 = 242, Seccomp = 277 },
         var other => throw new PlatformNotSupportedException($"Forbidding accepting knows the system call numbers of x64 and Arm64, not of {other}.")
      };
   }

   [StructLayout(LayoutKind.Sequential)]
   readonly struct FilterInstruction
   {
      const ushort LoadWordAtOffset = 0x20;

      const ushort JumpIfEqual = 0x15;

      const ushort ReturnValue = 0x06;

      const uint SystemCallNumberOffset = 0;
      const uint ArchitectureOffset = 4;

      readonly ushort _code;
      readonly byte _jumpIfTrue;
      readonly byte _jumpIfFalse;
      readonly uint _value;

      FilterInstruction(ushort code, byte jumpIfTrue, byte jumpIfFalse, uint value)
      {
         _code = code;
         _jumpIfTrue = jumpIfTrue;
         _jumpIfFalse = jumpIfFalse;
         _value = value;
      }

      internal static FilterInstruction LoadArchitecture() => new(LoadWordAtOffset, 0, 0, ArchitectureOffset);
      internal static FilterInstruction LoadSystemCallNumber() => new(LoadWordAtOffset, 0, 0, SystemCallNumberOffset);
      internal static FilterInstruction SkipUnlessEqual(uint value, byte instructions) => new(JumpIfEqual, 0, instructions, value);
      internal static FilterInstruction SkipIfEqual(uint value, byte instructions) => new(JumpIfEqual, instructions, 0, value);
      internal static FilterInstruction Return(uint action) => new(ReturnValue, 0, 0, action);
   }

   [StructLayout(LayoutKind.Sequential)]
   struct Filter
   {
      internal ushort InstructionCount;
      internal FilterInstruction* Instructions;
   }

   [LibraryImport("libc", EntryPoint = "prctl", SetLastError = true)]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial int SetProcessControl(int option, nuint argument2, nuint argument3, nuint argument4, nuint argument5);

   [LibraryImport("libc", EntryPoint = "syscall", SetLastError = true)]
   [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
   private static partial nint SystemCall(nint number, nint operation, nint flags, Filter* filter);
}
