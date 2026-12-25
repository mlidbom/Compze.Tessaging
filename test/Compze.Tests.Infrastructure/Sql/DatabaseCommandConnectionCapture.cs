using System.Data.Common;
using System.Diagnostics;
using Compze.Threading.Tasks;

namespace Compze.Tests.Infrastructure.Sql;

public sealed class DatabaseCommandConnectionCapture : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
{
   static readonly AsyncLocal<DatabaseCommandConnectionCapture?> CurrentCapture = new();

   readonly int? _fixtureThread;
   readonly Func<DbCommand, bool> _matches;
   DbConnection? _connection;
   IDisposable? _commands;

   DatabaseCommandConnectionCapture(Func<DbCommand, bool> matches, int? fixtureThread)
   {
      _matches = matches;
      _fixtureThread = fixtureThread;
   }

   public static DbConnection Capture(Action setup, Func<DbCommand, bool> matches)
   {
      var capture = new DatabaseCommandConnectionCapture(matches, Environment.CurrentManagedThreadId);
      using var listeners = DiagnosticListener.AllListeners.Subscribe(capture);
      try
      {
         setup();
         return capture._connection ?? throw new InvalidOperationException("The fixture did not run its expected database command.");
      }
      finally
      {
         capture._commands?.Dispose();
      }
   }

   public static async Task<DbConnection> CaptureAsync(Func<Task> setup, Func<DbCommand, bool> matches)
   {
      var capture = new DatabaseCommandConnectionCapture(matches, fixtureThread: null);
      using var listeners = DiagnosticListener.AllListeners.Subscribe(capture);
      try
      {
         CurrentCapture.Value = capture;
         await setup().caf();
         return capture._connection ?? throw new InvalidOperationException("The fixture did not run its expected database command.");
      }
      finally
      {
         capture._commands?.Dispose();
      }
   }

   bool IsFixtureCommand() => _fixtureThread is {} fixtureThread ? Environment.CurrentManagedThreadId == fixtureThread : CurrentCapture.Value == this;

   void IObserver<DiagnosticListener>.OnNext(DiagnosticListener listener)
   {
      if(listener.Name == "Compze.Sql.Specifications")
         _commands = listener.Subscribe(this, eventName => eventName == "CommandTextAssigned");
   }

   void IObserver<KeyValuePair<string, object?>>.OnNext(KeyValuePair<string, object?> entry)
   {
      if(IsFixtureCommand() && entry.Value is DbCommand command && _matches(command))
         _connection = command.Connection;
   }

   public void OnCompleted() {}
   public void OnError(Exception error) => throw new InvalidOperationException("Observing the fixture's database command failed.", error);
}
