using Compze.Tessaging.Endpoints;

namespace Compze.Hosting.AcrossMachines._private;

sealed class NamedRegistry
{
   readonly Dictionary<EndpointId, ParticipantAnnouncement> _announcementsByEndpoint = new();

   internal long MembershipVersion { get; private set; }

   internal IReadOnlyList<EndpointAnnouncement> Membership => [.._announcementsByEndpoint.Values.Select(it => it.Announcement)];

   internal void ReplaceParticipantAnnouncements(RegistryParticipant participant, IReadOnlyList<EndpointAnnouncement> announcements)
   {
      RemoveParticipantAnnouncements(participant);
      foreach(var announcement in announcements)
         _announcementsByEndpoint[announcement.EndpointId] = new ParticipantAnnouncement(announcement, participant);
      MembershipVersion++;
   }

   internal void RemoveParticipantAnnouncements(RegistryParticipant participant)
   {
      foreach(var endpointId in _announcementsByEndpoint.Where(it => it.Value.Participant == participant).Select(it => it.Key).ToList())
         _announcementsByEndpoint.Remove(endpointId);
      MembershipVersion++;
   }

   sealed class ParticipantAnnouncement
   {
      internal ParticipantAnnouncement(EndpointAnnouncement announcement, RegistryParticipant participant)
      {
         Announcement = announcement;
         Participant = participant;
      }

      internal EndpointAnnouncement Announcement { get; }
      internal RegistryParticipant Participant { get; }
   }
}
