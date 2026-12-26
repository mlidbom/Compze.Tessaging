# Deleting handled tessages immediately, or storing them for a cleanup job

Measured on 2026-12-20, for the topic [Measuring: delete handled tessages at once, or keep them for a cleanup
job](cloyt:topic?id=d7ece0419d194b98b7900496cd760cec).

**The question:** until then, the inbox marked the row of a handled tessage as succeeded, and stored it forever. Should it delete
the row in the unit of work that handles the tessage? Or should it store the rows for some time, and have a cleanup job delete
them in batches when the load is low?

**The result:** Magnus chose to delete immediately. In the inbox, deleting costs almost no throughput at peak load, while a
cleanup job that runs under load reduces it by 3 to 40%. The outbox deletes received tessages in passes a second apart, which was
the fastest of three versions.

Sections 1 to 5 measure the inbox. Section 6 measures the outbox, which was changed after Magnus had chosen.

In the tables, "stores" is the version that marks the row as succeeded, and "deletes" is the version that deletes it.

## How it was measured

- **Machine:** threadripper, an AMD Ryzen Threadripper 1950X with 32 logical processors and 64 GB, reserved for the measurements
  from 07:54 to 09:12 CET. Five orphaned Dropbox crash handlers used about 5 of the 32 logical processors all the time.
- **Databases:** PostgreSQL, MySQL 9.7 and SQL Server on threadripper, through its DbPool service. Every commit waited for the
  disk, as in production. For MySQL, this was its durable server, on port 3306.
- **Code:** one build measured both versions. An environment variable determined whether the inbox completed a handled tessage with
  an `UPDATE` of its row's status, or with a `DELETE` of the row. That code was only for the measurements.
- **Facts:** `ExactlyOnceThroughputPerformanceTests`, with each timed run 20 times longer than usual, 3 to 12 seconds. A class
  that existed only for these measurements covered the rest. Debug build, Microsoft DI, named pipes.
- **The body of each tevent had 70 characters.** Longer bodies make the tables larger, but not the indexes.

## 1. Throughput at peak load: almost no cost on any database

Tessages handled per second. Each value is the median of 3 runs, which alternated between the two versions. The values for MySQL
are from its 3 runs without the other databases: see below.

| Scenario | PostgreSQL stores | deletes | MySQL stores | deletes | SQL Server stores | deletes |
|---|---:|---:|---:|---:|---:|---:|
| One after another, tevents | 633 | 638 | 97 | 97 | 386 | 349 |
| One after another, tommands | 661 | 675 | 107 | 108 | 511 | 530 |
| Ten at once, tevents | 837 | 824 | 124 | 123 | 575 | 590 |
| Ten at once, `HandlingOrder.Unordered` | 2,076 | 2,243 | 231 | 236 | 2,383 | 2,363 |
| Four pairs of endpoints at once, in total | 1,376 | 1,383 | 192 | 191 | 1,112 | 1,118 |
| A backlog from one unit of work | 4,050 | 4,497 | 1,357 | 1,335 | 3,099 | 3,097 |
| Ten at once, ordered per key, 20 ms handler | 632 | 633 | 241 | 242 | 630 | 630 |

- **PostgreSQL:** equal within 2%. Deleting was faster in two scenarios: 11% for the backlog, and 8% for
  `HandlingOrder.Unordered`.
- **MySQL:** equal within 2%.
- **SQL Server:** equal within 4%, except for one tevent after another. There, deleting was 10% slower: 341, 377 and 349, compared
  with 386, 400 and 372.
- **MySQL's first three runs alternated with those of the other databases,** and varied by up to a factor of 2 in both versions.
  Its three runs without the others varied by less than 10%.

## 2. What the server does for each handled tessage

Measured with 4,000 tevents (2,000 on MySQL), first with ten units of work at once, and then as a backlog of the same size. The
counters of PostgreSQL and MySQL are for the whole server. They include the sender's database, whose work is the same in both
versions. The counters of SQL Server are for the receiver's database.

| For each tessage | stores, ten at once | deletes, ten at once | stores, backlog | deletes, backlog |
|---|---:|---:|---:|---:|
| PostgreSQL WAL bytes | 2,484 | 1,825 | 2,673 | 2,024 |
| PostgreSQL WAL records | 26.8 | 21.8 | 28.7 | 23.3 |
| MySQL redo log bytes | 4,262 | 4,412 | 3,140 | 3,366 |
| MySQL buffer pool write requests | 53 | 61 | 37 | 46 |
| SQL Server log bytes, receiver's database | 5,019 | 5,023 | 4,363 | 4,397 |

- **PostgreSQL** writes a quarter less WAL if it deletes. The update changes an indexed column, `Status`, so PostgreSQL writes a
  new copy of the row, and a new entry in each of its four indexes. A delete only marks the row as dead.
- **MySQL** writes 4 to 7% more redo log and makes 15 to 26% more buffer pool write requests if it deletes. A delete marks the row
  and its entries in all four indexes. The update changes the row in place and moves one index entry.
- **SQL Server** writes the same amount of log in both versions.
- **There were no lock waits and no deadlocks,** on any database, in either version.

## 3. A million stored tessages

The receiver's inbox contained a million rows that were marked as succeeded, as it would if they were stored for some time. They
took 343 MB on PostgreSQL, 361 MB on MySQL and 372 MB on SQL Server. Each value is the median of 3 runs, which alternated with a
receiver in the same process whose inbox was empty.

| Tessages per second | empty | a million stored |
|---|---:|---:|
| SQL Server, one after another | 518 | 503 |
| SQL Server, ten at once | 600 | 588 |
| MySQL, one after another | 54 | 56 |
| MySQL, ten at once | 80 | 80 |
| PostgreSQL, one after another | 469 | 629 |
| PostgreSQL, ten at once | 283 | 625 |

The million rows slowed the handling by at most 3%. The runs on PostgreSQL with the empty inbox varied from 248 to 596, so its
values prove nothing.

## 4. The cleanup job

It deleted the oldest rows first, in batches of 1,000, one batch after another, each in its own transaction.

| | PostgreSQL | MySQL | SQL Server |
|---|---:|---:|---:|
| Time to delete the million rows | 12.7 s | 80.6 s | 79.2 s |
| Rows per second | 78,855 | 12,404 | 12,630 |
| One batch, median | 12.8 ms | 57.4 ms | 69.3 ms |
| One batch, 95th percentile | 16.4 ms | 197.5 ms | 174.0 ms |

**Under load,** the job reduced the receiver's throughput:

| Tessages per second | before the job | while it ran | change |
|---|---:|---:|---:|
| PostgreSQL, one after another | 629 | 442 | −30% |
| PostgreSQL, ten at once | 625 | 538 | −14% |
| MySQL, one after another | 56 | 37 | −34% |
| MySQL, ten at once | 80 | 48 | −40% |
| SQL Server, one after another | 503 | 459 | −9% |
| SQL Server, ten at once | 588 | 568 | −3% |

**75 seconds after the job:**

- **SQL Server:** the index on `TessageId`, whose values are random GUIDs, still had 8,342 pages, 65 MB, for the 16,020 rows that
  were left. The pages were 1% full, and the index was 89% fragmented. Handling one tessage after another was then 15% slower than
  with the empty inbox: 480 per second, compared with 563. Ten at once was not affected. The other three indexes had shrunk with
  their rows. A rebuild of the index would probably solve this, but that wasn't measured.
- **PostgreSQL:** 1,016,020 dead rows waited for autovacuum, which hadn't run yet. The table still had its 350 MB. Handling ran at
  full speed: 698 per second, compared with 697.
- **MySQL:** 360 MB in the file were free. InnoDB reuses this space, but never returns it. Handling ran at full speed: 103 per
  second, compared with 103.

**The statement that deletes a batch needs an index in its order.** Its first version selected the rows by `Status` and ordered
them by `GeneratedId`. On MySQL, it then sorted all remaining rows for each batch. A batch took 3 to 5 seconds, so the million
rows would have taken an hour. It was stopped when 836,000 rows were left. The measured version ordered the rows by an index that
existed, on the position in the delivery stream, and a batch took 57 ms. A real job would need an index on the time when each row
was handled.

## 5. Storage after 10,000 handled tessages

Measured on a table that was emptied first. On MySQL, only 3,000 tessages, because its receiver falls minutes behind its sender,
at 130 tessages per second.

| 75 s after the last tessage | stores | deletes |
|---|---|---|
| PostgreSQL | 3.9 MB: 10,000 rows, 10,020 dead rows | 3.1 MB: no rows, 10,020 dead rows that wait for autovacuum |
| MySQL | 97 pages in the table, 35 in its indexes | 1 page in each |
| SQL Server | 4 MB: 515 pages. The index on `TessageId` was 99% fragmented and 66% full | 1 page in each index |

On PostgreSQL, each handled tessage leaves one dead row in both versions: the old copy of the updated row, or the deleted row.

## 6. The outbox

After Magnus had chosen, the outbox was changed to delete what a receiver has received. For each receiver, it retains the last
received row, because the next tessage may declare that row as its predecessor. Three versions were compared with the version
before the change, which stored everything. Each comparison had three runs of each version, which alternated, as in section 1.
This was from 10:04 to 11:03, again with threadripper reserved.

The change of the median, compared with storing everything:

| Scenario | In the acknowledgement's transaction: MySQL | SQL Server | On its own thread: MySQL | SQL Server | In passes a second apart: PostgreSQL | MySQL | SQL Server |
|---|---:|---:|---:|---:|---:|---:|---:|
| One after another, tevents | −14% | −25% | −16% | −6% | +6% | −27% | −4% |
| One after another, tommands | −13% | +40% | −15% | +10% | −14% | −4% | +12% |
| Ten at once, tevents | −4% | −4% | −4% | −2% | +9% | +2% | −3% |
| Ten at once, `HandlingOrder.Unordered` | −10% | −37% | −12% | −6% | +19% | −8% | +1% |
| Four pairs of endpoints at once, in total | −21% | −12% | −23% | −9% | +8% | −2% | −2% |
| A backlog from one unit of work | −18% | −38% | −2% | −6% | +7% | +2% | −3% |
| Ten at once, ordered per key | −25% | −1% | −19% | +0% | −0% | −23% | +1% |

- **In the acknowledgement's transaction:** the delivery stream waited for four more statements for each batch that it delivered.
- **On its own thread:** the delivery stream only marked the rows, but the cleanup committed once for each acknowledgement. On
  MySQL, each commit waits for the disk.
- **In passes a second apart, the version that was chosen:** each pass deletes what the acknowledgements of the last second have
  made obsolete, in one transaction for each receiver. SQL Server was as fast as before, or faster, within 4%. So was PostgreSQL,
  except for tommands one after another, which were 14% slower. MySQL was slower in three scenarios:
  - one tevent after another: 108, 75 and 77 per second, compared with a median of 106
  - ten at once, ordered per key: 186, 184 and 202 per second, compared with a median of 241
  - ten at once, `HandlingOrder.Unordered`: 220, 209 and 220 per second, compared with a median of 240
- **The version before the change also varied from one set of runs to the next.** For example, SQL Server's tommands one after
  another had a median of 511 in section 1, and of 375 and 404 here. Its backlog on PostgreSQL fell to 731 per second in one run,
  and timed out in another. This never happened in the nine runs of the versions that delete.
- **On MySQL, one cleanup statement blocked the numbering for seconds in the scenario with keys.** This is from the logs of the
  runs. In this scenario, in all nine runs of the three versions that delete, a cleanup of up to 500 tessages
  (`MySqlOutboxSqlLayer.DeleteTessagesAsync`) and the update that numbers the outbox's rows both took 6 to 10 seconds, or two or
  three times 2 to 6 seconds, and ended at the same time. For the version that was chosen, it was 9.0, 9.1, and 2.2 and 6.0
  seconds, in runs of 13 to 14 seconds. No other scenario had it, and no run of the version that stores everything. So the cleanup
  and the numbering waited for each other's locks, or for the same one. Why the statement took so long isn't known.
- **It isn't known why MySQL is slower with one tevent after another.** A guess that wasn't measured: the outbox's dispatching
  rows have a foreign key to its tessage rows. When a tessage row is deleted, InnoDB locks the place in the index where its
  dispatching rows would be, and inserts of new rows may wait for that lock.
- **On MySQL, the two versions that were rejected also caused deadlocks.** The victims were the numbering and, once, the cleanup,
  and were retried. The version that was chosen had none.

The medians behind the last three columns, in tessages per second:

| Scenario | PostgreSQL before | in passes | MySQL before | in passes | SQL Server before | in passes |
|---|---:|---:|---:|---:|---:|---:|
| One after another, tevents | 657 | 696 | 106 | 77 | 520 | 500 |
| One after another, tommands | 645 | 556 | 102 | 98 | 404 | 453 |
| Ten at once, tevents | 729 | 797 | 126 | 129 | 596 | 581 |
| Ten at once, `HandlingOrder.Unordered` | 2,352 | 2,806 | 240 | 220 | 2,428 | 2,464 |
| Four pairs of endpoints at once, in total | 1,176 | 1,269 | 192 | 188 | 1,146 | 1,128 |
| A backlog from one unit of work | 4,261 | 4,552 | 1,283 | 1,304 | 3,186 | 3,088 |
| Ten at once, ordered per key | 633 | 632 | 241 | 186 | 630 | 634 |

## Incidents during the runs

- **The first storage runs were repeated.** They measured tables that an earlier fact had enlarged in a pooled database, and
  MySQL's receiver fell more than 30 seconds behind its sender. The second runs used emptied tables, and gave the receiver ten
  minutes to catch up. Section 5 has the second runs.
- **Deskmancer copied files to threadripper until 6 seconds into the first run.** This was during the run's start, before anything
  was timed.
