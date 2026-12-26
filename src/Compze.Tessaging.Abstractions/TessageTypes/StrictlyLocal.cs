using Compze.Abstractions;

namespace Compze.Tessaging.TessageTypes;

///<summary>Contains the base classes of tueries and tommands that are executed in the process of their caller.</summary>
public static class StrictlyLocal
{
   ///<summary>Contains the base class of <see cref="IStrictlyLocalTuery{TTuery,TResult}"/>s, and a tuery for an<br/>
   /// entity.</summary>
   public static class Tueries
   {
#pragma warning disable CA1724 //Class name conflicts with namespace name.
      ///<summary>The base class of an <see cref="IStrictlyLocalTuery{TTuery,TResult}"/>.<br/>
      /// <typeparamref name="TTuery"/> is the type of the tuery itself.</summary>
      public abstract class StrictlyLocalTuery<TTuery, TResult> : IStrictlyLocalTuery<TTuery, TResult> where TTuery : StrictlyLocalTuery<TTuery, TResult> where TResult : class;
#pragma warning restore CA1724 //

      ///<summary>A tuery that gets the entity that <see cref="EntityId"/> identifies.</summary>
      ///<param name="entityId">The id of the entity.</param>
      public sealed class EntityLink<TResult>(EntityId entityId) : StrictlyLocalTuery<EntityLink<TResult>, TResult>
         where TResult : class, IEntity
      {
         ///<summary>The id of the entity.</summary>
         public EntityId EntityId { get; private set; } = entityId;
      }
   }

   ///<summary>Contains the base classes of <see cref="IStrictlyLocalTommand"/>s.</summary>
   public static class Tommands
   {
      ///<summary>The base class of an <see cref="IStrictlyLocalTommand"/>.</summary>
      public abstract class StrictlyLocalTommand : IStrictlyLocalTommand;

      ///<summary>The base class of an <see cref="IStrictlyLocalTommand{TResult}"/>.</summary>
      public abstract class StrictlyLocalTommand<TResult> : StrictlyLocalTommand, IStrictlyLocalTommand<TResult> where TResult : class;
   }
}
