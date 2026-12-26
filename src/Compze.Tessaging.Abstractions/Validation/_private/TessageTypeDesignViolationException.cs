namespace Compze.Tessaging.Validation._private;

internal class TessageTypeDesignViolationException(string violation) : Exception(violation + TypeDesignRationale)
{
   public string Violation { get; } = violation;

   const string TypeDesignRationale = """


                                      Rationale: 
                                      The interfaces that a tessage type implements determine how its tessages are delivered and handled.
                                      Some interfaces contradict each other, so a type cannot implement both.
                                      Some interfaces require that the type also implements another interface.

                                      """;
}
