using Compze.Internals.Testing;
using Compze.Must;
using Compze.Internals.Testing.Performance;
using Compze.Internals.SystemBX;
using Compze.SystemBX;
using Compze.Tessaging.TessageBus;
using Compze.Tests.Infrastructure;
using Compze.Tests.Infrastructure.Matrix;
using Compze.Tests.Infrastructure.XUnit;
using Xunit;
using static Compze.Tessaging.PerformanceSpecifications.ExactlyOnce.SenderAndReceiver;

namespace Compze.Tessaging.PerformanceSpecifications.ExactlyOnce;

public class ExactlyOnceThroughputPerformanceTests : UniversalTestBase
{
   readonly List<SenderAndReceiver> _sendersAndReceivers = [];

   [PCT] public async Task OneAfterAnother_publishes_exactly_once_tevents_through_to_the_remote_handler_at_60_a_second_on_MySql_and_360_on_PgSql_and_MsSql() =>
      await RunScenarioAsync(TessageKind.Tevent, concurrentUnitsOfWork: 1, minTessagesPerSecond: TestEnv.SqlLayer.ValueFor(mySql: 60, pgSql: 360, msSql: 360));

   [PCT] public async Task TenAtOnce_publish_exactly_once_tevents_through_to_the_remote_handler_at_50_a_second_on_MySql_400_on_PgSql_and_320_on_MsSql() =>
      await RunScenarioAsync(TessageKind.Tevent, concurrentUnitsOfWork: 10, minTessagesPerSecond: TestEnv.SqlLayer.ValueFor(mySql: 50, pgSql: 400, msSql: 320));

   //performance: On threadripper's durable MySQL this scenario measured 869 tevents a second on 2026-12-16 and about 235 on 2026-12-20,
   //   while PostgreSQL (2,302 and 2,243) and SQL Server (2,273 and 2,363) stayed the same. Not explained. On 2026-12-16 each scenario ran
   //   in a warmed-up process of its own, on 2026-12-20 all of them in one, and Compze.Tessaging changed in between. The outbox's cleanup
   //   isn't the cause: the runs without it measured the same. To tell a slower build from the way it was measured, run this scenario in a
   //   process of its own on builds from both days. The first numbers are in src/Compze.Tessaging/dev_docs/WIP/one-statement-per-batch.md
   //   at commit d5d3e3b525, the second in dev_docs/measurements/deleting-handled-tessages-at-once-or-keeping-them.md, section 1.
   [PCT] public async Task TenAtOnce_publish_exactly_once_tevents_through_to_an_unordered_remote_handler_at_50_a_second_on_MySql_400_on_PgSql_and_340_on_MsSql() =>
      await RunScenarioAsync(TessageKind.Tevent, concurrentUnitsOfWork: 10, minTessagesPerSecond: TestEnv.SqlLayer.ValueFor(mySql: 50, pgSql: 400, msSql: 340), receiverHandlingOrder: HandlingOrder.Unordered);

   [PCT] public async Task OneAfterAnother_sends_exactly_once_tommands_through_to_the_remote_handler_at_60_a_second_on_MySql_480_on_PgSql_and_350_on_MsSql() =>
      await RunScenarioAsync(TessageKind.Tommand, concurrentUnitsOfWork: 1, minTessagesPerSecond: TestEnv.SqlLayer.ValueFor(mySql: 60, pgSql: 480, msSql: 350));

   //MySQL's limit is 150, and not two thirds of the 265 that was first measured. On MySQL97Durable, four pairs measured 185 to
   //263 a second, with a median of 233 (2026-12-14), and a limit of 180 left no margin for a slow run.
   [PCT] public async Task FourPairsAtOnce_each_publish_exactly_once_tevents_one_after_another_through_to_their_remote_handler_at_150_a_second_on_MySql_1_400_on_PgSql_and_1_300_on_MsSql_in_all() =>
      await RunScenarioAsync(TessageKind.Tevent, concurrentUnitsOfWork: 1, minTessagesPerSecond: TestEnv.SqlLayer.ValueFor(mySql: 150, pgSql: 1400, msSql: 1300), pairs: 4);

   //Delivery in batches improves the delivery of a backlog the most. The limits are about two thirds of the medians of 5 runs on
   //Magnus's workstation, 2026-12-14, against threadripper's servers, which were as durable as production's. The medians, in
   //tevents handled a second counted from the commit, were 721 on MySql, 893 on PgSql and 514 on MsSql. When tessages were
   //delivered one at a time, before delivery in batches, they were 106, 381 and 270.
   [PCT] public async Task A_backlog_published_in_one_unit_of_work_goes_through_to_an_unordered_remote_handler_after_its_commit_at_480_a_second_on_MySql_600_on_PgSql_and_340_on_MsSql() =>
      await RunBacklogAsync(minTeventsPerSecond: TestEnv.SqlLayer.ValueFor(mySql: 480, pgSql: 600, msSql: 340));

   //For a receiver whose handlers take time, order per key gives the largest gain. If tessages are handled one at a time, a
   //handler that takes 20 ms handles about 40 a second. The limits are about two thirds of the medians of 5 runs on Magnus's
   //workstation, 2026-12-18, against its own servers, which were as durable as production's: 392 on MySql, 815 on PgSql and 885
   //on MsSql.
   [PCT] public async Task TenAtOnce_publish_exactly_once_tevents_of_100_keys_through_to_a_remote_handler_that_takes_20_ms_in_order_per_key_at_260_a_second_on_MySql_540_on_PgSql_and_590_on_MsSql() =>
      await RunInOrderPerKeyAsync(minTeventsPerSecond: TestEnv.SqlLayer.ValueFor(mySql: 260, pgSql: 540, msSql: 590));

   const double TargetDurationSeconds = 0.5;

   const int MinTimedTessagesPerPair = 20;

   async Task RunScenarioAsync(TessageKind kind, int concurrentUnitsOfWork, int minTessagesPerSecond, int pairs = 1, HandlingOrder receiverHandlingOrder = HandlingOrder.Ordered)
   {
      var tessagesPerPair = (int)Math.Ceiling(Math.Max(MinTimedTessagesPerPair, minTessagesPerSecond * TargetDurationSeconds / pairs) / concurrentUnitsOfWork) * concurrentUnitsOfWork;
      var tessages = tessagesPerPair * pairs;
      var maxTotal = TimeSpan.FromSeconds((double)tessages / minTessagesPerSecond);

      _sendersAndReceivers.AddRange(1.Through(pairs).Select(_ => new SenderAndReceiver(receiverHandlingOrder)));
      await Task.WhenAll(_sendersAndReceivers.Select(it => it.StartAsync()));

      //ncrunch: no coverage end

      await TransmitAndAwaitHandlingAsync(concurrentUnitsOfWork); //Warmup

      var summary = await TimeAsserter.ExecuteAsync(() => TransmitAndAwaitHandlingAsync(tessagesPerPair),
                                                    maxTotal: maxTotal,
                                                    description: $"{tessages} exactly-once {kind}s through {pairs} {pairs.Pluralize("pair")} of endpoints, {concurrentUnitsOfWork} {concurrentUnitsOfWork.Pluralize("unit")} of work at once in each");
      TestContext.Current.TestOutputHelper!.WriteLine($"Exactly-once tessages handled a second: {tessages / summary.Total.TotalSeconds:F0}, {tessages} in {summary.Total.TotalMilliseconds:F0} ms, the limit {minTessagesPerSecond} a second");
      return;

      //ncrunch: no coverage start
      async Task TransmitAndAwaitHandlingAsync(int countPerPair) =>
         await Task.WhenAll(_sendersAndReceivers.Select(it => it.TransmitAndAwaitHandlingAsync(kind, countPerPair, concurrentUnitsOfWork)));
   }

   const int BacklogSize = 500;

   async Task RunBacklogAsync(int minTeventsPerSecond)
   {
      var pair = new SenderAndReceiver(HandlingOrder.Unordered);
      _sendersAndReceivers.Add(pair);
      await pair.StartAsync();

      //ncrunch: no coverage end

      await pair.PublishBacklogInSingleUnitOfWork(10); //Warmup

      Task? handling = null;
      var summary = await TimeAsserter.ExecuteAsync(() => handling!,
                                                    setup: () => handling = pair.PublishBacklogInSingleUnitOfWork(BacklogSize),
                                                    maxTotal: TimeSpan.FromSeconds((double)BacklogSize / minTeventsPerSecond),
                                                    description: $"the handling of a backlog of {BacklogSize} exactly-once tevents published in one unit of work, from its commit");
      TestContext.Current.TestOutputHelper!.WriteLine($"Exactly-once tevents of a backlog handled a second: {BacklogSize / summary.Total.TotalSeconds:F0}, {BacklogSize} in {summary.Total.TotalMilliseconds:F0} ms, the limit {minTeventsPerSecond} a second");

      //ncrunch: no coverage start
   }

   const int OrderingKeyCount = 100;

   static readonly TimeSpan KeyedHandlerDelay = TimeSpan.FromMilliseconds(20);

   KeyedSenderAndReceiver? _keyedSenderAndReceiver;

   async Task RunInOrderPerKeyAsync(int minTeventsPerSecond)
   {
      var tevents = (int)Math.Ceiling(Math.Max(2 * OrderingKeyCount, minTeventsPerSecond * TargetDurationSeconds) / OrderingKeyCount) * OrderingKeyCount;
      var pair = _keyedSenderAndReceiver = new KeyedSenderAndReceiver();
      await pair.StartAsync();

      //ncrunch: no coverage end

      await pair.PublishAndAwaitHandlingAsync(OrderingKeyCount, OrderingKeyCount, KeyedHandlerDelay); //Warmup

      var summary = await TimeAsserter.ExecuteAsync(() => pair.PublishAndAwaitHandlingAsync(tevents, OrderingKeyCount, KeyedHandlerDelay),
                                                    maxTotal: TimeSpan.FromSeconds((double)tevents / minTeventsPerSecond),
                                                    description: $"{tevents} exactly-once tevents of {OrderingKeyCount} keys, ten units of work at once, through to a handler that takes {KeyedHandlerDelay.TotalMilliseconds} ms, in order per key");
      TestContext.Current.TestOutputHelper!.WriteLine($"Exactly-once tevents handled a second in order per key: {tevents / summary.Total.TotalSeconds:F0}, {tevents} in {summary.Total.TotalMilliseconds:F0} ms, the limit {minTeventsPerSecond} a second");
      pair.OutOfOrderTeventCount.Must().Be(0);

      //ncrunch: no coverage start
   }

   protected override async Task DisposeAsyncInternal()
   {
      foreach(var senderAndReceiver in _sendersAndReceivers) await senderAndReceiver.DisposeAsync();
      if(_keyedSenderAndReceiver != null) await _keyedSenderAndReceiver.DisposeAsync();
   }
}
