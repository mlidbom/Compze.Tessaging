using System.Reflection;
using Compze.Internals.SystemBX.CollectionsBX.GenericBX;
using Compze.Internals.SystemBX.ReflectionBX;
using Compze.Tessaging.TessageTypes;
using Compze.Threading;

namespace Compze.Tessaging.Validation._private;

static class TessageTypeInspector
{
   static readonly TessageTypeDesignRule[] TessageTypeDesignRules =
   [
      new TessageInterfaceRequirement(),
      new TommandTeventExclusion(),
      new TommandTueryExclusion(),
      new TeventTueryExclusion(),
      new RemotableStrictlyLocalExclusion(),
      new TransactionalSenderConflictRule(),
      new GenericWrapperTeventCovarianceRule()
   ];

   static readonly IMonitor Monitor = IMonitor.New();

   static IReadOnlySet<Type> _successfullyInspectedSubscribableTypes = new HashSet<Type>();
   public static void AssertValidForSubscription(Type type)
   {
      if(_successfullyInspectedSubscribableTypes.Contains(type)) return;

      Monitor.Locked(() =>
      {
         if(!type.Is<ITevent>()) throw new Exception($"You can only subscribe to subtypes of {typeof(ITevent).GetFullNameCompilable()}");
         if(!type.IsInterface) throw new Exception($"{type.GetFullNameCompilable()} is not an interface. You can subscribe only to tevent interfaces, not to classes. Classes do not support multiple inheritance, so semantic routing could not be guaranteed.");
         AssertDesignRules(type);
         Interlocked.Exchange(ref _successfullyInspectedSubscribableTypes, _successfullyInspectedSubscribableTypes.AddToCopy(type));
      });
   }

   static IReadOnlySet<Type> _successfullyInspectedTypes = new HashSet<Type>();
   public static void AssertValid(Type type)
   {
      if(_successfullyInspectedTypes.Contains(type)) return;

      Monitor.Locked(() =>
      {
         if(_successfullyInspectedTypes.Contains(type)) return;

         AssertDesignRules(type);

         Interlocked.Exchange(ref _successfullyInspectedTypes, _successfullyInspectedTypes.AddToCopy(type));
      });
   }

   static void AssertDesignRules(Type type)
   {
      foreach(var rule in TessageTypeDesignRules) rule.AssertFulfilledBy(type);
   }

   abstract class TessageTypeDesignRule
   {
      internal abstract void AssertFulfilledBy(Type type);
   }

   abstract class SimpleTessageTypeDesignRule : TessageTypeDesignRule
   {
      protected abstract bool IsInvalid(Type type);
      protected abstract string GetViolationMessage(Type type);

      internal override void AssertFulfilledBy(Type type)
      {
         if(IsInvalid(type))
         {
            throw new TessageTypeDesignViolationException(GetViolationMessage(type));
         }
      }
   }

   class TessageInterfaceRequirement : SimpleTessageTypeDesignRule
   {
      protected override bool IsInvalid(Type type) => !type.Implements<ITessage>();
      protected override string GetViolationMessage(Type type) => $"{type.GetFullNameCompilable()} does not implement {typeof(ITessage).GetFullNameCompilable()}";
   }

   class MutuallyExclusiveInterfaces<TInterface1, TInterface2> : SimpleTessageTypeDesignRule
   {
      protected override bool IsInvalid(Type type) => typeof(TInterface1).IsAssignableFrom(type) && typeof(TInterface2).IsAssignableFrom(type);
      protected override string GetViolationMessage(Type type) => $"{type.GetFullNameCompilable()} implements both {typeof(TInterface1).GetFullNameCompilable()} and {typeof(TInterface2).GetFullNameCompilable()}";
   }

   class TommandTeventExclusion : MutuallyExclusiveInterfaces<ITommand, ITevent>;

   class TommandTueryExclusion : MutuallyExclusiveInterfaces<ITommand, ITuery<object>>;

   class TeventTueryExclusion : MutuallyExclusiveInterfaces<ITevent, ITuery<object>>;

   class RemotableStrictlyLocalExclusion : MutuallyExclusiveInterfaces<IRemotableTessage, IStrictlyLocalTessage>;

   //Todo: Resolve the contradiction in the transaction markers. The explicit local exemption is temporary.
   //   A strictly local tessage can require a transactional sender because it can never be sent remotely.
   class TransactionalSenderConflictRule : SimpleTessageTypeDesignRule
   {
      protected override bool IsInvalid(Type type) => type.Is<IMustBeSentTransactionally>()
                                                   && type.Is<ICannotBeSentRemotelyFromWithinTransaction>()
                                                   && !type.Is<IStrictlyLocalTessage>();

      protected override string GetViolationMessage(Type type) =>
         $"{type.GetFullNameCompilable()} implements both {typeof(IMustBeSentTransactionally).GetFullNameCompilable()} and {typeof(ICannotBeSentRemotelyFromWithinTransaction).GetFullNameCompilable()}, but not {typeof(IStrictlyLocalTessage).GetFullNameCompilable()}. For a tessage that can be sent remotely, the first two interfaces contradict each other: one requires that the tessage is sent from within a transaction, and the other forbids this. If the tessage is never sent remotely, make it implement {typeof(IStrictlyLocalTessage).GetFullNameCompilable()}. Otherwise, remove one of the two transactional interfaces.";
   }

   class GenericWrapperTeventCovarianceRule : TessageTypeDesignRule
   {
      internal override void AssertFulfilledBy(Type type)
      {
         if(type.Is<IPublisherTevent<ITevent>>())
         {
            var allInterfaces = type.GetInterfaces().ToList();
            if(type.IsInterface) allInterfaces.Add(type);

            var wrapperInterfaces = allInterfaces.Where(@interface => @interface.Is<IPublisherTevent<ITevent>>()).ToArray();
            var nonGeneric = wrapperInterfaces.FirstOrDefault(@interface => !@interface.IsGenericType);
            if(nonGeneric != null) throw new TessageTypeDesignViolationException($"{nonGeneric.GetFullNameCompilable()} implements {typeof(IPublisherTevent<>).GetFullNameCompilable()} but is not generic. Tevents are routed through the covariant type parameter of their wrapper interface, so a wrapper interface must be generic.");

            var nonCovariantWrapper = wrapperInterfaces.FirstOrDefault(@interface => !@interface.GetGenericTypeDefinition().GetGenericArguments()[0].GenericParameterAttributes.HasFlag(GenericParameterAttributes.Covariant));
            if(nonCovariantWrapper != null) throw new TessageTypeDesignViolationException($"{nonCovariantWrapper.GetFullNameCompilable()} implements {typeof(IPublisherTevent<>).GetFullNameCompilable()} but its type parameter is not covariant. Declare the type parameter as covariant (out). Otherwise, a wrapper of a derived tevent type cannot be assigned to a wrapper of its base type, and tevents of the derived type are not routed to subscribers to the base type.");
         }
      }
   }
}
