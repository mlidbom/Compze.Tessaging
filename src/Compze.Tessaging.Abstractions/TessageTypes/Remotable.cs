using Compze.Abstractions;
using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints;

// ReSharper disable RedundantNameQualifier
// ReSharper disable UnusedTypeParameter
// ReSharper disable MemberHidesStaticFromOuterClass
// ReSharper disable once PropertyCanBeMadeInitOnly.Global serializers need setters.

namespace Compze.Tessaging.TessageTypes;

///<summary>Contains the base classes of tueries and tommands that can be sent to other endpoints.</summary>
public static class Remotable
{
   ///<summary>Contains the base classes of <see cref="IAtMostOnceTypermediaTommand"/>s.</summary>
   public static class AtMostOnce
   {
      //Todo:review: How can we prevent UI's from just defaulting to using a constructor that creates a new guid?
      ///<summary>The base class of an <see cref="IAtMostOnceTypermediaTommand"/>.</summary>
      public class AtMostOnceTypermediaTommand : IAtMostOnceTypermediaTommand
      {
         ///<inheritdoc/>
         public TessageId Id { get; protected set; } = TessageId.New();
      }

      ///<summary>The base class of an <see cref="IAtMostOnceTypermediaTommand{TResult}"/>.</summary>
      public class AtMostOnceTypermediaTommand<TResult> : AtMostOnceTypermediaTommand, IAtMostOnceTypermediaTommand<TResult> where TResult : class
      {
         ///<summary>Creates a tommand with a new id.</summary>
         protected AtMostOnceTypermediaTommand() {}
      }

      ///<summary>The base class of an <see cref="IAtMostOnceTypermediaTommand"/> that is addressed to one<br/>
      /// endpoint. See <see cref="IEndpointAddressedTypermediaTessage"/>.</summary>
      public abstract class EndpointAddressedTypermediaTommand : AtMostOnceTypermediaTommand, IEndpointAddressedTypermediaTommand
      {
         ///<summary>Creates a tommand that only <paramref name="endpoint"/> executes.</summary>
         protected EndpointAddressedTypermediaTommand(EndpointId endpoint)
         {
            Argument.NotNull(endpoint);
            Endpoint = endpoint;
         }

         ///<inheritdoc/>
         public EndpointId Endpoint { get; }
      }

      ///<summary>The base class of an <see cref="IAtMostOnceTypermediaTommand{TResult}"/> that is addressed to one<br/>
      /// endpoint. See <see cref="IEndpointAddressedTypermediaTessage"/>.</summary>
      public abstract class EndpointAddressedTypermediaTommand<TResult> : EndpointAddressedTypermediaTommand, IAtMostOnceTypermediaTommand<TResult>, IEndpointAddressedTypermediaTommand<TResult> where TResult : class
      {
         ///<summary>Creates a tommand that only <paramref name="endpoint"/> executes.</summary>
         protected EndpointAddressedTypermediaTommand(EndpointId endpoint) : base(endpoint) {}
      }
   }

   ///<summary>Contains the base classes of tueries, and of <see cref="INonTransactionalTypermediaTommand"/>s.<br/>
   /// Their handlers run outside any transaction.</summary>
   public static class NonTransactional
   {
      ///<summary>Contains the base classes of <see cref="IRemotableTuery{TResult}"/>s.</summary>
      public static class Tueries
      {
#pragma warning disable CA1724 //Class name conflicts with namespace name.
         ///<summary>The base class of an <see cref="IRemotableTuery{TResult}"/>.</summary>
         public abstract class Tuery<TResult> : IRemotableTuery<TResult> where TResult : class;
#pragma warning restore CA1724 //Class name conflicts with namespace name.

         ///<summary>The base class of an <see cref="IRemotableTuery{TResult}"/> that is addressed to one endpoint.<br/>
         /// See <see cref="IEndpointAddressedTypermediaTessage"/>.</summary>
         public abstract class EndpointAddressedTuery<TResult> : Tuery<TResult>, IEndpointAddressedTuery<TResult> where TResult : class
         {
            ///<summary>Creates a tuery that only <paramref name="endpoint"/> executes.</summary>
            protected EndpointAddressedTuery(EndpointId endpoint)
            {
               Argument.NotNull(endpoint);
               Endpoint = endpoint;
            }

            ///<inheritdoc/>
            public EndpointId Endpoint { get; }
         }

         ///<summary>A tuery that gets the <typeparamref name="TResult"/> of the taggregate that<br/>
         /// <see cref="TaggregateId"/> identifies.</summary>
         public class TaggregateLink<TResult> : Remotable.NonTransactional.Tueries.Tuery<TResult> where TResult : class
         {
            ///<summary>Used only by the serializer.</summary>
            [Obsolete("Used by serializer", error:true)]
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.
            // ReSharper disable once UnusedMember.Global
            public TaggregateLink() {}
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider adding the 'required' modifier or declaring as nullable.
            ///<summary>Creates a tuery for the taggregate with the id <paramref name="taggregateId"/>.</summary>
            public TaggregateLink(EntityId taggregateId) => TaggregateId = taggregateId;
            ///<summary>The id of the taggregate.</summary>
            public EntityId TaggregateId { get; private set; }
         }

         ///<summary>A tuery that creates its own result, with the parameterless constructor of<br/>
         /// <typeparamref name="TResult"/>. Use it for the start of a typermedia API.</summary>
         public class NewableResultLink<TResult> : Tuery<TResult>, IRemotableResultCreatingTuery<TResult> where TResult : class
         {
            static readonly Func<TResult> Constructor = Internals.SystemBX.ReflectionBX.Constructor.For<TResult>.DefaultConstructor.Instance;
            ///<inheritdoc/>
            public TResult CreateResult() => Constructor();
         }
      }

      ///<summary>Contains the base classes of <see cref="INonTransactionalTypermediaTommand"/>s.</summary>
      public static class Tommands
      {
         ///<summary>The base class of an <see cref="INonTransactionalTypermediaTommand"/>.</summary>
         public abstract class TypermediaTommand : INonTransactionalTypermediaTommand;

         ///<summary>The base class of an <see cref="INonTransactionalTypermediaTommand{TResult}"/>.</summary>
         public abstract class TypermediaTommand<TResult> : TypermediaTommand, INonTransactionalTypermediaTommand<TResult> where TResult : class;

         ///<summary>The base class of an <see cref="INonTransactionalTypermediaTommand"/> that is addressed to one<br/>
         /// endpoint. See <see cref="IEndpointAddressedTypermediaTessage"/>.</summary>
         public abstract class EndpointAddressedTypermediaTommand : TypermediaTommand, IEndpointAddressedTypermediaTommand
         {
            ///<summary>Creates a tommand that only <paramref name="endpoint"/> executes.</summary>
            protected EndpointAddressedTypermediaTommand(EndpointId endpoint)
            {
               Argument.NotNull(endpoint);
               Endpoint = endpoint;
            }

            ///<inheritdoc/>
            public EndpointId Endpoint { get; }
         }

         ///<summary>The base class of an <see cref="INonTransactionalTypermediaTommand{TResult}"/> that is<br/>
         /// addressed to one endpoint. See <see cref="IEndpointAddressedTypermediaTessage"/>.</summary>
         public abstract class EndpointAddressedTypermediaTommand<TResult> : EndpointAddressedTypermediaTommand, INonTransactionalTypermediaTommand<TResult>, IEndpointAddressedTypermediaTommand<TResult> where TResult : class
         {
            ///<summary>Creates a tommand that only <paramref name="endpoint"/> executes.</summary>
            protected EndpointAddressedTypermediaTommand(EndpointId endpoint) : base(endpoint) {}
         }
      }
   }

   ///<summary>Contains the base class of <see cref="IExactlyOnceTommand"/>s.</summary>
   public static class ExactlyOnce
   {
      ///<summary>The base class of an <see cref="IExactlyOnceTommand"/>.</summary>
      public class Tommand : IExactlyOnceTommand
      {
         ///<inheritdoc/>
         public TessageId Id { get; private set; }

         ///<summary>Creates a tommand with a new id.</summary>
         protected Tommand()
            : this(Guid.CreateVersion7()) {}

         Tommand(Guid id) => Id = new TessageId(id);
      }
   }
}
