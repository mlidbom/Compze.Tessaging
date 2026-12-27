using Compze.Tessaging;

namespace Compze.Tests.AbstractionsOnlyTapi;

public class GuestArrived : IGuestTevent.Arrived
{
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
}
