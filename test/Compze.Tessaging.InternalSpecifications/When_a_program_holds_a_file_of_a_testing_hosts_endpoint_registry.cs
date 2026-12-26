using Compze.Must;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Hosting.Testing._private;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.InternalSpecifications;

public class When_a_program_holds_a_file_of_a_testing_hosts_endpoint_registry : UniversalTestBase
{
   readonly TestingEndpointHost _host = MatrixEndpointHost.Create();
   readonly DirectoryInfo _registryDirectory;
   readonly FileStream _heldFile;

   protected When_a_program_holds_a_file_of_a_testing_hosts_endpoint_registry()
   {
      _registryDirectory = _host.EndpointRegistryDirectory;
      _heldFile = _registryDirectory.EnumerateFiles("*.mmf", SearchOption.AllDirectories).Single().Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _heldFile.DisposeAsync();
      _registryDirectory.Refresh();
      if(_registryDirectory.Exists) _registryDirectory.Delete(recursive: true);
   }

   public class and_lets_go_of_it_after_the_disposing_host_has_failed_to_delete_it_once : When_a_program_holds_a_file_of_a_testing_hosts_endpoint_registry
   {
      protected override async Task InitializeAsyncInternal()
      {
         //A deletion handles the files in the order of their names, and continues after a file that it can't delete. So once this
         //last file has been deleted, the deletion of the held file has been attempted.
         var lastFileInDeletionOrder = new FileInfo(Path.Combine(Path.GetDirectoryName(_heldFile.Name)!, "zzz"));
         await lastFileInDeletionOrder.Create().DisposeAsync();

         var disposalTask = _host.DisposeAsync().AsTask();
         while(!disposalTask.IsCompleted && File.Exists(lastFileInDeletionOrder.FullName)) await Task.Delay(TimeSpan.FromMilliseconds(5));
         await _heldFile.DisposeAsync();
         await disposalTask;
      }

      [PCT] public void the_disposal_succeeds_and_has_deleted_the_registry() => Directory.Exists(_registryDirectory.FullName).Must().BeFalse();
   }

   public class and_does_not_let_go_of_it : When_a_program_holds_a_file_of_a_testing_hosts_endpoint_registry
   {
      protected override async Task DisposeAsyncInternal()
      {
         await _heldFile.DisposeAsync();
         await _host.DisposeAsync();
      }

      [PCT] public async Task the_deletion_gives_up_naming_the_file_and_the_process_that_holds_it()
      {
         Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows keeps a file that is open from being deleted.");
         var clock = new FakeTimeProvider();
         var deletionTask = _registryDirectory.DeleteOnceReleasedAsync(clock);
         while(!deletionTask.IsCompleted)
         {
            clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
         }

         (await InvokingAsync(() => deletionTask).Must().ThrowAsync<IOException>()).Which.Message.Must()
                                                                                   .Contain(_heldFile.Name)
                                                                                   .Contain($"{Environment.ProcessId} (this process)");
      }
   }
}
