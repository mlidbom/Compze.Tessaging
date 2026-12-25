using Compze.Tessaging.TessageTypes;
using Compze.Tests.AbstractionsOnlyTapi;

namespace Compze.Tessaging.Specifications.Administration.RemovedTypes;

public static class Library
{
   public class Book;

   public class ArchiveTommand<TContents> : Remotable.ExactlyOnce.Tommand
   {
      public required TContents Contents { get; set; }
   }
}

public class PatronArrived : IGuestTevent.Arrived
{
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
}

public class RegularArrived : IGuestTevent.Arrived
{
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
}

public class AnnouncedVisit : IGuestTevent.Arrived
{
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
}

public class RecordedVisit : IGuestTevent
{
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
}

public class GuestArrivedWithLuggage<TLuggage> : IGuestTevent.Arrived
{
   public TessageId Id { get; set; } = TessageId.New();
   public string Name { get; set; } = "";
   public TLuggage? Luggage { get; set; }
}
