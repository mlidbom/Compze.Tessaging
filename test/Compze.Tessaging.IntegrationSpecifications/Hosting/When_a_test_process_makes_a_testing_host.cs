using Compze.Internals.Contracts;
using Compze.Must;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.FileSystem;
using Compze.Tessaging.IntegrationSpecifications.SameMachine;
using Compze.xUnitBDD;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.Tessaging.IntegrationSpecifications.Hosting;

public class When_a_test_process_makes_a_testing_host : UniversalTestBase
{
   static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(60);
   readonly TemporaryDirectory _tempFolder = new();
   EndpointHostProcessHandle? _testProcess;
   IReadOnlyList<string> _compzeFilesAfterHostCreation = [];

   protected virtual bool SkipHostDisposal => false;

   EndpointHostProcessHandle TestProcess => _testProcess._assert().NotNull();

   protected override async Task InitializeAsyncInternal()
   {
      _testProcess = EndpointHostProcessHandle.StartTestingHostProcess(_tempFolder.Directory, SkipHostDisposal);
      using var startupCancellation = new CancellationTokenSource(ProcessTimeout);
      await _testProcess.AwaitTestingHostCreationAsync(startupCancellation.Token);
      _compzeFilesAfterHostCreation = GetCompzeTempFiles();
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(_testProcess != null) await _testProcess.DisposeAsync();
      _tempFolder.Dispose();
   }

   async Task EndTestProcessAsync()
   {
      using var exitCancellation = new CancellationTokenSource(ProcessTimeout);
      (await TestProcess.EndTestProcessAsync(exitCancellation.Token)).Must().Be(0);
   }

   DirectoryInfo CompzeTempFolder => new(Path.Combine(_tempFolder.Directory.FullName, "Compze"));

   IReadOnlyList<string> GetCompzeTempFiles() =>
      CompzeTempFolder.Exists ? [..CompzeTempFolder.EnumerateFiles("*", SearchOption.AllDirectories).Select(it => it.FullName)] : [];

   [XF] public void the_Compze_folder_in_its_temp_folder_holds_the_hosts_files() => _compzeFilesAfterHostCreation.Must().NotBeEmpty();

   public class and_the_process_ends_having_disposed_the_host : When_a_test_process_makes_a_testing_host
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await EndTestProcessAsync();
      }

      [XF] public void it_leaves_nothing_in_the_Compze_folder_in_its_temp_folder_but_the_folder_Tests_where_test_processes_store_their_directories() =>
         CompzeTempFolder.EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
                                       .Select(it => Path.GetRelativePath(CompzeTempFolder.FullName, it.FullName))
                                       .Must().SequenceEqual(["Tests"]);
   }

   public class and_the_process_ends_without_disposing_the_host : When_a_test_process_makes_a_testing_host
   {
      protected override bool SkipHostDisposal => true;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await EndTestProcessAsync();
      }

      [XF] public void it_names_on_standard_error_each_file_it_leaves_in_the_Compze_folder_in_its_temp_folder() =>
         new { FilesLeft = GetCompzeTempFiles(), TestProcess.StandardError }.Must().Satisfy(it => it.FilesLeft.All(file => it.StandardError.Contains(file, StringComparison.Ordinal)));
   }
}
