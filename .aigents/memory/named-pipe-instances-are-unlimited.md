---
name: named-pipe-instances-are-unlimited
description: "Never make a named pipe's listener fail by opening all its instances: the only limit is the machine's resources. Deny CreateNewInstance through the pipe's access control instead"
metadata:
  type: project
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

The named-pipe listener opens its pipe with `NamedPipeServerStream.MaxAllowedServerInstances`, which means "until the system's resources run out", not 255.
On 2026-12-05 a specification that opened instances until it failed ran for two minutes, got `ERROR_NO_SYSTEM_RESOURCES` (0x800705AA) and crashed the
test process.

**Why:** such a specification loads the entire machine while it runs, and rediscovering this takes time.

**How to apply:** to make a listener fail to open its next instance, open an extra instance with `PipeAccessRights.ChangePermissions`
(`NamedPipeServerStreamAcl.Create`) and set the pipe's access control to allow the user only `ReadWrite | Synchronize`. All instances share it, so the
next one the endpoint opens fails with `UnauthorizedAccessException`, while clients still connect.
`When_an_endpoint_may_open_no_more_listening_instances_of_its_pipe` in Compze.Tessaging.IntegrationSpecifications does this.
