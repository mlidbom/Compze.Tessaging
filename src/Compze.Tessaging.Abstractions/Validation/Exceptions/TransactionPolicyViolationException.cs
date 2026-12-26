
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging.Validation.Exceptions;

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
