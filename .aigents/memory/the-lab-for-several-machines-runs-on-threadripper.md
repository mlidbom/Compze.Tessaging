---
name: the-lab-for-several-machines-runs-on-threadripper
description: "Magnus wants the lab machine of the C-VM-* commands on threadripper by default, not on the machine he develops on. Also lessons about Hyper-V guests there"
metadata:
  type: project
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

Magnus, 2026-11-16: "if possible I would like for you to be able to run the virtual machines on threadripper instead of here, and do so by default."
The lab's setup is described in `dev_docs/across-machines-lab.md` and `dev_docs/hyperv-nat-network.md`.

**Why:** several Rider instances and fprojs run on the development machine at once, and it is short of memory.

**How to apply:** run the `C-VM-*` commands as they are: they use threadripper. Use `-OnThisMachine` only when asked to, or when threadripper can't be
reached, and say so. The two lab machines are separate: re-creating one doesn't re-create the other.

**Lessons that took time to learn:**
- **A paused guest becomes unreachable from its host.** About ten seconds after it stops responding, Windows on the host marks it unreachable, and
  finds it again only when the guest sends the host a request, ten seconds or more after it resumes. Until then, the host's connection attempts get no
  response, whatever Compze does. `C-VM-TestLabEndpointInterruptions -UsePermanentGuestNeighborEntry` excludes this effect from a run.
- **No port can be chosen permanently on a Hyper-V host.** At each start the host reserves different port ranges for itself
  (`netsh interface ipv4 show excludedportrange protocol=tcp`), and listening on a port in one of them fails with socket error 10013. Let Windows
  choose the port.
- **`C-VM-RemoveLabMachine` asks for confirmation:** pass `-Confirm:$false` when nobody can answer.
- **Printing a packet capture through WinRM line by line is very slow:** reduce it on the host first.
