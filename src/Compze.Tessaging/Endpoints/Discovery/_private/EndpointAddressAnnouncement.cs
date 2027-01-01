using Compze.Internals.Contracts;
using Compze.Tessaging.Endpoints.Discovery._internal;
using Compze.Threading;

namespace Compze.Tessaging.Endpoints.Discovery._private;

sealed class EndpointAddressAnnouncement
{
   readonly IMonitor _monitor = IMonitor.New();
   readonly EndpointId _endpoint;
   readonly IReadOnlyList<IEndpointAddressAnnouncer> _announcers;
   EndpointAddress? _announcedAddress;
   TimeSpan? _successorAnnouncementTimeout;
   bool _isRetracted;
   readonly TaskCompletionSource _successorExpected = new(TaskCreationOptions.RunContinuationsAsynchronously);

   internal EndpointAddressAnnouncement(EndpointId endpoint, IReadOnlyList<IEndpointAddressAnnouncer> announcers)
   {
      _endpoint = endpoint;
      _announcers = announcers;
   }

   ///<summary>Completes when <see cref="ExpectSuccessor"/> is called, unless <see cref="Retract"/> has been called before.</summary>
   internal Task SuccessorExpected => _successorExpected.Task;

   internal bool IsAnnounced => _monitor.Locked(() => _announcedAddress != null);

   internal void Announce(EndpointAddress address) => _monitor.Locked(() =>
   {
      State.Assert(_announcedAddress == null, $"The address of endpoint {_endpoint} is already announced.");
      _announcedAddress = address;
      AnnounceAddress(address);
   });

   internal void ReannounceIfActive() => _monitor.Locked(() =>
   {
      if(_announcedAddress is {} address) AnnounceAddress(address);
   });

   internal void ExpectSuccessor(TimeSpan successorAnnouncementTimeout) => _monitor.Locked(() =>
   {
      if(_isRetracted) return;
      _successorAnnouncementTimeout = successorAnnouncementTimeout;
      _successorExpected.TrySetResult();
   });

   internal void Retract(Action<string> reportStopPhase) => _monitor.Locked(() =>
   {
      _isRetracted = true;
      if(_announcedAddress is not {} address) return;
      _announcedAddress = null;
      foreach(var announcer in _announcers)
      {
         reportStopPhase($"retracting its address in {announcer.GetType().Name}.{nameof(IEndpointAddressAnnouncer.RetractEndpointAddress)} on managed thread {Environment.CurrentManagedThreadId}");
         RetractAddress(announcer, address);
      }
   });

   void RetractAddress(IEndpointAddressAnnouncer announcer, EndpointAddress address)
   {
      if(_successorAnnouncementTimeout is {} successorAnnouncementTimeout && announcer is IHandoverAwareEndpointAddressAnnouncer handoverAnnouncer)
         handoverAnnouncer.RetractEndpointAddressForSuccessor(_endpoint, address, successorAnnouncementTimeout);
      else
         announcer.RetractEndpointAddress(_endpoint, address);
   }

   void AnnounceAddress(EndpointAddress address)
   {
      foreach(var announcer in _announcers)
         announcer.AnnounceEndpointAddress(_endpoint, address);
   }
}
