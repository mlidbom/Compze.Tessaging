using Compze.Tessaging._internal.SqlLayer;
using Compze.Tessaging.Endpoints;

namespace Compze.Tessaging.TessageBus._private.RemovedTypes;

sealed partial class PendingTessageTypesRemovedException : InvalidOperationException
{
   internal PendingTessageTypesRemovedException(EndpointConfiguration endpoint, IReadOnlyList<Section> sections, string databaseDescription, DeletionSqlDialect dialect)
      : base($"""
              The endpoint {endpoint.Name} ({endpoint.Id}) cannot start, because it still has tessages to send, handle or publish whose types no longer exist in its code, or are no longer mapped.

              {string.Join($"{Environment.NewLine}{Environment.NewLine}", sections.Select(it => it.Text))}

              The endpoint has not sent, handled or published any of them. You have these options:

              - To have them sent, handled and published, run the earlier version of the application, which has the types. If this version took the endpoint over from the earlier version, that version has stopped, and you must start it again. This version can start when none of the tessages are left. A tessage can be sent only while the endpoint that receives it is running.
              - If a type or its type mapping was removed by mistake, restore it.
              - If the tessages are no longer needed, delete them with the SQL below, in the database {databaseDescription}. First stop every process that runs the endpoint, whatever its version. A running process has the tessages in memory, and may still send or handle them.

              {string.Join(Environment.NewLine, dialect.SessionSettings.Concat(sections.SelectMany(it => it.DeletionStatements)))}
              """.ReplaceLineEndings()) {}
}
