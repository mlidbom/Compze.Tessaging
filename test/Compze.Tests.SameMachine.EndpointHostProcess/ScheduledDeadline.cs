using Compze.Tessaging;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tests.SameMachine.EndpointHostProcess;

public interface IDeadlineTevent : IExactlyOnceTevent
{
   interface Elapsed : IDeadlineTevent;
}

public sealed class ScheduledDeadline : IDeadlineTevent.Elapsed
{
   public TessageId Id { get; private set; } = TessageId.New();
   public string PublicationGateName => $"Compze-scheduled-publication-{Id}";
}
