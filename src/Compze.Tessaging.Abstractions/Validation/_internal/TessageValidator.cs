using System.Transactions;
using Compze.Internals.Contracts;
using Compze.Tessaging.TessageTypes;
using Compze.Tessaging.Validation.Exceptions;
using Compze.Tessaging.Validation._private;

namespace Compze.Tessaging.Validation._internal;

static class TessageValidator
{
   public static void AssertValidToExecuteLocally(ITessage tessage)
   {
      AssertCommonRules(tessage);

      if(tessage is IMustBeSentTransactionally && Transaction.Current == null)
         throw new MissingTransactionException(tessage);
   }

   public static void AssertValidToSendRemote(ITessage tessage)
   {
      AssertCommonRules(tessage);

#pragma warning disable IDE0010
      switch(tessage)
      {
         case IStrictlyLocalTessage strictlyLocalTessage:
            throw new StrictlyLocalTessageRemoteSendException(strictlyLocalTessage);
         case IEndpointAddressedTypermediaTessage { Endpoint: null }:
            throw new UnaddressedTessageException(tessage);
         case IMustBeSentTransactionally when Transaction.Current == null:
            throw new MissingTransactionException(tessage);
         case ICannotBeSentRemotelyFromWithinTransaction when Transaction.Current != null:
            throw new TransactionPresentException(tessage);
      }
#pragma warning restore IDE0010
   }

   static void AssertCommonRules(ITessage tessage)
   {
      Argument.NotNull(tessage);
      TessageTypeInspector.AssertValid(tessage.GetType());
      if(tessage is ITommand tommand) TommandValidator.AssertTommandIsValid(tommand);
   }

   internal static TResult RequireResult<TResult>(ITypermediaTessage<TResult> tessage, TResult result) where TResult : class =>
      result ?? throw new NullTessageResultException(tessage.GetType(), tessage.ResultType);

   internal sealed class NullTessageResultException(Type tessageType, Type resultType)
      : InvalidOperationException($"The handler for {tessageType} returned null. Its declared result type is {resultType}.");

   class MissingTransactionException(ITessage tessage) :
      TransactionPolicyViolationException($"{tessage.GetType().FullName} implements {typeof(IMustBeSentTransactionally).FullName}, but there is no ambient transaction.");

   class UnaddressedTessageException(ITessage tessage) :
      Exception($"{tessage.GetType().FullName} implements {typeof(IEndpointAddressedTypermediaTessage).FullName}, but its {nameof(IEndpointAddressedTypermediaTessage.Endpoint)} is null. The code that creates the tessage must set it to the id of the endpoint that the tessage is addressed to.");

   class TransactionPresentException(ITessage tessage) :
      TransactionPolicyViolationException($"{tessage.GetType().FullName} implements {typeof(ICannotBeSentRemotelyFromWithinTransaction).FullName}, but there is an ambient transaction.");

   class StrictlyLocalTessageRemoteSendException(IStrictlyLocalTessage tessage) : Exception(GetErrorMessage(tessage))
   {
      static string GetErrorMessage(IStrictlyLocalTessage tessage) => $"""


                                                                                               {tessage.GetType().FullName} cannot be sent remotely because it implements {typeof(IStrictlyLocalTessage)}.
                                                                                               Tessages that implement this interface are designed to be used only locally.

                                                                                               """;
   }
}
