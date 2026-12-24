using Compze.Must;
using Compze.Tessaging.Hosting.Testing;
using Compze.Tessaging.Hosting.Testing._private;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.XUnit;
using Microsoft.Extensions.Time.Testing;
using Xunit;
using static Compze.Must.MustActions;

namespace Compze.Tessaging.InternalSpecifications;

///<summary>On Windows a file that a program holds open can't be deleted, and a virus scanner can hold a file just written for a moment. A<br/>
/// testing host once failed to delete its registry's directory for that, and failed the test. Elsewhere such a file can be deleted, so<br/>
/// there the disposal succeeds at once.</summary>
///<remarks>A specification of internals, because only the host knows where its registry is.</remarks>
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
         //A deletion goes on after a file it can't delete, in the order of their names. So once this one is gone, the held one has been tried.
         var fileDeletedLast = new FileInfo(Path.Combine(Path.GetDirectoryName(_heldFile.Name)!, "zzz"));
         await fileDeletedLast.Create().DisposeAsync();

         var disposal = _host.DisposeAsync().AsTask();
         while(!disposal.IsCompleted && File.Exists(fileDeletedLast.FullName)) await Task.Delay(TimeSpan.FromMilliseconds(5));
         await _heldFile.DisposeAsync();
         await disposal;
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
         var deletion = _registryDirectory.DeleteOnceReleasedAsync(clock);
         while(!deletion.IsCompleted)
         {
            clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
         }

         (await InvokingAsync(() => deletion).Must().ThrowAsync<IOException>()).Which.Message.Must()
                                                                               .Contain(_heldFile.Name)
                                                                               .Contain($"{Environment.ProcessId} (this process)");
      }
   }
}
