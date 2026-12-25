namespace Compze.Tessaging.TessageBus._internal.AtLeastOnce;

sealed class TommandRunnerOwnershipState(Guid storeId, Guid? lockDomainId, Guid? generation, string? location, string? machineId)
{
   internal Guid StoreId { get; } = storeId;

   internal Guid? LockDomainId { get; } = lockDomainId;

   internal Guid? Generation { get; } = generation;

   internal string? Location { get; } = location;

   internal string? MachineId { get; } = machineId;

   internal static TommandRunnerOwnershipState Create() => new(Guid.NewGuid(), null, null, null, null);

   internal bool IsInLockDomain(Guid lockDomainId, string? machineId) => LockDomainId == lockDomainId && MachineId == machineId;

   internal bool IsOpenIn(Guid? lockDomainId, string? machineId) => Generation != null && lockDomainId is {} domain && IsInLockDomain(domain, machineId);

   internal TommandRunnerOwnershipState WithOpenGeneration(Guid lockDomainId, string? machineId, Guid generation) =>
      new(StoreId, lockDomainId, generation, $"{Environment.MachineName} ({Environment.UserName})", machineId);

   internal TommandRunnerOwnershipState WithClosedGeneration() => new(StoreId, LockDomainId, null, Location, MachineId);
}
