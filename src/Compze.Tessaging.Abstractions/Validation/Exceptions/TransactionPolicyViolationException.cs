
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Validation.Exceptions;

///<summary>Thrown when a tessage is sent or executed in violation of its transaction requirement: an<br/>
/// <see cref="TessageTypes.IMustBeSentTransactionally"/> without an ambient transaction, or an<br/>
/// <see cref="TessageTypes.ICannotBeSentRemotelyFromWithinTransaction"/> inside one.</summary>
///<param name="message">Describes the violation.</param>
public class TransactionPolicyViolationException(string message) : Exception(message + TransactionPolicyRationale)
{
   static readonly string TransactionPolicyRationale = $"""


                                                        Rules for sending tessages, which prevent intermittent bugs that corrupt data:

                                                        * A tessage that implements {typeof(ICannotBeSentRemotelyFromWithinTransaction).FullName} cannot be sent remotely from within a transaction.
                                                        The transaction cannot include such a tessage. To send it anyway, suppress the current transaction before you send it.

                                                        * A tessage that implements {typeof(IMustBeSentTransactionally).FullName} can be sent only from within a transaction.
                                                        Without a transaction, the guarantees of the tessage, such as exactly-once delivery, would be lost.


                                                        """;
}
