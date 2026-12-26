# Native AOT: not tried

Cloyt asked in November 2026 whether it could publish a Tessaging endpoint with Native AOT. This is what reading the code shows.
Nobody has tried it, and nothing is decided.

- **No Compze project declares `IsAotCompatible`,** so a build reports no warnings about AOT or trimming.
- **Some code can't run with Native AOT, or not without help:**
  - `MakeGenericType` in `PublisherTevent`, `TeventTypeClosures` and the typed administration tevents, in `SharedTomponentSlot` of
    Compze.Teventive, and in the generics of Compze.TypeIdentifiers.
  - Compiled expressions, for constructors in Compze.Internals.SystemBX, and for constructors and setters in
    Compze.Internals.Serialization.
  - Compze's serializer in general, which reads the types of tessages by reflection.
- **Compze's serializer comes first.** Magnus, 2026-11-29: he would never approve giving up its advantages, such as free renames,
  for a little performance and the ability to use AOT.

A self-contained publish works without AOT. To make a program start faster, measure ReadyToRun first.

If AOT is wanted, set `IsAotCompatible` on the libraries, and fix the warnings that the build then reports.
