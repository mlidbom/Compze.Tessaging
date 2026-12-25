using System.Globalization;
using Compze.Tessaging.Typermedia;

namespace Compze.Tests.AcrossMachines.Lab;

sealed class ConversationOptions
{
   public TimeSpan? Duration { get; private set; }

   public TimeSpan PauseBetweenRounds { get; private set; } = TimeSpan.FromMilliseconds(500);

   public int TueriesPerRound { get; private set; } = 1;

   public int ResponsePayloadCharacters { get; private set; }

   public TimeSpan ResponseDelay { get; private set; } = TimeSpan.Zero;

   public TimeSpan? TueryTimeout { get; private set; }

   public RemoteCallDeadline? NewTueryDeadline => TueryTimeout is {} timeout ? new RemoteCallDeadline(timeout) : null;

   public static ConversationOptions Parse(string[] namesAndValues)
   {
      if(namesAndValues.Length % 2 != 0) throw new ArgumentException($"Every option takes one value. Got: {string.Join(' ', namesAndValues)}");

      var options = new ConversationOptions();
      foreach(var nameAndValue in namesAndValues.Chunk(2))
      {
         var (name, value) = (nameAndValue[0], int.Parse(nameAndValue[1], CultureInfo.InvariantCulture));
         switch(name)
         {
            case "--for":                       options.Duration = TimeSpan.FromSeconds(value); break;
            case "--pause-between-rounds":      options.PauseBetweenRounds = TimeSpan.FromMilliseconds(value); break;
            case "--tueries-per-round":         options.TueriesPerRound = value; break;
            case "--answer-payload-characters": options.ResponsePayloadCharacters = value; break;
            case "--answer-after":              options.ResponseDelay = TimeSpan.FromMilliseconds(value); break;
            case "--deadline":                  options.TueryTimeout = TimeSpan.FromMilliseconds(value); break;
            default:                            throw new ArgumentException($"Unknown option: {name}");
         }
      }
      return options;
   }
}
