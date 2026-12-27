using System.IO.Pipes;
using Compze.Hosting.SameMachine;
using Compze.SystemBX;
using Compze.Tessaging.Endpoints.Discovery;

namespace Compze.Tests.SameMachine.EndpointHostProcess;

public static class EndpointHostProcessAnnouncement
{
   public static NamedPipeServerStream OpenPermissionPipe(DirectoryInfo workDirectory) =>
      new(PipeName(workDirectory), PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

   static string PipeName(DirectoryInfo workDirectory) => $"{workDirectory.Name}-announce";

   internal static async Task<IDisposable> PublishWhenRequestedAsync(InterprocessEndpointRegistry registry, DirectoryInfo workDirectory, EndpointAddress address)
   {
      await using var permission = new NamedPipeClientStream(".", PipeName(workDirectory), PipeDirection.In, PipeOptions.Asynchronous);
      await permission.ConnectAsync((int)TimeSpan.FromMinutes(1).TotalMilliseconds);
      await permission.ReadExactlyAsync(new byte[1]);

      var endpointId = EndpointHostProcessEndpointIdentity.Id;
      registry.AnnounceEndpointAddress(endpointId, address);
      return new Disposable(() => registry.RetractEndpointAddress(endpointId, address));
   }
}
