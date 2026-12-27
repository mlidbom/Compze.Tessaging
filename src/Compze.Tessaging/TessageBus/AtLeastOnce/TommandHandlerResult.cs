using Compze.Internals.Contracts;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.TessageBus.AtLeastOnce;

///<summary>The tessages that a nontransactional tommand handler returns: exactly-once tevents to publish, and<br/>
/// at-least-once or exactly-once tommands to send. It can be empty. They are published and sent in the given<br/>
/// order, in the transaction that completes the tommand.</summary>
public sealed class TommandHandlerResult
{
   internal IReadOnlyList<IAtLeastOnceTessage> Tessages { get; }

   ///<summary>Creates a result of <paramref name="tessages"/>, in the order in which they are to be published and<br/>
   /// sent.</summary>
   ///<exception cref="ArgumentException">A tessage is neither an <see cref="IExactlyOnceTevent"/> nor an<br/>
   /// <see cref="IAtLeastOnceTommand"/>. A tevent must not have an <see cref="IPublisherTevent{TTevent}"/><br/>
   /// wrapper.</exception>
   public TommandHandlerResult(params IAtLeastOnceTessage[] tessages)
   {
      Argument.NotNull(tessages);
      Tessages = [..tessages];
      foreach(var tessage in Tessages)
      {
         Argument.Assert(tessage is IExactlyOnceTevent ^ tessage is IAtLeastOnceTommand,
                         () => "Each result item must be either an exactly-once tevent or an at-least-once tommand.");
         Argument.NotNull(tessage.Id);
      }
   }
}
