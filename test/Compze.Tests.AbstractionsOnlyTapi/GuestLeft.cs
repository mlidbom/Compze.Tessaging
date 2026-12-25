using Compze.Tessaging;

namespace Compze.Tests.AbstractionsOnlyTapi;

public class GuestLeft : IGuestTevent.Left
{
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
}
