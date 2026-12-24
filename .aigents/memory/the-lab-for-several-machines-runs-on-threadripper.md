---
name: the-lab-for-several-machines-runs-on-threadripper
description: "Magnus wants the lab machine of the C-VM-* commands on threadripper by default, not on the machine he develops on. And what cost time to find out about Hyper-V guests there"
metadata:
  type: project
  originSessionId: 40183951-11b6-4990-8419-712d0266ae28
---

Magnus, 2026-11-16: "if possible I would like for you to be able to run the virtual machines on threadripper instead of here, and do so by default."
How the lab is set up is in `dev_docs/across-machines-lab.md` and `dev_docs/hyperv-nat-network.md`.

**Why:** several Riders and fprojs run on the development machine at once, and memory is what it lacks.

**How to apply:** run the `C-VM-*` commands as they are, which use threadripper. Use `-OnThisMachine` only when asked to, or when threadripper can't be
reached, and say so. The two lab machines are separate: one created anew on one machine isn't on the other.

**What cost time to find out:**
- **A paused guest goes missing for its host.** About ten seconds after it stops answering, the host's Windows marks it unreachable, and finds it again only
  when the guest asks for the host, ten seconds or more after it resumes. The host's connection attempts go unanswered meanwhile, whatever Compze does.
  `C-VM-TestLabEndpointInterruptions -UsePermanentGuestNeighborEntry` excludes that from a run.
- **No port can be chosen for good on a Hyper-V host.** At each start it reserves ranges of ports for itself, different ones each time
  (`netsh interface ipv4 show excludedportrange protocol=tcp`), and listening in one fails with socket error 10013. Let Windows pick the port.
- **`C-VM-RemoveLabMachine` asks for confirmation:** pass `-Confirm:$false` when nobody can answer.
- **Printing a packet capture through WinRM line by line is very slow:** reduce it on the host first.
